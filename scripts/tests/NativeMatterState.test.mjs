import test from 'node:test';
import assert from 'node:assert/strict';
import { access, mkdtemp } from 'node:fs/promises';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { installStateSync, mediaResetDelayMs } from '../PcControlMatterState.mjs';

// Optional integration test against the installed versions used by this PC.
// It creates a separate node in temporary storage without starting or pairing it.
const runtime = process.env.LOCALAPPDATA && path.join(process.env.LOCALAPPDATA, 'PcControl', 'Matterbridge');
const bridgeRoot = runtime && path.join(runtime, 'node_modules', 'matterbridge');
const pluginRoot = runtime && path.join(runtime, 'node_modules', 'matterbridge-hass');
const installed = bridgeRoot && await access(path.join(bridgeRoot, 'package.json')).then(() => true, () => false);

test('native Matter on commands remain visible then reset, and can be repeated', { skip: !installed, timeout: 15000 }, async () => {
    const { MatterbridgeEndpoint, onOffPlugInUnit } = await import(pathToFileURL(path.join(bridgeRoot, 'dist/export.js')).href);
    const { ServerNode, Environment } = await import(pathToFileURL(path.join(bridgeRoot, 'dist/matter/export.js')).href);
    const { OnOff } = await import(pathToFileURL(path.join(bridgeRoot, 'dist/matter/clusters.js')).href);
    const { MutableDevice } = await import(pathToFileURL(path.join(pluginRoot, 'dist/mutableDevice.js')).href);
    const originalAddCommandHandler = MutableDevice.prototype.addCommandHandler;
    const directory = await mkdtemp(path.join(process.env.LOCALAPPDATA, 'Temp/opencode/pccontrol-native-media-'));
    Environment.default.vars.set('storage.path', directory);
    const node = await ServerNode.create({
        id: 'pccontrol-isolated-media-reset-test', network: { port: 0 },
        basicInformation: { vendorId: 65521, productId: 32768, vendorName: 'PcControl test', productName: 'Media reset test', serialNumber: 'isolated-test' },
    });
    const entity = 'script.pc_control_media_pause';
    let calls = 0;
    class Platform {
        constructor() {
            this.matterbridge = { matterbridgeVersion: '3.11.6', systemInformation: { nodeVersion: process.versions.node } };
            this.matterbridgeDevices = new Map();
            this.endpointNames = new Map();
            this.log = { info() {}, error(message) { throw new Error(message); } };
            this.ha = {
                connected: true, hassStates: new Map(),
                callService: async (domain, service, id) => {
                    assert.deepEqual([domain, service, id], ['script', 'turn_on', entity]);
                    calls++;
                    await this.updateHandler(null, entity);
                },
            };
        }
        async onStart() { }
        async onConfigure() { }
        async updateHandler() { }
        async onShutdown() { }
    }
    installStateSync(Platform, MutableDevice, OnOff);
    const platform = new Platform();
    await platform.onStart();
    try {
        const endpoint = new MatterbridgeEndpoint(onOffPlugInUnit, { id: 'media-test' });
        endpoint.createDefaultOnOffClusterServer();
        endpoint.addRequiredClusters();
        await node.add(endpoint);
        platform.matterbridgeDevices.set(entity, endpoint);
        platform.endpointNames.set(entity, '');
        const mutable = new MutableDevice(platform.matterbridge, 'Media reset test', 'isolated-test');
        mutable.addCommandHandler(entity, 'on', () => assert.fail('Original helper must not run'));
        mutable.addCommandHandler(entity, 'off', () => assert.fail('Original helper must not run'));
        for (const { command, handler } of mutable.get(entity).commandHandlers) endpoint.addCommandHandler(command, handler);
        await platform.onConfigure();
        for (let attempt = 0; attempt < 2; attempt++) {
            await endpoint.invokeBehaviorCommand(OnOff, 'on', {});
            assert.equal(endpoint.getAttribute(OnOff, 'onOff'), true);
            await platform.updateHandler(null, entity);
            await new Promise(resolve => setTimeout(resolve, 1100));
            assert.equal(endpoint.getAttribute(OnOff, 'onOff'), true, 'On must survive the 1 s subscription floor');
            await new Promise(resolve => setTimeout(resolve, mediaResetDelayMs - 1100 + 250));
            assert.equal(endpoint.getAttribute(OnOff, 'onOff'), false);
        }
        assert.equal(calls, 2);
        await endpoint.invokeBehaviorCommand(OnOff, 'off', {});
        assert.equal(calls, 2, 'Off must not repeat a media command');
    }
    finally {
        await platform.onShutdown(); await node.close();
        MutableDevice.prototype.addCommandHandler = originalAddCommandHandler;
    }
});

