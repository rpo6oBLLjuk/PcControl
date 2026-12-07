using PcControl.Core;

namespace PcControl.Tray;

public partial class Form1
{
    protected override void OnLoad(EventArgs e)
    {
        AddMediaControls();
        AddMonitorControls();
        base.OnLoad(e);
    }

    private void AddMediaControls()
    {
        var panel = new FlowLayoutPanel
        {
            Location = new Point(20, 375), AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false
        };
        panel.Controls.Add(new Label { Text = "Медиа Windows:", AutoSize = true, Margin = new Padding(0, 8, 12, 0) });
        foreach (var (title, command) in new[]
        {
            ("Предыдущий", MediaCommands.Previous), ("Следующий", MediaCommands.Next),
            ("Пауза", MediaCommands.Pause), ("Продолжить", MediaCommands.Play),
            ("−30 с", MediaCommands.Backward30), ("+30 с", MediaCommands.Forward30),
            ("Пред. серия", MediaCommands.EpisodePrevious), ("След. серия", MediaCommands.EpisodeNext)
        })
        {
            var button = new Button { Text = title, AutoSize = true };
            button.Click += async (_, _) =>
            {
                try
                {
                    var result = await _pipeClient.SendMediaAsync(command);
                    _audioStatusLabel.Text = result.Accepted ? $"Медиа: {title}" : result.Message;
                }
                catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
                {
                    _audioStatusLabel.Text = $"Ошибка медиа: {exception.Message}";
                }
            };
            panel.Controls.Add(button);
        }
        Controls.Add(panel);
        ClientSize = new Size(Math.Max(ClientSize.Width, panel.Left + panel.PreferredSize.Width + 20), ClientSize.Height);
    }
}
