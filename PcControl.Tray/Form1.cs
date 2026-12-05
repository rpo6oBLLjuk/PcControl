using PcControl.Core;

namespace PcControl.Tray;

public partial class Form1 : Form
{
    private readonly PipeClient _pipeClient = new();
    private readonly Label _statusLabel = new();
    private readonly Label _audioStatusLabel = new();
    private readonly ComboBox _deviceComboBox = new();
    private readonly TrackBar _volumeTrackBar = new();
    private readonly CheckBox _muteCheckBox = new();
    private readonly NumericUpDown _shutdownDelay = new();
    private readonly NotifyIcon _notifyIcon = new();
    private readonly System.Windows.Forms.Timer _refreshTimer = new() { Interval = 3000 };
    private bool _updatingAudio;

    public Form1()
    {
        InitializeComponent();
        Text = "PcControl";
        StartPosition = FormStartPosition.CenterScreen;

        _statusLabel.AutoSize = true;
        _statusLabel.Location = new Point(20, 20);
        _statusLabel.Text = "Проверка подключения к службе...";

        var refreshButton = new Button
        {
            AutoSize = true,
            Location = new Point(20, 55),
            Text = "Обновить"
        };
        refreshButton.Click += async (_, _) => await RefreshStatusAsync();
        Controls.Add(_statusLabel);
        Controls.Add(refreshButton);

        Controls.Add(new Label { AutoSize = true, Location = new Point(20, 100), Text = "Аудиовыход:" });
        _deviceComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _deviceComboBox.Location = new Point(20, 125);
        _deviceComboBox.Size = new Size(430, 23);
        Controls.Add(_deviceComboBox);

        var selectDeviceButton = new Button
        {
            AutoSize = true,
            Location = new Point(465, 123),
            Text = "Выбрать"
        };
        selectDeviceButton.Click += async (_, _) => await SetDefaultDeviceAsync();
        Controls.Add(selectDeviceButton);

        Controls.Add(new Label { AutoSize = true, Location = new Point(20, 170), Text = "Громкость:" });
        _volumeTrackBar.Minimum = 0;
        _volumeTrackBar.Maximum = 100;
        _volumeTrackBar.TickFrequency = 10;
        _volumeTrackBar.Location = new Point(20, 195);
        _volumeTrackBar.Size = new Size(430, 45);
        Controls.Add(_volumeTrackBar);

        var setVolumeButton = new Button
        {
            AutoSize = true,
            Location = new Point(465, 195),
            Text = "Применить"
        };
        setVolumeButton.Click += async (_, _) => await SetVolumeAsync();
        Controls.Add(setVolumeButton);

        _muteCheckBox.AutoSize = true;
        _muteCheckBox.Location = new Point(20, 245);
        _muteCheckBox.Text = "Без звука";
        _muteCheckBox.CheckedChanged += async (_, _) => await SetMuteAsync();
        Controls.Add(_muteCheckBox);

        _audioStatusLabel.AutoSize = true;
        _audioStatusLabel.Location = new Point(20, 275);
        Controls.Add(_audioStatusLabel);

        Controls.Add(new Label { AutoSize = true, Location = new Point(20, 320), Text = "Задержка выключения (сек.):" });
        _shutdownDelay.Minimum = 0;
        _shutdownDelay.Maximum = 86400;
        _shutdownDelay.Location = new Point(190, 317);
        _shutdownDelay.Width = 100;
        Controls.Add(_shutdownDelay);

        var shutdownButton = new Button
        {
            AutoSize = true,
            Location = new Point(310, 315),
            Text = "Выключить ПК"
        };
        shutdownButton.Click += async (_, _) => await RequestShutdownAsync();
        Controls.Add(shutdownButton);

        var cancelShutdownButton = new Button
        {
            AutoSize = true,
            Location = new Point(465, 315),
            Text = "Отменить выключение"
        };
        cancelShutdownButton.Click += async (_, _) => await CancelShutdownAsync();
        Controls.Add(cancelShutdownButton);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Открыть", null, (_, _) => ShowWindow());
        menu.Items.Add("Выход", null, (_, _) => Application.Exit());
        _notifyIcon.Icon = SystemIcons.Application;
        _notifyIcon.Text = "PcControl";
        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.Visible = true;
        _notifyIcon.DoubleClick += (_, _) => ShowWindow();

        _refreshTimer.Tick += async (_, _) => await RefreshStatusAsync();
        _refreshTimer.Start();
        Shown += async (_, _) => await RefreshStatusAsync();
        FormClosed += (_, _) =>
        {
            _refreshTimer.Stop();
            _refreshTimer.Dispose();
            _notifyIcon.Dispose();
        };
    }

