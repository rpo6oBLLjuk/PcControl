import test from 'node:test';
import assert from 'node:assert/strict';
import { setImmediate as settle } from 'node:timers/promises';
import { desiredState, commandEntities, managedEntities, installStateSync, mediaResetDelayMs, seekLights, seekSecondsFromLevel } from '../PcControlMatterState.mjs';

const audioStates = alias => new Map([
    ['sensor.pc_control_audio_state', { state: 'active', attributes: { currentDeviceId: 'active', devices: [{ id: 'active', alias }] } }],
    ['sensor.pc_control_shutdown', { state: 'idle' }],
]);

test('all repeatable media commands always report off', () => {
    for (const id of commandEntities) assert.equal(desiredState(id, audioStates('speakers')), false);
    assert.equal(managedEntities.has('light.pc_control_matter_volume'), false);
});
test('outputs mirror system device instead of script execution state', () => {
    for (const alias of ['headphones', 'speakers', 'other']) {
        const states = audioStates(alias);
        assert.equal(desiredState('script.pc_control_matter_headphones', states), alias === 'headphones');
        assert.equal(desiredState('script.pc_control_matter_speakers', states), alias === 'speakers');
    }
});
test('cancel is inverse of both shutdown buttons', () => {
    const states = audioStates('speakers');
    for (const pending of [false, true]) {
        states.set('sensor.pc_control_shutdown', { state: pending ? 'scheduled' : 'idle' });
        assert.equal(desiredState('script.pc_control_matter_cancel_shutdown', states), !pending);
        assert.equal(desiredState('script.pc_control_matter_shutdown', states), pending);
        assert.equal(desiredState('script.pc_control_matter_shutdown_now', states), pending);
    }
});
test('unknown state does not invent a selected output or shutdown status', () => {
    assert.equal(desiredState('script.pc_control_matter_headphones', new Map()), undefined);
    assert.equal(desiredState('script.pc_control_matter_cancel_shutdown', new Map()), undefined);
});
test('all integer brightness values from zero to one hundred decode to seconds exactly', () => {
    for (let seconds = 0; seconds <= 100; seconds++)
        assert.equal(seekSecondsFromLevel(Math.round(seconds * 254 / 100)), seconds);
    for (const invalid of [-1, 255, 1.5, undefined, NaN])
        assert.throws(() => seekSecondsFromLevel(invalid), /Invalid seek/);
});
test('seek light command reads every level, ignores on/off and never executes from HA reports', async t => {
    t.mock.timers.enable({ apis: ['setTimeout', 'Date'] });
    const platform = createPlatform();
    await platform.onStart();
    const mutable = new platform.Mutable(platform.matterbridge);
    try {
        for (const entity of seekLights.keys()) {
            for (const command of ['on', 'off', 'toggle', 'moveToLevel', 'moveToLevelWithOnOff'])
                mutable.addCommandHandler(entity, command, () => assert.fail('Generic light handler would duplicate the action.'));
            for (const command of ['on', 'off', 'toggle']) await mutable.handlers.get(`${entity}:${command}`)({});
            await platform.updateHandler(null, entity);
            assert.equal(platform.calls.length, 0);
            for (const command of ['moveToLevel', 'moveToLevelWithOnOff']) {
                for (const seconds of [15, 15, 100, 0]) {
                    await mutable.handlers.get(`${entity}:${command}`)({ request: { level: Math.round(seconds * 254 / 100) } });
                    assert.deepEqual(platform.calls.at(-1), ['script', 'turn_on', 'script.pc_control_seek', {
                        variables: { direction: seekLights.get(entity), seconds },
                    }]);
                }
            }
            assert.equal(platform.calls.length, 8);
            await assert.rejects(mutable.handlers.get(`${entity}:moveToLevel`)({ request: { level: 255 } }), /Invalid seek/);
            assert.equal(platform.calls.length, 8);
            platform.calls.length = 0;
        }
    } finally { await platform.onShutdown(); }
});
function createPlatform() {
    class Mutable {
        constructor(bridge) { this.matterbridge = bridge; this.handlers = new Map(); }
        addCommandHandler(id, command, handler) { this.handlers.set(`${id}:${command}`, handler); }
    }
    class Platform {
        constructor() {
            this.Mutable = Mutable;
            this.matterbridge = {};
            this.calls = [];
            this.ha = { connected: true, hassStates: audioStates('speakers'), callService: async (...args) => this.calls.push(args) };
            this.matterbridgeDevices = new Map();
            this.endpointNames = new Map();
            this.log = { info() {}, error(message) { throw new Error(message); } };
        }
        async onStart() { }
        async onConfigure() { }
        async updateHandler() { }
        async onShutdown() { }
    }
    installStateSync(Platform, Mutable, {});
    return new Platform();
}

