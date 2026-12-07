const status = document.getElementById('status');
document.getElementById('connect').onclick = async () => { const r = await chrome.runtime.sendMessage({ kind: 'connect' }); status.textContent = r.connected ? 'Подключение запрошено. Если появится «!», проверьте установку Native Messaging.' : 'Не удалось подключить PcControl.'; };
for (const direction of ['next', 'previous']) document.getElementById(direction).onclick = async () => {
    try {
        const r = await chrome.runtime.sendMessage({ kind: 'preview', direction });
        status.textContent = r.error ?? `${r.tab}\nПодходящих кнопок: ${r.candidates.length}\n${r.candidates.join('\n')}\nНажатий не выполнялось.`;
    } catch (error) { status.textContent = error.message; }
};
chrome.storage.session.get('lastResult').then(r => { status.textContent = 'Автоматически используется активная вкладка.\n' + (r.lastResult ?? ''); });
