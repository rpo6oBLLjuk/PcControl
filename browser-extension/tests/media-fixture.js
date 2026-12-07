(async () => {
    const fixture = document.getElementById('fixture');
    const results = [];
    async function test(name, run) {
        fixture.innerHTML = '<video></video>';
        try { await run(); results.push({ name, passed: true }); }
        catch (error) { results.push({ name, passed: false, error: error.message }); }
        finally {
            for (const action of ['nexttrack', 'previoustrack']) navigator.mediaSession.setActionHandler(action, null);
        }
    }
    const eq = (a, b) => { if (a !== b) throw Error(`Expected ${b}, got ${a}`); };
    await test('Media Session next callback in the current document', async () => {
        let count = 0;
        navigator.mediaSession.setActionHandler('nexttrack', () => { count++; });
        const before = fixture.querySelector('video').currentTime;
        const p = PcControlMediaActions.probe('next');
        eq(p.hasHandler, true); eq(p.canExecute, true);
        eq((await PcControlMediaActions.activate(p.token, Date.now() + 5000)).accepted, true);
        eq(count, 1); eq(fixture.querySelector('video').currentTime, before);
    });
    await test('Media Session previous callback', async () => {
        let count = 0;
        navigator.mediaSession.setActionHandler('previoustrack', () => { count++; });
        const p = PcControlMediaActions.probe('previous');
        eq((await PcControlMediaActions.activate(p.token, Date.now() + 5000)).accepted, true); eq(count, 1);
    });
    await test('Missing next action never seeks to the end', async () => {
        const p = PcControlMediaActions.probe('next');
        eq(p.hasHandler, false); eq(p.canExecute, false);
        eq((await PcControlMediaActions.activate(p.token, Date.now() + 5000)).accepted, false);
        eq(fixture.querySelector('video').currentTime, 0);
    });
    await test('Replaced callback invalidates selection', async () => {
        let count = 0;
        navigator.mediaSession.setActionHandler('nexttrack', () => { count++; });
        const p = PcControlMediaActions.probe('next');
        navigator.mediaSession.setActionHandler('nexttrack', () => { count++; });
        eq((await PcControlMediaActions.activate(p.token, Date.now() + 5000)).error, 'stale_media'); eq(count, 0);
    });
    fixture.innerHTML = '';
    const output = document.createElement('pre'); output.id = 'media-results';
    output.textContent = JSON.stringify({ passed: results.filter(r => r.passed).length, failed: results.filter(r => !r.passed) });
    document.body.append(output); document.body.dataset.mediaComplete = 'true';
})();