async function configurePlatform(platform) {
    await platform.onStart();
    // The test's mutable device must share the same patched class.
    const mutable = new platform.Mutable(platform.matterbridge);
    for (const id of managedEntities) {
        const endpoint = { value: true, getAttribute() { return this.value; }, async setAttribute(_c, _a, value) { this.value = value; } };
        platform.matterbridgeDevices.set(id, endpoint);
        platform.endpointNames.set(id, '');
        mutable.addCommandHandler(id, 'on', () => assert.fail('Original helper must not run'));
        mutable.addCommandHandler(id, 'off', () => assert.fail('Original helper must not run'));
    }
    await platform.onConfigure();
    return mutable;
}

test('media pulse survives HA events and the controller report interval before resetting', async t => {
    t.mock.timers.enable({ apis: ['setTimeout', 'setInterval', 'Date'] });
    const platform = createPlatform();
    const mutable = await configurePlatform(platform);
    try {
        assert.equal(platform.matterbridgeDevices.get('script.pc_control_episode_next').value, false);
        assert.equal(platform.matterbridgeDevices.get('script.pc_control_matter_speakers').value, true);
        const next = 'script.pc_control_episode_next';
        await mutable.handlers.get(`${next}:on`)();
        await mutable.handlers.get(`${next}:on`)();
        // The Matter server writes true only after returning from the handler.
        platform.matterbridgeDevices.get(next).value = true;
        // HA events used to reset the endpoint within 20-40 ms, even before
        // the 350 ms timer. A controller subscribing at 1 s misses that pulse.
        await platform.updateHandler(null, next);
        assert.equal(platform.matterbridgeDevices.get(next).value, true);
        t.mock.timers.tick(1000);
        await settle();
        assert.equal(platform.matterbridgeDevices.get(next).value, true);
        t.mock.timers.tick(mediaResetDelayMs - 1000);
        await settle();
        assert.equal(platform.matterbridgeDevices.get(next).value, false);
        await mutable.handlers.get(`${next}:off`)();
        assert.equal(platform.calls.length, 2);
        assert.deepEqual(platform.calls[0], ['script', 'turn_on', next]);
        platform.ha.hassStates = audioStates('headphones');
        await platform.updateHandler(null, 'sensor.pc_control_audio_state');
        assert.equal(platform.matterbridgeDevices.get('script.pc_control_matter_speakers').value, false);
        assert.equal(platform.matterbridgeDevices.get('script.pc_control_matter_headphones').value, true);
    }
    finally { await platform.onShutdown(); }
});

test('idle bridge does no periodic state reads, service requests or updates for unrelated HA events', async t => {
    t.mock.timers.enable({ apis: ['setTimeout', 'setInterval', 'Date'] });
    const platform = createPlatform();
    await configurePlatform(platform);
    let reads = 0;
    for (const endpoint of platform.matterbridgeDevices.values()) {
        const get = endpoint.getAttribute.bind(endpoint);
        endpoint.getAttribute = (...args) => { reads++; return get(...args); };
    }
    try {
        t.mock.timers.tick(60000);
        await settle();
        await platform.updateHandler(null, 'sensor.unrelated');
        assert.equal(reads, 0);
        assert.deepEqual(platform.calls, []);
    }
    finally { await platform.onShutdown(); }
});

