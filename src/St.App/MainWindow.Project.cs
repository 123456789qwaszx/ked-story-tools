using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using St.Authoring.Composing;

namespace St.App;

public partial class MainWindow
{
    private void WhenShown(Action action)
    {
        if (IsVisible) action();
        else Opened += Once;
        void Once(object? sender, EventArgs e)
        {
            Opened -= Once;
            action();
        }
    }

    private async void OpenProjectStory(string root, string? startLine)
    {
        try
        {
            string stories = Path.Combine(root, ProjectFolder.StoriesFolderName);
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            string[] folders = Directory.Exists(stories) && !File.GetAttributes(stories).HasFlag(FileAttributes.ReparsePoint)
                ? Directory.EnumerateDirectories(stories, "*", options)
                    .Where(f => !Path.GetFileName(f).StartsWith('.') &&
                        !File.Exists(Path.Combine(f, ProjectFolder.FileName)) &&
                        (Directory.Exists(StoryLink.StagingOf(f)) || Directory.Exists(Path.Combine(f, "exported", "yarn"))))
                    .Order(StringComparer.OrdinalIgnoreCase).ToArray()
                : [];
            if (folders.Length == 0)
            {
                _status.Text = "연출할 이야기가 없습니다. Story Director에서 원고를 저장한 뒤 다시 열어 주세요.";
                return;
            }
            string? story = folders.Length == 1 ? folders[0] : await ChooseStory(root, folders);
            if (story != null && IsVisible && StoryLink.ProjectStoryOf(story) != null) OpenStartPath(story, startLine);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _status.Text = $"프로젝트를 열 수 없습니다. {e.Message}";
        }
    }

    private Task<string?> ChooseStory(string root, string[] folders)
    {
        var dialog = new Window
        {
            Title = "연출할 이야기 선택", Width = 440, Height = 350, MinWidth = 320, MinHeight = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var title = new TextBlock { Text = root, TextTrimming = Avalonia.Media.TextTrimming.PrefixCharacterEllipsis,
            Margin = new Thickness(0, 0, 0, 10) };
        ToolTip.SetTip(title, root);
        var list = new ListBox { ItemsSource = folders.Select(f => Path.GetFileName(f)).ToArray() };
        var open = new Button { Content = "열기", Classes = { "primary" }, IsDefault = true, IsEnabled = false };
        var cancel = new Button { Content = "취소", IsCancel = true };
        list.SelectionChanged += (_, _) => open.IsEnabled = list.SelectedIndex >= 0;
        open.Click += (_, _) => { if (list.SelectedIndex >= 0) dialog.Close(folders[list.SelectedIndex]); };
        cancel.Click += (_, _) => dialog.Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Margin = new Thickness(0, 12, 0, 0), Children = { cancel, open } };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        dialog.Content = new DockPanel { Margin = new Thickness(16), Children = { title, buttons, list } };
        return dialog.ShowDialog<string?>(this);
    }
}
