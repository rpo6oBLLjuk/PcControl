const HOST = 'pccontrol.browser';
let port;
let chain = Promise.resolve();
const failure = (error, message) => ({ accepted: false, error, message });
const mediaCommands = ['next', 'previous', 'play', 'pause', 'play-pause', 'forward-30', 'backward-30'];
const isMediaCommand = command => mediaCommands.includes(command) ||
    typeof command === 'string' && /^(forward|backward)-(0|[1-9]\d?|100)$/.test(command);
function connect() {
    if (port) return;
    try {
        const current = chrome.runtime.connectNative(HOST);
        port = current;
        chrome.action.setBadgeText({ text: '' });
        current.onDisconnect.addListener(() => {
            void chrome.runtime.lastError;
            if (port === current) port = null;
            chrome.action.setBadgeText({ text: '!' });
            // No repeating reconnect/poll timer. Reconnect via popup, tab
            // activation or browser startup after a native component update.
        });
        current.onMessage.addListener(message => {
            if (!Number.isSafeInteger(message.id) || !(['episode-next', 'episode-previous'].includes(message.command) || isMediaCommand(message.command))) return;
            chain = chain.catch(() => {}).then(async () => {
                let result;
                try { result = await dispatchCommand(message.command, message.expiresAt); }
                catch (error) { result = failure('browser_error', error.message); }
                if (!result || typeof result.accepted !== 'boolean') result = failure('page_disconnected', 'Страница закрылась или не подтвердила обработку команды.');
                await chrome.storage.session.set({ lastResult: result.message });
                try { current.postMessage({ id: message.id, ...result }); } catch { /* Host disconnected; never replay clicks. */ }
            });
        });
    } catch { port = null; }
}
async function chooseTab() {
    const [active] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
    return active;
}
async function inspect(direction) {
    const tab = await chooseTab();
    if (!tab?.id || !/^https?:\/\//i.test(tab.url ?? '')) throw new Error('Откройте обычную веб-страницу с видео.');
    const frames = await chrome.webNavigation.getAllFrames({ tabId: tab.id });
    const results = await Promise.allSettled(frames.map(async frame => ({ frameId: frame.frameId, documentId: frame.documentId, ...(await chrome.tabs.sendMessage(tab.id, { kind: 'episode-probe', direction }, { frameId: frame.frameId })) })));
    const snapshots = results.filter(r => r.status === 'fulfilled' && Array.isArray(r.value.candidates)).map(r => r.value);
    if (!snapshots.length) throw new Error('Нет доступа к странице. Обновите её после установки расширения и разрешите доступ к сайту.');
    if (!snapshots.some(s => s.videoCount > 0)) throw new Error('В выбранной вкладке не найдено видимое видео.');
    const candidates = snapshots.flatMap(s => s.candidates.map(c => ({ ...c, frameId: s.frameId, documentId: s.documentId })));
    const best = Math.max(0, ...candidates.map(c => c.score));
    let eligible = candidates.filter(c => c.score === best);
    // Duplicate links to exactly the same episode are equivalent. Separate
    // controls without a URL remain ambiguous and must never be guessed.
    if (eligible.length > 1 && eligible[0].href && eligible.every(c => c.href === eligible[0].href)) eligible = [eligible[0]];
    return { tab, frames, eligible, candidateCount: candidates.length };
}
async function validTarget(tab, expiresAt) {
    if (!Number.isFinite(expiresAt) || Date.now() >= expiresAt) return failure('expired_command', 'Срок команды истёк. Нажатие отменено.');
    const active = await chooseTab();
    if (active?.id !== tab.id || active?.url !== tab.url) return failure('tab_changed', 'Активная вкладка изменилась. Повторите команду.');
    return null;
}
async function pageMedia(tab, frames, command, expiresAt) {
    const invalid = await validTarget(tab, expiresAt);
    if (invalid) return invalid;
    const probes = await Promise.allSettled(frames.filter(f => f.documentId).map(async frame => {
        const results = await chrome.scripting.executeScript({ target: { tabId: tab.id, documentIds: [frame.documentId] }, world: 'MAIN',
            func: command => globalThis.PcControlMediaActions?.probe(command), args: [command] });
        return { ...results[0]?.result, documentId: frame.documentId };
    }));
    const available = probes.filter(p => p.status === 'fulfilled' && p.value.token).map(p => p.value);
    if (!available.length) return failure('browser_reload_required', 'Обновите расширение и страницу с видео: обработчики медиадействий ещё не подключены.');
    if (!available.some(p => p.mediaCount > 0)) return failure('no_active_tab_media', 'В активной вкладке нет доступного плеера. Другие вкладки не затрагиваются.');
    const executable = available.filter(p => p.canExecute);
    if (!executable.length) return failure('media_action_not_found', 'В активной вкладке нет кнопки серии и нужного стандартного медиадействия.');
    const score = p => (p.playing ? 100 : 0) + (p.hasHandler ? 10 : 0);
    const best = Math.max(...executable.map(score));
    const choices = executable.filter(p => score(p) === best);
    if (choices.length !== 1) return failure('ambiguous_media', 'В активной вкладке несколько подходящих медиаплееров. Команда отменена.');
    const stale = await validTarget(tab, expiresAt);
    if (stale) return stale;
    const chosen = choices[0];
    const results = await chrome.scripting.executeScript({ target: { tabId: tab.id, documentIds: [chosen.documentId] }, world: 'MAIN',
        func: (token, expires) => globalThis.PcControlMediaActions?.activate(token, expires), args: [chosen.token, expiresAt] });
    return results[0]?.result ?? failure('page_disconnected', 'Плеер не подтвердил обработку команды. Автоповтора не будет.');
}
async function dispatchCommand(command, expiresAt = Date.now() + 5000) {
    if (command === 'episode-next' || command === 'episode-previous') return navigateEpisode(command === 'episode-next' ? 'next' : 'previous', expiresAt);
    if (!isMediaCommand(command)) return failure('invalid_command', 'Неизвестная медиакоманда.');
    const tab = await chooseTab();
    if (!tab?.id || !/^https?:\/\//i.test(tab.url ?? '')) return failure('no_active_tab_media', 'Откройте активную вкладку с видео.');
    return pageMedia(tab, await chrome.webNavigation.getAllFrames({ tabId: tab.id }), command, expiresAt);
}
async function navigateEpisode(direction, expiresAt = Date.now() + 5000) {
    if (!Number.isFinite(expiresAt) || Date.now() >= expiresAt) return failure('expired_command', 'Срок выполнения команды истёк. Нажатие отменено.');
    const { tab, frames, eligible } = await inspect(direction);
    if (Date.now() >= expiresAt) return failure('expired_command', 'Страница ответила слишком поздно. Нажатие отменено.');
    if (!eligible.length) return pageMedia(tab, frames, direction, expiresAt);
    if (eligible.length !== 1) return failure('ambiguous_episode', 'Найдено несколько подходящих кнопок. Автоматическое нажатие отменено.');
    const candidate = eligible[0];
    const active = await chooseTab();
    if (active?.id !== tab.id || active?.url !== tab.url) return failure('tab_changed', 'Активная вкладка изменилась. Повторите команду.');
    if (Date.now() >= expiresAt) return failure('expired_command', 'Срок команды истёк. Нажатие отменено.');
    if (!candidate.documentId) return failure('stale_element', 'Документ страницы изменился. Повторите команду.');
    return chrome.tabs.sendMessage(tab.id, { kind: 'episode-activate', token: candidate.token }, { documentId: candidate.documentId });
}
chrome.runtime.onMessage.addListener((message, sender, reply) => {
    if (sender.id !== chrome.runtime.id || sender.tab || !sender.url?.startsWith(chrome.runtime.getURL(''))) return;
    if (message.kind === 'connect') { connect(); reply({ connected: !!port }); return; }
    if (message.kind === 'preview' && ['next', 'previous'].includes(message.direction)) {
        inspect(message.direction).then(({ tab, eligible, candidateCount }) => reply({ tab: tab.title, candidates: eligible.map(c => c.label), candidateCount }), error => reply({ error: error.message }));
        return true;
    }
});
chrome.runtime.onStartup.addListener(connect);
chrome.runtime.onInstalled.addListener(connect);
chrome.tabs.onActivated.addListener(() => { if (!port) connect(); });
connect();
