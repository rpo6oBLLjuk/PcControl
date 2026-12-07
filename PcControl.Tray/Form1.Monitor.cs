namespace PcControl.Tray;

public partial class Form1
{
    private readonly CheckBox _monitorToggle = new() { Appearance = Appearance.Button, AutoCheck = false, AutoSize = true, Enabled = false };
    private readonly System.Windows.Forms.Timer _monitorTimer = new() { Interval = 15000 };
    private bool _monitorRequest;

    private void AddMonitorControls()
    {
        ClientSize = new Size(ClientSize.Width, Math.Max(ClientSize.Height, 470));
        _monitorToggle.Text = "Второй монитор: проверка";
        _monitorToggle.Location = new Point(20, 420);
        Controls.Add(_monitorToggle);
        _monitorToggle.Click += async (_, _) =>
        {
            if (_monitorRequest) return;
            _monitorRequest = true;
            _monitorToggle.Enabled = false;
            try
            {
                var result = await _pipeClient.SetMonitorAsync(!_monitorToggle.Checked);
                _audioStatusLabel.Text = result.Accepted ? "Состояние второго монитора изменено" : result.Message;
            }
            catch (Exception error) when (error is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
            {
                _audioStatusLabel.Text = $"Монитор: {error.Message}";
            }
            finally { _monitorRequest = false; await RefreshMonitorAsync(); }
        };
        Shown += async (_, _) => await RefreshMonitorAsync();
        VisibleChanged += async (_, _) => { if (Visible && IsHandleCreated) await RefreshMonitorAsync(); };
        _monitorTimer.Tick += async (_, _) => { if (Visible) await RefreshMonitorAsync(); };
        _monitorTimer.Start();
        FormClosed += (_, _) => { _monitorTimer.Stop(); _monitorTimer.Dispose(); };
    }

    private async Task RefreshMonitorAsync()
    {
        if (_monitorRequest || IsDisposed) return;
        _monitorRequest = true;
        try
        {
            var state = await _pipeClient.GetMonitorStatusAsync();
            if (IsDisposed) return;
            _monitorToggle.Checked = state.IsEnabled;
            _monitorToggle.Enabled = state.IsAvailable;
            _monitorToggle.Text = !state.IsAvailable ? "Второй монитор: недоступен" : state.IsEnabled ? "Второй монитор: включён" : "Второй монитор: выключен";
        }
        catch (Exception error) when (error is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!IsDisposed) { _monitorToggle.Enabled = false; _monitorToggle.Text = "Второй монитор: нет связи"; }
        }
        finally { _monitorRequest = false; }
    }
}
