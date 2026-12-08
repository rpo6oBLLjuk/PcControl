import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

export const commandEntities = new Set([
    'script.pc_control_media_next', 'script.pc_control_media_previous',
    'script.pc_control_media_pause', 'script.pc_control_media_play',
    'script.pc_control_media_forward_30',
    'script.pc_control_media_backward_30',
    'script.pc_control_episode_next', 'script.pc_control_episode_previous',
]);
// The paired Yandex controller subscribes with a 1 s minimum interval.
// Keep the on pulse beyond that interval and the Matter report batching delay.
export const mediaResetDelayMs = 2000;
export const seekLights = new Map([
    ['light.pc_control_seek_backward', 'backward'],
    ['light.pc_control_seek_forward', 'forward'],
]);
export function seekSecondsFromLevel(level) {
    if (!Number.isInteger(level) || level < 0 || level > 254) throw new Error('Invalid seek brightness level.');
    return Math.round(level * 100 / 254);
}
const outputs = new Map([
    ['script.pc_control_matter_headphones', 'headphones'],
    ['script.pc_control_matter_speakers', 'speakers'],
]);
const shutdowns = new Set(['script.pc_control_matter_shutdown', 'script.pc_control_matter_shutdown_now']);
const cancel = 'script.pc_control_matter_cancel_shutdown';
export const managedEntities = new Set([...commandEntities, ...outputs.keys(), ...shutdowns, cancel]);
const stateSensors = new Set(['sensor.pc_control_audio_state', 'sensor.pc_control_shutdown']);

export function desiredState(entityId, states) {
    if (seekLights.has(entityId)) {
        const state = states.get(entityId)?.state;
        return state === 'on' ? true : state === 'off' ? false : undefined;
    }
    if (commandEntities.has(entityId)) return false;
    if (outputs.has(entityId)) {
        const audio = states.get('sensor.pc_control_audio_state');
        if (!audio || ['unknown', 'unavailable'].includes(audio.state)) return undefined;
        if (!Array.isArray(audio.attributes?.devices)) return undefined;
        const current = audio.attributes.devices.find(device => device.id === audio.attributes.currentDeviceId);
        return current?.alias === outputs.get(entityId);
    }
    if (shutdowns.has(entityId) || entityId === cancel) {
        const status = states.get('sensor.pc_control_shutdown')?.state;
        if (!['scheduled', 'idle'].includes(status)) return undefined;
        return entityId === cancel ? status === 'idle' : status === 'scheduled';
    }
    return undefined;
}

