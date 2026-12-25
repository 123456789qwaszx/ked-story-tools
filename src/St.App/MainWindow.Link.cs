using Avalonia.Controls;
using St.Authoring.Composing;

namespace St.App;

public partial class MainWindow
{
    private string? _pendingStaging;
    internal Window? StartDialog { get; private set; }

    private void ConfirmStart(ComposeSettings paths, string? line)
    {
        if (StartDialog != null) { StartDialog.Activate(); return; }
        _pendingStaging = paths.Staging;
        var start = new Button { Content = "연출 시작" };
        var cancel = new Button { Content = "취소" };
        var dialog = new Window
        {
            Title = "연출 시작",
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20), Spacing = 12,
                Children = { new TextBlock { Text = $"{paths.Project}\n대사를 story/staging에 복사해 연출을 시작합니다." }, start, cancel }
            }
        };
        StartDialog = dialog;
        dialog.Closed += (_, _) => { StartDialog = null; _pendingStaging = null; };
        start.Click += (_, _) => BeginStaging(paths, line);
        cancel.Click += (_, _) => dialog.Close();
        dialog.Show(this);
    }

    internal void BeginStaging(ComposeSettings paths, string? line)
    {
        try
        {
            if (_pendingStaging != paths.Staging || ComposeSettings.Load(paths.Staging) != paths) return;
            paths.BeginStaging();
            StartDialog?.Close();
            OpenStartPath(paths.Staging, line);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _status.Text = ex.Message;
        }
    }
}
