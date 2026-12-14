using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;
using St.Authoring.Reading;
using St.Authoring.Settings;

namespace St.App;

public partial class MainWindow
{
    private readonly ToggleButton _starFilter = new() { Content = "★ 북마크", Classes = { "compact" } };
    private readonly ComboBox _workFilter = new() { MinWidth = 140, FontSize = 12 };

    private static string WorkLabel(WorkState state) => state switch
    {
        WorkState.Editing => "작업 중",
        WorkState.Review => "검토 필요",
        WorkState.Done => "완료",
        _ => "미지정",
    };

    // 같은 파일을 폴더 또는 단독으로 열어도 같은 표시를 읽는다. 원문 행 번호는 편집할 때 달라진다.
    private static string? MarkKey(LibraryLine line) => line.Id is { Length: > 0 } id
        ? Path.GetFullPath(line.File.Script.Path) + "\n" + id : null;

    internal LineMark MarkFor(LibraryLine line)
        => MarkKey(line) is { } key ? _settings.LineMarks.GetValueOrDefault(key) : default;

    internal bool ToggleStar(LibraryLine line)
    {
        var mark = MarkFor(line);
        return SaveMark(line, mark with { Starred = !mark.Starred });
    }

    internal bool SetWork(LibraryLine line, WorkState state)
        => SaveMark(line, MarkFor(line) with { State = state });

    private bool SaveMark(LibraryLine line, LineMark mark)
    {
        if (MarkKey(line) is not { } key)
        {
            _status.Text = "LineId가 있어야 작업 표시를 저장할 수 있습니다.";
            return false;
        }
        if (mark == default)
        {
            _settings.LineMarks.Remove(key);
        }
        else
        {
            _settings.LineMarks[key] = mark;
        }
        _settings.Save(_settingsPath);
        _rowEpisode = null;
        RefreshLibrary();
        _status.Text = $"{line.Id} · {(mark.Starred ? "★ 북마크 · " : "")}{WorkLabel(mark.State)}";
        return true;
    }

    private void AddMarkActions(ContextMenu menu, LibraryLine line)
    {
        var mark = MarkFor(line);
        bool canMark = MarkKey(line) is not null;
        MenuItem star = new() { Header = canMark ? mark.Starred ? "★ 북마크 해제" : "☆ 북마크 추가" : "LineId 없음", IsEnabled = canMark };
        star.Click += (_, _) => ToggleStar(line);
        menu.Items.Add(star);
        menu.Items.Add(new Separator());
        foreach (var state in Enum.GetValues<WorkState>())
        {
            MenuItem item = new() { Header = (mark.State == state ? "✓ " : "　") + WorkLabel(state), IsEnabled = canMark };
            item.Click += (_, _) => SetWork(line, state);
            menu.Items.Add(item);
        }
    }

    private static IBrush WorkColor(WorkState state) => state switch
    {
        WorkState.Review => Palette.Warning,
        WorkState.Done => Palette.Edited,
        _ => Palette.PickedEdge,
    };

    private Control MarkGutter(StoryPlace place, TextBlock number, bool current)
    {
        LibraryLine line = place.Line;
        LineMark mark = MarkFor(line);
        StackPanel gutter = new()
        {
            VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent,
            Children = { number }, Spacing = 2,
        };
        if (mark.Starred || (current && line.Id is not null))
        {
            gutter.Children.Add(new TextBlock
            {
                Text = mark.Starred ? "★" : "☆", FontSize = 14,
                Foreground = mark.Starred ? Palette.Warning : Palette.Faint,
            });
        }
        if (mark.State != WorkState.None)
        {
            gutter.Children.Add(new TextBlock
            {
                Text = mark.State switch { WorkState.Review => "검토", WorkState.Done => "완료", _ => "작업" },
                FontSize = 10, Foreground = WorkColor(mark.State),
            });
        }
        AttachMarkerMenu(gutter, line);
        ToolTip.SetTip(gutter, $"{place.Episode.Title} · {place.Index + 1}/{place.Episode.Lines.Count}줄 · {WorkLabel(mark.State)}\n클릭으로 북마크 전환 · 우클릭으로 작업 상태와 재생 시작점 지정");
        gutter.Cursor = new Cursor(StandardCursorType.Hand);
        gutter.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(gutter).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                ToggleStar(line);
            }
        };
        return gutter;
    }

    private void AddMarkBadge(Panel row, LibraryLine line)
    {
        var mark = MarkFor(line);
        if (mark.Starred)
        {
            row.Children.Add(new TextBlock { Text = "★", FontSize = 12, Foreground = Palette.Warning });
        }
        if (mark.State != WorkState.None)
        {
            row.Children.Add(new TextBlock { Text = WorkLabel(mark.State), FontSize = 11, Foreground = WorkColor(mark.State) });
        }
    }

    private int MarkFilterCount => (_starFilter.IsChecked == true ? 1 : 0) + (_workFilter.SelectedIndex > 0 ? 1 : 0);

    private Control BuildMarkFilter()
    {
        _workFilter.ItemsSource = new[] { "모든 작업 상태" }.Concat(Enum.GetValues<WorkState>().Select(WorkLabel)).ToList();
        _workFilter.SelectedIndex = 0;
        _starFilter.IsCheckedChanged += (_, _) => RefreshLibrary();
        _workFilter.SelectionChanged += (_, _) => RefreshLibrary();
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _starFilter, _workFilter } };
    }

    private bool PassesMark(LibraryLine line)
    {
        if (MarkFilterCount == 0)
        {
            return true;
        }
        var mark = MarkFor(line);
        return (_starFilter.IsChecked != true || mark.Starred)
            && (_workFilter.SelectedIndex <= 0 || (int)mark.State == _workFilter.SelectedIndex - 1);
    }

    internal void SetMarkFilter(bool starred, WorkState? state)
    {
        _starFilter.IsChecked = starred;
        _workFilter.SelectedIndex = state is { } work ? (int)work + 1 : 0;
    }
}