// Keep existing script entities, names, serials and endpoints. Only replace
// their command handlers and state reporting; installed npm files stay intact.
export function installStateSync(Platform, MutableDevice, OnOff) {
    const owners = new WeakMap();
    const runtimes = new WeakMap();
    const originalStart = Platform.prototype.onStart;
    const originalConfigure = Platform.prototype.onConfigure;
    const originalUpdate = Platform.prototype.updateHandler;
    const originalShutdown = Platform.prototype.onShutdown;
    const originalAdd = MutableDevice.prototype.addCommandHandler;

    function sync(platform) {
        const runtime = runtimes.get(platform);
        if (!runtime?.configured) return Promise.resolve();
        runtime.pending = true;
        if (runtime.busy) return runtime.busy;
        runtime.busy = Promise.resolve().then(async () => {
            do {
                runtime.pending = false;
                for (const entityId of [...managedEntities, ...seekLights.keys()]) {
                    const device = platform.matterbridgeDevices.get(entityId);
                    const mapping = platform.endpointNames.get(entityId);
                    const endpoint = mapping === '' ? device :
                        device?.getChildEndpointById(mapping?.replaceAll('.', '') ?? entityId.replaceAll('.', ''));
                    if (!endpoint) continue;
                    const pulse = runtime.mediaPulses.get(entityId);
                    if (pulse && (pulse.inFlight > 0 || Date.now() < pulse.resetAfter)) continue;
                    const value = desiredState(entityId, platform.ha.hassStates);
                    if (value === undefined || !platform.ha.connected) continue;
                    if (endpoint.getAttribute(OnOff, 'onOff') !== value)
                        await endpoint.setAttribute(OnOff, 'onOff', value, endpoint.log);
                }
            } while (runtime.pending && runtime.configured);
        }).catch(error => platform.log.error(`PcControl state sync: ${error.message}`))
            .finally(() => { runtime.busy = null; });
        return runtime.busy;
    }

    function resyncLater(platform, delayMs = 350) {
        // Matter applies the OnOff command after the handler returns. Report
        // outside that transaction, including when Home Assistant rejects it.
        const runtime = runtimes.get(platform);
        if (!runtime) return;
        const timer = setTimeout(() => {
            runtime.timers.delete(timer);
            void sync(platform);
        }, delayMs);
        runtime.timers.add(timer);
        timer.unref();
    }

    Platform.prototype.onStart = async function (...args) {
        owners.set(this.matterbridge, this);
        runtimes.set(this, { configured: false, busy: null, pending: false, timers: new Set(), mediaPulses: new Map() });
        return originalStart.apply(this, args);
    };
    MutableDevice.prototype.addCommandHandler = function (entityId, command, handler) {
        if (seekLights.has(entityId) && ['on', 'off', 'toggle', 'moveToLevel', 'moveToLevelWithOnOff'].includes(command)) {
            const platform = owners.get(this.matterbridge);
            if (!platform) throw new Error('PcControl seek handling was not initialized.');
            return originalAdd.call(this, entityId, command, async data => {
                try {
                    if (command === 'moveToLevel' || command === 'moveToLevelWithOnOff') {
                        // Read the raw command on every invocation, even when
                        // its value equals the previous one. Do not act on reports.
                        const seconds = seekSecondsFromLevel(data.request?.level);
                        await platform.ha.callService('script', 'turn_on', 'script.pc_control_seek', {
                            variables: { direction: seekLights.get(entityId), seconds },
                        });
                    }
                } finally { resyncLater(platform); }
            });
        }
        if (!managedEntities.has(entityId)) return originalAdd.call(this, entityId, command, handler);
        const platform = owners.get(this.matterbridge);
        if (!platform) throw new Error('PcControl state sync was not initialized.');
        const invoke = async () => {
            const runtime = runtimes.get(platform);
            let pulse;
            if (commandEntities.has(entityId)) {
                pulse = runtime.mediaPulses.get(entityId) ?? { inFlight: 0, resetAfter: 0 };
                pulse.inFlight++;
                runtime.mediaPulses.set(entityId, pulse);
            }
            try { await platform.ha.callService('script', 'turn_on', entityId); }
            finally {
                if (pulse) {
                    pulse.inFlight--;
                    pulse.resetAfter = Date.now() + mediaResetDelayMs;
                }
                // HA command queues refresh the affected sensor after the REST
                // command completes. Its event pushes the actual result here;
                // neither the command nor feedback waits for the 15 s poll.
                resyncLater(platform, pulse ? mediaResetDelayMs : 350);
            }
        };
        if (command === 'on') {
            originalAdd.call(this, entityId, 'toggle', invoke);
            return originalAdd.call(this, entityId, 'on', invoke);
        }
        // Off only acknowledges a UI toggle, never performs the reverse action.
        return originalAdd.call(this, entityId, command, async () => resyncLater(platform));
    };
    Platform.prototype.onConfigure = async function (...args) {
        await originalConfigure.apply(this, args);
        const runtime = runtimes.get(this);
        runtime.configured = true;
        await sync(this);
        this.log.info(`PcControl state reporting enabled; event-driven, no periodic timer; media pulse ${mediaResetDelayMs} ms.`);
    };
    Platform.prototype.updateHandler = async function (...args) {
        await originalUpdate.apply(this, args);
        if (stateSensors.has(args[1]) || managedEntities.has(args[1]) || seekLights.has(args[1])) await sync(this);
    };
    Platform.prototype.onShutdown = async function (...args) {
        const runtime = runtimes.get(this);
        if (runtime) {
            runtime.configured = false;
            for (const timer of runtime.timers) clearTimeout(timer);
            runtime.timers.clear();
            runtime.mediaPulses.clear();
            await runtime.busy;
        }
        owners.delete(this.matterbridge);
        return originalShutdown.apply(this, args);
    };
}

const bridgeExecutable = process.argv[1];
if (process.platform === 'win32' && path.basename(bridgeExecutable ?? '') === 'matterbridge.js') {
    const runtime = path.resolve(path.dirname(bridgeExecutable), '..', '..', '..');
    const pluginRoot = path.join(runtime, 'node_modules', 'matterbridge-hass');
    const metadata = JSON.parse(await readFile(path.join(pluginRoot, 'package.json'), 'utf8'));
    if (metadata.version !== '1.7.1')
        throw new Error(`PcControl state sync requires matterbridge-hass 1.7.1; found ${metadata.version}.`);
    const { HomeAssistantPlatform } = await import(pathToFileURL(path.join(pluginRoot, 'dist', 'module.js')).href);
    const { MutableDevice } = await import(pathToFileURL(path.join(pluginRoot, 'dist', 'mutableDevice.js')).href);
    const { OnOff } = await import(pathToFileURL(path.join(runtime, 'node_modules', 'matterbridge', 'dist', 'matter', 'clusters.js')).href);
    installStateSync(HomeAssistantPlatform, MutableDevice, OnOff);
}
