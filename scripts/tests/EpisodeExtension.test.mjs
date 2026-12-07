import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { readFile } from 'node:fs/promises';

const source = await readFile(new URL('../../browser-extension/background.js', import.meta.url), 'utf8');
function setup(snapshots, options = {}) {
    let clicks = 0;
    const mediaCalls = [];
    const queries = [];
    const events = () => ({ addListener() {} });
    const context = vm.createContext({
        chrome: {
            runtime: { connectNative: () => ({ onDisconnect: events(), onMessage: events() }), onMessage: events(), onStartup: events(), onInstalled: events() },
            action: { setBadgeText() {} },
            storage: { session: { get: async () => options.pinned ? { pinnedTab: 7 } : {}, set: async () => {} } },
            tabs: {
                query: async query => {
                    queries.push(query);
                    assert.equal(query.active, true); assert.equal(query.lastFocusedWindow, true);
                    if (options.noActive) return [];
                    const id = options.changed && clicks === 0 && options.queried ? 8 : 7;
                    options.queried = true;
                    return [{ id, title: 'Video', url: 'https://example.test/watch' }];
                },
                get: async () => { if (options.closed) throw Error('Tab closed'); return { id: 7, url: 'https://example.test/watch' }; },
                onActivated: events(),
                sendMessage: async (_tab, message, {frameId, documentId}) => {
                    if (options.domError && message.kind === 'episode-activate') throw Error('Navigation failed');
                    if (message.kind === 'episode-activate') { clicks++; return { accepted: true, message: 'Clicked' }; }
                    return snapshots[frameId];
                },
            },
            webNavigation: { getAllFrames: async () => snapshots.map((_s, frameId) => ({ frameId, documentId: 'document-' + frameId })) },
            scripting: { executeScript: async ({ target, args }) => {
                assert.equal(target.tabId, 7);
                assert.ok(target.documentIds.length === 1);
                const frame = Number(target.documentIds[0].split('-')[1]);
                if (args.length === 1) return [{ result: options.media?.[frame] }];
                mediaCalls.push({ token: args[0], documentId: target.documentIds[0] });
                return [{ result: options.handlerError ? { accepted: false, error: 'page_media_error', message: 'Rejected' } : { accepted: true, message: 'Page media action' } }];
            } },
        },
    });
    vm.runInContext(source, context);
    return { run: (direction, expiresAt) => vm.runInContext(`navigateEpisode(${JSON.stringify(direction)}${expiresAt === undefined ? '' : ',' + expiresAt})`, context),
        command: command => vm.runInContext(`dispatchCommand(${JSON.stringify(command)})`, context), clicks: () => clicks, mediaCalls, queries };
}
const candidate = (token, href = '') => ({ token, label: 'Next episode', score: 100, href });
test('one episode button clicks once in the selected video tab', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a')] }]);
    assert.equal((await env.run('next')).accepted, true); assert.equal(env.clicks(), 1);
});
test('ambiguous episode controls never click', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a'), candidate('b')] }]);
    assert.equal((await env.run('next')).error, 'ambiguous_episode'); assert.equal(env.clicks(), 0);
});
test('video in iframe and navigation in the outer page', async () => {
    const env = setup([{ videoCount: 0, candidates: [candidate('a')] }, { videoCount: 1, candidates: [] }]);
    assert.equal((await env.run('previous')).accepted, true); assert.equal(env.clicks(), 1);
});
test('duplicate links to the same episode click once', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a', 'https://example.test/2'), candidate('b', 'https://example.test/2')] }]);
    assert.equal((await env.run('next')).accepted, true); assert.equal(env.clicks(), 1);
});
test('without video the page cannot be navigated', async () => {
    const env = setup([{ videoCount: 0, candidates: [candidate('a')] }]);
    await assert.rejects(env.run('next'), /видео/); assert.equal(env.clicks(), 0);
});
test('missing page hooks require reload instead of global Windows media fallback', async () => {
    const env = setup([{ videoCount: 1, candidates: [] }]);
    assert.equal((await env.run('next')).error, 'browser_reload_required'); assert.equal(env.clicks(), 0);
});
test('old pinned choice is ignored and active tab works without manual setup', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a')] }], { pinned: true, closed: true });
    assert.equal((await env.run('next')).accepted, true); assert.equal(env.clicks(), 1);
});
test('tab changes during element lookup cancel the click', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a')] }], { changed: true });
    assert.equal((await env.run('next')).error, 'tab_changed'); assert.equal(env.clicks(), 0);
});
test('expired command is never clicked or replayed', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a')] }]);
    assert.equal((await env.run('next', 1)).error, 'expired_command'); assert.equal(env.clicks(), 0);
});
const registered = (token = 'media-a') => ({ token, mediaCount: 1, playing: true, hasHandler: true, canExecute: true });
test('missing series element invokes active tab media callback exactly once', async () => {
    const env = setup([{ videoCount: 1, candidates: [] }], { media: [registered()] });
    assert.equal((await env.run('next')).accepted, true);
    assert.equal(env.mediaCalls.length, 1); assert.equal(env.clicks(), 0);
    assert.equal(env.mediaCalls[0].documentId, 'document-0');
});
test('DOM episode control takes precedence over available media callback', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a')] }], { media: [registered()] });
    assert.equal((await env.run('previous')).accepted, true);
    assert.equal(env.clicks(), 1); assert.equal(env.mediaCalls.length, 0);
});
test('ambiguous DOM buttons do not trigger any fallback', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a'), candidate('b')] }], { media: [registered()] });
    assert.equal((await env.run('next')).error, 'ambiguous_episode'); assert.equal(env.mediaCalls.length, 0);
});
test('no registered next action is a clear error, not a seek or another tab', async () => {
    const env = setup([{ videoCount: 1, candidates: [] }], { media: [{ ...registered(), hasHandler: false, canExecute: false }] });
    assert.equal((await env.run('next')).error, 'media_action_not_found'); assert.equal(env.mediaCalls.length, 0);
});
test('an active tab change blocks the media fallback', async () => {
    const env = setup([{ videoCount: 1, candidates: [] }], { media: [registered()], changed: true });
    assert.equal((await env.run('next')).error, 'tab_changed'); assert.equal(env.mediaCalls.length, 0);
});
test('failed DOM click cannot fall through and skip a second episode', async () => {
    const env = setup([{ videoCount: 1, candidates: [candidate('a')] }], { media: [registered()], domError: true });
    await assert.rejects(env.run('next'), /Navigation failed/); assert.equal(env.mediaCalls.length, 0);
});
test('multiple media handlers in the selected tab are ambiguous', async () => {
    const env = setup([{ videoCount: 1, candidates: [] }, { videoCount: 1, candidates: [] }], { media: [registered('a'), registered('b')] });
    assert.equal((await env.run('next')).error, 'ambiguous_media'); assert.equal(env.mediaCalls.length, 0);
});
test('browser pause and seek execute in the active document only', async () => {
    for (const command of ['play', 'pause', 'play-pause', 'forward-30', 'backward-30', 'next', 'previous']) {
        const env = setup([{ videoCount: 1, candidates: [] }], { media: [registered()] });
        assert.equal((await env.command(command)).accepted, true);
        assert.equal(env.mediaCalls.length, 1);
        assert.equal(env.queries.every(q => q.active && q.lastFocusedWindow && !q.audible), true);
    }
});
