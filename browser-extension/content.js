chrome.runtime.onMessage.addListener((message, sender, reply) => {
    if (sender.id !== chrome.runtime.id) return;
    try {
        if (message.kind === 'episode-probe') reply(PcControlEpisodes.probe(message.direction));
        else if (message.kind === 'episode-activate') reply(PcControlEpisodes.activate(message.token));
    } catch (error) { reply({ error: 'page_error', message: error.message }); }
});
