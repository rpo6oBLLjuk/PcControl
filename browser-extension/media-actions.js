// MAIN world, document_start: retain the same Media Session callbacks that the
// page exposes to the OS, but invoke them only in the selected tab/document.
(() => {
    if (globalThis.PcControlMediaActions) return;
    const handlers = new Map();
    const session = navigator.mediaSession;
    if (session) {
        const original = session.setActionHandler;
        session.setActionHandler = function (action, handler) {
            const result = Reflect.apply(original, this, [action, handler]);
            if (this === session) {
                if (handler === null) handlers.delete(action);
                else if (typeof handler === 'function') handlers.set(action, handler);
            }
            return result;
        };
    }
    const actions = { next: 'nexttrack', previous: 'previoustrack', play: 'play', pause: 'pause' };
    const seek = command => typeof command === 'string' ? /^(forward|backward)-(0|[1-9]\d?|100)$/.exec(command) : null;
    let selection;
    function mediaElements() {
        const roots = [document];
        let visited = 0;
        for (let i = 0; i < roots.length; i++) {
            for (const element of roots[i].querySelectorAll('*')) {
                if (++visited > 15000) break;
                if (element.shadowRoot) roots.push(element.shadowRoot);
            }
            if (visited > 15000) break;
        }
        return roots.flatMap(root => [...root.querySelectorAll('video,audio')]).filter(element => {
            if (!element.isConnected || element.closest('[hidden],[inert],[aria-hidden="true"]')) return false;
            if (element.tagName === 'AUDIO') return true;
            const rect = element.getBoundingClientRect();
            const style = getComputedStyle(element);
            return rect.width > 0 && rect.height > 0 && style.display !== 'none' && style.visibility !== 'hidden';
        });
    }
    function selectedMedia(elements) {
        const playing = elements.filter(e => !e.paused && !e.ended);
        if (playing.length === 1) return playing[0];
        return playing.length === 0 && elements.length === 1 ? elements[0] : null;
    }
    function actionFor(command, element) {
        const offset = seek(command);
        if (offset) return offset[1] === 'backward' ? 'seekbackward' : 'seekforward';
        return command === 'play-pause' ? (element ? element.paused ? 'play' : 'pause' : session?.playbackState === 'playing' ? 'pause' : 'play') : actions[command];
    }
    function probe(command) {
        const elements = mediaElements();
        const media = selectedMedia(elements);
        const action = actionFor(command, media);
        const handler = handlers.get(action);
        const token = crypto.randomUUID();
        const offset = seek(command);
        selection = { command, media, handler, action, seekSeconds: offset ? Number(offset[2]) : null,
            token, url: location.href, expires: Date.now() + 5000 };
        const direct = ['play', 'pause', 'play-pause'].includes(command) || !!offset;
        return { token, mediaCount: elements.length, playing: elements.some(e => !e.paused && !e.ended),
            hasHandler: !!handler, canExecute: !!action && (!!handler || direct && !!media) };
    }
    async function activate(token, expiresAt) {
        const chosen = selection;
        selection = null;
        const fail = (error, message) => ({ accepted: false, error, message });
        if (document.visibilityState === 'hidden') return fail('tab_changed', 'Вкладка больше не активна. Команда отменена.');
        if (!Number.isFinite(expiresAt) || !chosen || chosen.token !== token || chosen.url !== location.href || Date.now() >= Math.min(chosen.expires, expiresAt))
            return fail('stale_media', 'Страница или медиаплеер изменились. Повторите команду.');
        if (chosen.handler && handlers.get(chosen.action) !== chosen.handler)
            return fail('stale_media', 'Обработчик плеера изменился. Нажатие отменено.');
        if (chosen.media && (!chosen.media.isConnected || selectedMedia(mediaElements()) !== chosen.media))
            return fail('ambiguous_media', 'Активный плеер изменился или их несколько.');
        try {
            if (chosen.seekSeconds === 0) return { accepted: true, error: null, message: 'Перемотка на 0 секунд: позиция не изменена.' };
            if (chosen.handler) {
                const details = { action: chosen.action };
                if (['seekforward', 'seekbackward'].includes(chosen.action)) details.seekOffset = chosen.seekSeconds;
                // Do not fall back after calling a handler: it may have acted
                // before rejecting. A second action could skip two episodes.
                await Reflect.apply(chosen.handler, undefined, [details]);
                return { accepted: true, error: null, message: 'Выполнено медиадействие активной вкладки: ' + chosen.action };
            }
            const element = chosen.media;
            if (!element) return fail('media_action_not_found', 'В активной вкладке нет подходящего медиадействия.');
            if (chosen.action === 'play') await element.play();
            else if (chosen.action === 'pause') element.pause();
            else if (['seekforward', 'seekbackward'].includes(chosen.action)) {
                const ranges = element.seekable;
                if (!ranges?.length || !Number.isFinite(element.currentTime)) return fail('unsupported', 'Плеер не предоставляет диапазон перемотки.');
                const current = element.currentTime;
                const requested = current + (chosen.action === 'seekbackward' ? -chosen.seekSeconds : chosen.seekSeconds);
                let target;
                let distance = Infinity;
                for (let i = 0; i < ranges.length; i++) {
                    const value = Math.max(ranges.start(i), Math.min(ranges.end(i), requested));
                    if (Math.abs(value - requested) < distance) { target = value; distance = Math.abs(value - requested); }
                }
                if (!Number.isFinite(target)) return fail('unsupported', 'Нет доступной позиции перемотки.');
                element.currentTime = target;
            } else return fail('media_action_not_found', 'Сайт не зарегистрировал переход к следующему/предыдущему элементу.');
            return { accepted: true, error: null, message: 'Команда выполнена в плеере активной вкладки.' };
        } catch (error) { return fail('page_media_error', error.message); }
    }
    Object.defineProperty(globalThis, 'PcControlMediaActions', { value: Object.freeze({ probe, activate }), configurable: false });
})();