test('completed output and shutdown commands report refreshed state without waiting for any poll', async () => {
    const platform = createPlatform();
    const mutable = await configurePlatform(platform);
    const headphones = 'script.pc_control_matter_headphones';
    const shutdown = 'script.pc_control_matter_shutdown';
    const cancel = 'script.pc_control_matter_cancel_shutdown';
    // Emulate only HA completion events. No real Windows commands are used.
    platform.ha.callService = async (_domain, _service, entity) => {
        if (entity === headphones) {
            platform.ha.hassStates = audioStates('headphones');
            await platform.updateHandler(null, 'sensor.pc_control_audio_state');
        } else {
            platform.ha.hassStates.set('sensor.pc_control_shutdown', { state: entity === cancel ? 'idle' : 'scheduled' });
            await platform.updateHandler(null, 'sensor.pc_control_shutdown');
        }
    };
    try {
        await mutable.handlers.get(`${headphones}:on`)();
        assert.equal(platform.matterbridgeDevices.get(headphones).value, true);
        assert.equal(platform.matterbridgeDevices.get('script.pc_control_matter_speakers').value, false);
        await mutable.handlers.get(`${shutdown}:on`)();
        assert.equal(platform.matterbridgeDevices.get(shutdown).value, true);
        assert.equal(platform.matterbridgeDevices.get('script.pc_control_matter_shutdown_now').value, true);
        assert.equal(platform.matterbridgeDevices.get(cancel).value, false);
        await mutable.handlers.get(`${cancel}:on`)();
        assert.equal(platform.matterbridgeDevices.get(shutdown).value, false);
        assert.equal(platform.matterbridgeDevices.get(cancel).value, true);
    }
    finally { await platform.onShutdown(); }
});

test('an HA event arriving during a state write is not lost without a periodic fallback', async () => {
    const platform = createPlatform();
    await configurePlatform(platform);
    const headphones = platform.matterbridgeDevices.get('script.pc_control_matter_headphones');
    const write = headphones.setAttribute.bind(headphones);
    let queued;
    let changed = false;
    headphones.setAttribute = async (...args) => {
        await write(...args);
        if (!changed) {
            changed = true;
            platform.ha.hassStates = audioStates('speakers');
            queued = platform.updateHandler(null, 'sensor.pc_control_audio_state');
            await settle();
        }
    };
    try {
        platform.ha.hassStates = audioStates('headphones');
        await platform.updateHandler(null, 'sensor.pc_control_audio_state');
        await queued;
        assert.equal(headphones.value, false);
        assert.equal(platform.matterbridgeDevices.get('script.pc_control_matter_speakers').value, true);
    }
    finally { await platform.onShutdown(); }
});

test('new media commands extend their own pulse and failures also reset after response', async t => {
    t.mock.timers.enable({ apis: ['setTimeout', 'setInterval', 'Date'] });
    const platform = createPlatform();
    const mutable = await configurePlatform(platform);
    const next = 'script.pc_control_episode_next';
    const pause = 'script.pc_control_media_pause';
    try {
        await mutable.handlers.get(`${next}:on`)();
        platform.matterbridgeDevices.get(next).value = true;
        t.mock.timers.tick(1500);
        await settle();
        await mutable.handlers.get(`${next}:on`)();
        platform.ha.callService = async () => { throw new Error('Player unavailable'); };
        await assert.rejects(mutable.handlers.get(`${pause}:on`)(), /Player unavailable/);
        platform.matterbridgeDevices.get(pause).value = true;
        t.mock.timers.tick(500);
        await settle();
        assert.equal(platform.matterbridgeDevices.get(next).value, true, 'Old reset timer must not truncate a newer pulse');
        assert.equal(platform.matterbridgeDevices.get(pause).value, true);
        t.mock.timers.tick(1500);
        await settle();
        assert.equal(platform.matterbridgeDevices.get(next).value, false);
        assert.equal(platform.matterbridgeDevices.get(pause).value, false);
    }
    finally { await platform.onShutdown(); }
});