    private async Task CancelShutdownAsync()
    {
        try
        {
            var result = await _pipeClient.CancelShutdownAsync();
            MessageBox.Show(result.Message, "PcControl", MessageBoxButtons.OK,
                result.Accepted ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
        {
            MessageBox.Show($"Не удалось отменить выключение: {exception.Message}", "PcControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RequestShutdownAsync()
    {
        var delaySeconds = (int)_shutdownDelay.Value;
        var message = delaySeconds == 0
            ? "Выключить компьютер немедленно?"
            : $"Выключить компьютер через {delaySeconds} секунд?";
        if (MessageBox.Show(message, "Подтверждение выключения", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            var result = await _pipeClient.RequestShutdownAsync(delaySeconds);
            MessageBox.Show(result.Message, "PcControl", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
        {
            MessageBox.Show($"Не удалось запланировать выключение: {exception.Message}", "PcControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RefreshStatusAsync()
    {
        try
        {
            var status = await _pipeClient.GetStatusAsync();
            var audio = await _pipeClient.GetAudioStatusAsync();
            _statusLabel.Text = $"Служба подключена\n{status.MachineName}\n{status.OperatingSystem}";
            _volumeTrackBar.Value = audio.VolumePercent;
            _updatingAudio = true;
            _muteCheckBox.Checked = audio.IsMuted;
            _updatingAudio = false;
            _deviceComboBox.DataSource = audio.Devices.ToList();
            _deviceComboBox.DisplayMember = nameof(AudioDeviceInfo.Name);
            _deviceComboBox.ValueMember = nameof(AudioDeviceInfo.Id);
            if (audio.CurrentDeviceId is not null)
            {
                _deviceComboBox.SelectedValue = audio.CurrentDeviceId;
            }

            _audioStatusLabel.Text = $"Громкость: {audio.VolumePercent}%" +
                (audio.IsMuted ? " (без звука)" : string.Empty);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
        {
            _statusLabel.Text = $"Служба недоступна ({exception.GetType().Name})";
        }
    }

    private async Task SetVolumeAsync()
    {
        try
        {
            var audio = await _pipeClient.SetVolumeAsync(_volumeTrackBar.Value);
            _volumeTrackBar.Value = audio.VolumePercent;
            _audioStatusLabel.Text = $"Громкость: {audio.VolumePercent}%";
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
        {
            _audioStatusLabel.Text = $"Ошибка громкости ({exception.GetType().Name})";
        }
    }

    private async Task SetMuteAsync()
    {
        if (_updatingAudio || !IsHandleCreated || !_muteCheckBox.Focused)
        {
            return;
        }

        try
        {
            var audio = await _pipeClient.SetMuteAsync(_muteCheckBox.Checked);
            _muteCheckBox.Checked = audio.IsMuted;
            _audioStatusLabel.Text = audio.IsMuted ? "Режим без звука включён" : "Режим без звука выключен";
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
        {
            _audioStatusLabel.Text = $"Ошибка mute ({exception.GetType().Name})";
        }
    }

    private async Task SetDefaultDeviceAsync()
    {
        if (_deviceComboBox.SelectedItem is not AudioDeviceInfo device)
        {
            return;
        }

        try
        {
            var audio = await _pipeClient.SetDefaultDeviceAsync(device.Id);
            _audioStatusLabel.Text = $"Активное устройство: {audio.Devices.FirstOrDefault(x => x.IsDefault)?.Name ?? device.Name}";
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
        {
            _audioStatusLabel.Text = $"Ошибка устройства ({exception.GetType().Name})";
        }
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }
}
