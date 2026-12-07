(() => {
    const fixture = document.getElementById('fixture');
    const results = [];
    function test(name, html, check) {
        fixture.innerHTML = html;
        try { check(); results.push({ name, passed: true }); }
        catch (error) { results.push({ name, passed: false, error: error.message }); }
    }
    const eq = (actual, expected) => { if (actual !== expected) throw new Error(`Expected ${expected}, got ${actual}`); };
    test('Russian episode label', '<video></video><button>Следующая серия</button>', () => eq(PcControlEpisodes.probe('next').candidates.length, 1));
    test('Previous uses a separate element', '<video></video><button aria-label="Previous episode">◀</button><button title="Next episode">▶</button>', () => {
        const probe = PcControlEpisodes.probe('previous'); eq(probe.candidates.length, 1); eq(probe.candidates[0].label.includes('Previous'), true);
    });
    test('Generic Next only inside real player', '<video></video><button>Next</button><div class="carousel"><button>Next</button></div>', () => eq(PcControlEpisodes.probe('next').candidates.length, 0));
    test('Generic player control', '<div class="video-player"><video></video><button aria-label="Next">Next</button></div>', () => eq(PcControlEpisodes.probe('next').candidates.length, 1));
    test('Hidden and disabled buttons ignored', '<video></video><button hidden>Next episode</button><button disabled>Next episode</button><button aria-disabled="true">Next episode</button>', () => eq(PcControlEpisodes.probe('next').candidates.length, 0));
    test('Never seek, skip advertising or select a chapter', '<video></video><button>Вперёд 30 секунд</button><button>Skip ad next episode</button><button>Next chapter</button>', () => eq(PcControlEpisodes.probe('next').candidates.length, 0));
    test('Ambiguous controls are returned for refusal by coordinator', '<video></video><button>Next episode</button><button>Следующая серия</button>', () => eq(PcControlEpisodes.probe('next').candidates.length, 2));
    test('Changed element cannot be clicked', '<video></video><button>Next episode</button>', () => {
        const { token } = PcControlEpisodes.probe('next').candidates[0]; fixture.querySelector('button').textContent = 'Delete';
        eq(PcControlEpisodes.activate(token).accepted, false);
    });
    test('One click, without changing playback time', '<video></video><button>Next episode</button>', () => {
        let clicks = 0; fixture.querySelector('button').addEventListener('click', () => clicks++);
        const { token } = PcControlEpisodes.probe('next').candidates[0];
        eq(PcControlEpisodes.activate(token).accepted, true); eq(clicks, 1);
        eq(PcControlEpisodes.activate(token).accepted, false); eq(clicks, 1);
    });
    test('Detached element cannot be clicked', '<video></video><button>Next episode</button>', () => {
        const { token } = PcControlEpisodes.probe('next').candidates[0]; fixture.querySelector('button').remove();
        eq(PcControlEpisodes.activate(token).accepted, false);
    });
    test('Open Shadow DOM', '<video></video><div id="shadow"></div>', () => {
        fixture.querySelector('#shadow').attachShadow({mode:'open'}).innerHTML = '<button aria-label="Следующая серия">▶</button>';
        eq(PcControlEpisodes.probe('next').candidates.length, 1);
    });
    fixture.innerHTML = '';
    document.getElementById('results').textContent = JSON.stringify({ passed: results.filter(r => r.passed).length, failed: results.filter(r => !r.passed), results });
    document.body.dataset.complete = 'true';
})();
