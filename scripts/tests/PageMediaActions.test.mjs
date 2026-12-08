import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { readFile } from 'node:fs/promises';
import { randomUUID } from 'node:crypto';

const source = await readFile(new URL('../../browser-extension/media-actions.js', import.meta.url), 'utf8');
function setup() {
    const video = { isConnected: true, tagName: 'VIDEO', paused: false, ended: false, currentTime: 50,
        getBoundingClientRect: () => ({ width: 640, height: 360 }), closest: () => null,
        seekable: { length: 1, start: () => 0, end: () => 100 },
        async play() { this.paused = false; }, pause() { this.paused = true; } };
    const media = [video];
    const native = new Map();
    const session = { playbackState: 'playing', setActionHandler(action, handler) {
        if (handler !== null && typeof handler !== 'function') throw TypeError('Not a function');
        native.set(action, handler);
    } };
    const context = vm.createContext({ navigator: { mediaSession: session }, crypto: { randomUUID }, location: { href: 'https://video.test/watch' },
        document: { querySelectorAll: selector => selector === '*' ? media : media },
        getComputedStyle: () => ({ display: 'block', visibility: 'visible' }),
    });
    vm.runInContext(source, context);
    const api = context.PcControlMediaActions;
    return { api, video, media, session, native, context,
        run: async command => { const p = api.probe(command); return api.activate(p.token, Date.now() + 5000); } };
}
test('retains normal OS registration and invokes next/previous page callback', async () => {
    const env = setup(); const calls = [];
    for (const [command, action] of [['next', 'nexttrack'], ['previous', 'previoustrack']]) {
        const handler = details => { calls.push(details.action); };
        env.session.setActionHandler(action, handler);
        assert.equal(env.native.get(action), handler);
        assert.equal((await env.run(command)).accepted, true);
    }
    assert.deepEqual(calls, ['nexttrack', 'previoustrack']); assert.equal(env.video.currentTime, 50);
});
test('no registered next action never changes playback time', async () => {
    const env = setup(); assert.equal(env.api.probe('next').canExecute, false);
    assert.equal((await env.run('next')).error, 'media_action_not_found'); assert.equal(env.video.currentTime, 50);
});
test('removing or replacing a handler invalidates pending selection', async () => {
    const env = setup(); let calls = 0;
    env.session.setActionHandler('nexttrack', () => { calls++; });
    const probe = env.api.probe('next'); env.session.setActionHandler('nexttrack', null);
    assert.equal((await env.api.activate(probe.token, Date.now() + 5000)).error, 'stale_media'); assert.equal(calls, 0);
});
test('play/pause and seek act directly on current page video without media handlers', async () => {
    const env = setup();
    assert.equal((await env.run('pause')).accepted, true); assert.equal(env.video.paused, true);
    assert.equal((await env.run('play')).accepted, true); assert.equal(env.video.paused, false);
    assert.equal((await env.run('forward-30')).accepted, true); assert.equal(env.video.currentTime, 80);
    assert.equal((await env.run('backward-30')).accepted, true); assert.equal(env.video.currentTime, 50);
    env.video.currentTime = 10; await env.run('backward-30'); assert.equal(env.video.currentTime, 0);
});
test('page seek callback receives thirty seconds instead of direct seek', async () => {
    const env = setup(); let offset;
    env.session.setActionHandler('seekforward', details => { offset = details.seekOffset; });
    assert.equal((await env.run('forward-30')).accepted, true); assert.equal(offset, 30); assert.equal(env.video.currentTime, 50);
});
test('variable seek uses seconds, including repeated values, without a duration percentage', async () => {
    const env = setup();
    env.video.seekable.end = () => 500;
    for (let i = 0; i < 2; i++) assert.equal((await env.run('backward-15')).accepted, true);
    assert.equal(env.video.currentTime, 20);
    assert.equal((await env.run('forward-100')).accepted, true);
    assert.equal(env.video.currentTime, 120);
    assert.equal((await env.run('backward-0')).accepted, true);
    assert.equal(env.video.currentTime, 120);
});
test('variable seek handler receives the requested offset exactly once', async () => {
    const env = setup(); const offsets = [];
    env.session.setActionHandler('seekbackward', details => { offsets.push(details.seekOffset); });
    assert.equal((await env.run('backward-15')).accepted, true);
    assert.equal((await env.run('backward-0')).accepted, true);
    assert.deepEqual(offsets, [15]);
    assert.equal(env.video.currentTime, 50);
});
test('invalid seconds never change the page position', async () => {
    const env = setup();
    for (const command of ['backward-101', 'forward--1', 'backward-15.5']) {
        assert.equal(env.api.probe(command).canExecute, false);
        assert.equal((await env.run(command)).accepted, false);
    }
    assert.equal(env.video.currentTime, 50);
});
test('document navigation and expired requests never click', async () => {
    const env = setup(); let calls = 0;
    env.session.setActionHandler('nexttrack', () => { calls++; });
    const old = env.api.probe('next'); env.context.location.href = 'https://video.test/other';
    assert.equal((await env.api.activate(old.token, Date.now() + 5000)).error, 'stale_media');
    const fresh = env.api.probe('next'); assert.equal((await env.api.activate(fresh.token, 1)).error, 'stale_media');
    assert.equal(calls, 0);
});
test('throwing handler does not retry or change video time', async () => {
    const env = setup(); let calls = 0;
    env.session.setActionHandler('nexttrack', () => { calls++; throw Error('Rejected'); });
    assert.equal((await env.run('next')).error, 'page_media_error'); assert.equal(calls, 1); assert.equal(env.video.currentTime, 50);
});
test('newly hidden tab refuses media command', async () => {
    const env = setup(); let count = 0;
    env.session.setActionHandler('nexttrack', () => { count++; });
    const p = env.api.probe('next'); env.context.document.visibilityState = 'hidden';
    assert.equal((await env.api.activate(p.token, Date.now() + 5000)).error, 'tab_changed'); assert.equal(count, 0);
});
test('multiple playing videos block direct seek', async () => {
    const env = setup(); env.media.push({ ...env.video });
    assert.equal(env.api.probe('forward-30').canExecute, false);
    assert.equal((await env.run('forward-30')).error, 'media_action_not_found'); assert.equal(env.video.currentTime, 50);
});
