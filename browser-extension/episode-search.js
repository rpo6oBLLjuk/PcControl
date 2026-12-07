// No page polling, site-specific selectors, injected keyboard shortcuts or seek.
// Called only on a command/preview. Closed shadow roots are intentionally opaque.
(() => {
    const normalize = value => String(value ?? '').normalize('NFKC').toLowerCase().replace(/ё/g, 'е').replace(/[_\-]+/g, ' ').replace(/\s+/g, ' ').trim();
    function roots() {
        const found = [document];
        let visited = 0;
        for (let i = 0; i < found.length; i++) {
            for (const element of found[i].querySelectorAll('*')) {
                if (++visited > 15000) return found;
                if (element.shadowRoot) found.push(element.shadowRoot);
            }
        }
        return found;
    }
    function visible(element) {
        if (!element.isConnected || element.closest('[hidden],[inert],[aria-hidden="true"]')) return false;
        const style = getComputedStyle(element);
        const rect = element.getBoundingClientRect();
        return style.display !== 'none' && style.visibility !== 'hidden' && rect.width > 0 && rect.height > 0;
    }
    function label(element) {
        const root = element.getRootNode();
        const labelled = (element.getAttribute('aria-labelledby') ?? '').split(/\s+/).map(id => root.getElementById?.(id)?.textContent ?? '').join(' ');
        return [...new Set([element.getAttribute('aria-label'), labelled, element.getAttribute('title'), element.getAttribute('data-tooltip'), element.value, element.innerText || element.textContent].filter(Boolean))].join(' ').slice(0, 300);
    }
    function evidence(element, direction, videos) {
        if (!visible(element) || element.matches(':disabled,[aria-disabled="true"]')) return null;
        const text = normalize(label(element));
        if (/реклам|advert|skip ad|перемот|rewind|forward.{0,8}\d|\d.{0,8}(?:сек|seconds)/u.test(text)) return null;
        const next = /(?:следующ\p{L}*|next)\s+(?:\p{L}+\s+)?(?:сери\p{L}*|эпизод\p{L}*|episode)/u;
        const previous = /(?:предыдущ\p{L}*|прошл\p{L}*|previous|prev)\s+(?:\p{L}+\s+)?(?:сери\p{L}*|эпизод\p{L}*|episode)/u;
        const wanted = direction === 'next' ? next : previous;
        const opposite = direction === 'next' ? previous : next;
        if (opposite.test(text)) return null;
        let score = wanted.test(text) ? 100 : 0;
        // Generic Next/Previous is accepted only inside a container also holding
        // a real video, never a carousel or the site's general page navigation.
        const generic = direction === 'next' ? /^(?:next|следующая|следующий|далее)$/u : /^(?:previous|prev|предыдущая|предыдущий|назад)$/u;
        const player = element.closest('[class*="player"],[id*="player"],[data-player],[role="application"]');
        if (!score && generic.test(text) && player && videos.some(video => player.contains(video))) score = 70;
        if (!score) return null;
        const anchor = element.closest('a[href]');
        const href = anchor?.href ?? '';
        if (href && !/^https?:/i.test(href) && !href.startsWith(location.origin + '/')) return null;
        return { label: label(element).slice(0, 180), score, href };
    }
    let choices = new Map();
    function probe(direction) {
        if (!['next', 'previous'].includes(direction)) throw new Error('Unknown episode direction.');
        choices = new Map();
        const allRoots = roots();
        const videos = allRoots.flatMap(root => [...root.querySelectorAll('video')]).filter(visible);
        const candidates = [];
        const seen = new Set();
        for (const root of allRoots) {
            for (const element of [...root.querySelectorAll('button,a[href],[role="button"],input[type="button"]')].slice(0, 2000)) {
                if (seen.has(element)) continue;
                seen.add(element);
                const info = evidence(element, direction, videos);
                if (!info) continue;
                const token = crypto.randomUUID();
                choices.set(token, { element, direction, info });
                candidates.push({ token, ...info });
            }
        }
        return { videoCount: videos.length, playing: videos.some(v => !v.paused && !v.ended), candidates, documentUrl: location.href };
    }
    function activate(token) {
        if (document.visibilityState === 'hidden') return { accepted: false, error: 'tab_changed', message: 'Вкладка больше не активна. Нажатие отменено.' };
        const choice = choices.get(token);
        choices.clear();
        if (!choice) return { accepted: false, error: 'stale_element', message: 'Кнопка изменилась. Повторите поиск.' };
        const videos = roots().flatMap(root => [...root.querySelectorAll('video')]).filter(visible);
        const actual = evidence(choice.element, choice.direction, videos);
        if (!actual || actual.label !== choice.info.label || actual.href !== choice.info.href)
            return { accepted: false, error: 'stale_element', message: 'Страница изменилась до нажатия. Повторите команду.' };
        choice.element.click();
        return { accepted: true, error: null, message: 'Нажата кнопка: ' + actual.label };
    }
    globalThis.PcControlEpisodes = { probe, activate };
})();