test('native dimmable seek light preserves repeated levels and treats zero as zero seconds', { skip: !installed, timeout: 15000 }, async () => {
    const { MatterbridgeEndpoint, dimmableLight } = await import(pathToFileURL(path.join(bridgeRoot, 'dist/export.js')).href);
    const { ServerNode, Environment } = await import(pathToFileURL(path.join(bridgeRoot, 'dist/matter/export.js')).href);
    const { OnOff, LevelControl } = await import(pathToFileURL(path.join(bridgeRoot, 'dist/matter/clusters.js')).href);
    const { MutableDevice } = await import(pathToFileURL(path.join(pluginRoot, 'dist/mutableDevice.js')).href);
    const originalAddCommandHandler = MutableDevice.prototype.addCommandHandler;
    const directory = await mkdtemp(path.join(process.env.LOCALAPPDATA, 'Temp/opencode/pccontrol-native-seek-'));
    Environment.default.vars.set('storage.path', directory);
    const node = await ServerNode.create({ id: 'isolated-seek-lamp', network: { port: 0 },
        basicInformation: { vendorId: 65521, productId: 32768, vendorName: 'PcControl test', productName: 'Seek light', serialNumber: 'seek-test' } });
    const entity = 'light.pc_control_seek_backward';
    const calls = [];
    class Platform {
        constructor() {
            this.matterbridge = { matterbridgeVersion: '3.11.6', systemInformation: { nodeVersion: process.versions.node } };
            this.matterbridgeDevices = new Map(); this.endpointNames = new Map();
            this.log = { info() {}, error(message) { throw new Error(message); } };
            this.ha = { connected: true, hassStates: new Map([[entity, { state: 'on' }]]),
                callService: async (...args) => calls.push(args) };
        }
        async onStart() {} async onConfigure() {} async updateHandler() {} async onShutdown() {}
    }
    installStateSync(Platform, MutableDevice, OnOff);
    const platform = new Platform();
    await platform.onStart();
    try {
        const endpoint = new MatterbridgeEndpoint(dimmableLight, { id: 'seek-lamp' });
        endpoint.createDefaultOnOffClusterServer();
        endpoint.createDefaultLevelControlClusterServer();
        endpoint.addRequiredClusters();
        await node.add(endpoint);
        platform.matterbridgeDevices.set(entity, endpoint); platform.endpointNames.set(entity, '');
        const mutable = new MutableDevice(platform.matterbridge, 'Seek lamp', 'seek-test');
        for (const command of ['on', 'off', 'toggle', 'moveToLevel', 'moveToLevelWithOnOff'])
            mutable.addCommandHandler(entity, command, () => assert.fail('Must not run the generic light handler.'));
        for (const { command, handler } of mutable.get(entity).commandHandlers) endpoint.addCommandHandler(command, handler);
        await platform.onConfigure();
        for (const seconds of [15, 15, 100, 0]) {
            await endpoint.invokeBehaviorCommand(LevelControl, 'moveToLevelWithOnOff', {
                level: Math.round(seconds * 254 / 100), transitionTime: 0, optionsMask: {}, optionsOverride: {},
            });
            assert.deepEqual(calls.at(-1), ['script', 'turn_on', 'script.pc_control_seek', {
                variables: { direction: 'backward', seconds },
            }]);
        }
        assert.equal(calls.length, 4);
        await endpoint.invokeBehaviorCommand(OnOff, 'on', {});
        await endpoint.invokeBehaviorCommand(OnOff, 'off', {});
        assert.equal(calls.length, 4);
    } finally {
        await platform.onShutdown(); await node.close();
        MutableDevice.prototype.addCommandHandler = originalAddCommandHandler;
    }
});
