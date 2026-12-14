using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

public partial class MainWindow
{
    private readonly Border _upgradeBar = new() { IsVisible = false, Background = Palette.WarningSoft, Padding = new Thickness(8, 3) };
    private readonly Button _upgradeList = new() { Foreground = Palette.Warning };
    private readonly Button _upgradeNow = new();
    private LibraryFile? _upgradeFile;
    internal IReadOnlyList<LegacyItem> OldNotation { get; private set; } = [];

    private Control BuildUpgradeBar()
    {
        DockPanel.SetDock(_upgradeBar, Dock.Top);
        DockPanel.SetDock(_upgradeNow, Dock.Right);
        _upgradeNow.Click += (_, _) => UpgradeCurrentFile();
        Flyout details = new();
        details.Opening += (_, _) =>
        {
            StackPanel rows = new() { Spacing = 8, Width = 306 };
            foreach (LegacyItem item in OldNotation)
            {
                Button row = new()
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Content = new TextBlock
                    {
                        TextWrapping = TextWrapping.Wrap,
                        Text = $"{item.Row}행 · {item.LineId}/{item.Anchor}\n{item.Before} → {item.After ?? "유지"}"
                            + (item.Review == null ? "" : $"\n손으로 볼 것 — {item.Review}"),
                    },
                };
                row.Click += (_, _) =>
                {
                    details.Hide();
                    if (item.LineId.Length > 0) SelectLine(item.LineId);
                };
                rows.Children.Add(row);
            }
            details.Content = new ScrollViewer { MaxHeight = 320, Content = rows };
        };
        _upgradeList.Flyout = details;
        _upgradeBar.Child = new DockPanel { Children = { _upgradeNow, _upgradeList } };
        return _upgradeBar;
    }

    // 같은 파일 안에서 줄을 넘길 때는 이전 검사를 쓴다. 고치거나 되돌리면 LibraryFile이 바뀐다.
    private void RefreshUpgradeBar()
    {
        if (ReferenceEquals(_upgradeFile, SelectedLine?.File)) return;
        _upgradeFile = SelectedLine?.File;
        OldNotation = _upgradeFile == null ? [] : LegacyNotation.Scan(_upgradeFile.Read);
        _upgradeBar.IsVisible = OldNotation.Count > 0;
        int review = OldNotation.Count(i => i.Review != null);
        int count = OldNotation.Count(i => i.After != null);
        _upgradeList.Content = $"옛 표기 {OldNotation.Count}곳" + (review > 0 ? $" · 검토 {review}곳" : "") + " ▾";
        _upgradeNow.IsVisible = count > 0;
        _upgradeNow.Content = $"이 파일 {count}곳 옮기기";
        ToolTip.SetTip(_upgradeNow, _upgradeFile?.Script.Path);
    }

    internal bool UpgradeCurrentFile()
    {
        if (_session == null || _upgradeFile == null) return false;
        LineEdit[] edits = LegacyNotation.Edits(OldNotation);
        if (edits.Length == 0) return false;
        var reviews = OldNotation.Where(i => i.Review != null).ToArray();
        EditOutcome outcome = _session.Apply(_upgradeFile.Script.Path, edits);
        _picked.Clear();
        ReloadKeepingSelection();
        _status.Text = !outcome.Ok ? $"옮기지 않았다 — {outcome.Error}"
            : _session.ComposeProblem ?? $"옛 표기 {edits.Length}곳을 옮겼다"
                + (reviews.Length == 0 ? "" : " · 검토 " + string.Join(" · ", reviews.Select(i => $"{i.Row}행 {i.Review}")));
        return outcome.Changed;
    }
}
