using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

public partial class MainWindow
{
    internal enum ObjectView { All, Highlight, Only }
    private sealed record ObjectSelection(string Chapter, string Scene, string Stage, SlotOrigin Origin);
    private ObjectSelection? _objectSelection;
    internal string? SelectedSlot => _objectSelection?.Origin.Slot;
    internal ObjectView ObjectMode { get; private set; } = ObjectView.Highlight;

    private readonly TextBlock _objectName = new()
    {
        FontSize = 12, Foreground = Palette.Strong, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
    private readonly StackPanel _objectModes = new() { Orientation = Orientation.Horizontal, Spacing = 3 };
    private readonly DockPanel _objectTools = new() { Margin = new Thickness(10, 0, 10, 4), IsVisible = false };

    private void BuildObjectTools()
    {
        var release = SmallButton("해제");
        release.Click += (_, _) => SelectObject(null);
        DockPanel.SetDock(release, Dock.Right);
        _objectTools.Children.Add(release);
        foreach (var label in new[] { "전체", "강조", "선택만" })
        {
            var mode = (ObjectView)_objectModes.Children.Count;
            var button = new ToggleButton { Content = label, Classes = { "compact" } };
            button.Click += (_, _) => SetObjectMode(mode);
            _objectModes.Children.Add(button);
        }
        _objectModes.Margin = new Thickness(4, 0, 6, 0);
        DockPanel.SetDock(_objectModes, Dock.Right);
        _objectTools.Children.Add(_objectModes);
        _objectTools.Children.Add(_objectName);
        DockPanel.SetDock(_objectTools, Dock.Top);
    }

    internal void SetObjectMode(ObjectView mode)
    {
        ObjectMode = mode;
        if (SelectedLine is { } line) RefreshTimeline(line);
    }

    internal void SelectObject(StageRow? row)
    {
        if (row != null && (row.Kind != StageTarget.Character || row.Origin == null || !ShownStage.Contains(row))) return;
        _objectSelection = row == null ? null : new(Chapter!.Id, Scene!.Id, row.Stage, row.Origin!);
        if (SelectedLine is { } line) RefreshTimeline(line);
        // 손으로 바꾼 슬롯과 카드의 인자는 유지한다. 자동으로 넣은 칸만 새 선택을 따른다.
        if (Pending.Count == 1 && Pending[0] is { AutoTarget: { } previous } pending &&
            pending.Values[0] == previous.Slot)
        {
            pending.AutoTarget = null;
            pending.Values[0] = string.Empty;
            PrefillObject(pending);
            RefreshInspector();
            RefreshConsoleTitle();
        }
        // 선택할 때 기존 행과 스크롤 뷰를 그대로 유지한다.
        foreach (var (item, strip, name) in _slotVisuals)
        {
            bool selected = SameObject(item);
            strip.Background = selected ? Palette.Picked : null;
            name.Foreground = selected ? Palette.PickedEdge : Palette.Strong;
        }
        RefreshCatalogColumn();
    }

    private readonly List<(StageRow Row, Grid Strip, TextBlock Name)> _slotVisuals = [];

    private void SyncObjectTools()
    {
        _objectTools.IsVisible = !TimelineCollapsed && SelectedSlot != null && ActiveTab != BottomTab.Stage;
        _objectModes.IsVisible = ActiveTab == BottomTab.Timing;
    }

    private bool SameObject(StageRow row) => _objectSelection is { } selected &&
        Chapter?.Id == selected.Chapter && Scene?.Id == selected.Scene &&
        row.Stage == selected.Stage && row.Origin == selected.Origin && row.Kind == StageTarget.Character;

    private void ForgetObject()
    {
        _objectSelection = null;
        _objectTools.IsVisible = false;
    }

    private void ApplyObjectView(LibraryLine line)
    {
        if (_objectSelection == null || ShownTimeline == null) return;
        var snapshot = ObjectSnapshot(line, out _);
        var row = snapshot.After.FirstOrDefault(SameObject);
        if (row == null || _stageCache is not { } cache)
        {
            ForgetObject();
            RefreshCatalogColumn();
            return;
        }

        _objectName.Text = $"{row.Slot} · {row.Target}";
        ToolTip.SetTip(_objectName, $"{row.Stage} / {row.Slot} · {row.Target} · 새 캐릭터 명령의 대상");
        SyncObjectTools();
        foreach (var button in _objectModes.Children.Cast<ToggleButton>())
            button.IsChecked = _objectModes.Children.IndexOf(button) == (int)ObjectMode;

        if (ObjectMode == ObjectView.All) return;
        var addresses = cache.History.Moments(line.Read)
            .Where(m => m.Declaration == row.Declaration)
            .Select(m => CommandAddress.Of(line.Read, m.Command)).OfType<CommandAddress>().ToHashSet();
        ShownTimeline = ShownTimeline.ForObject(addresses, ObjectMode == ObjectView.Only);
    }

    // 줄 끝에 보이는 객체라도 실제로 삽입할 위치에 같은 선언이 살아 있어야 한다.
    private StageRow? ObjectAt(string anchor, float? delay)
    {
        if (_objectSelection == null || SelectedLine is not { } line || _stageCache is not { } cache ||
            !ReferenceEquals(cache.Episode, Episode)) return null;
        var moments = cache.History.Moments(line.Read);
        var point = FreshBeat == anchor && _pickedWord is { } word
            ? moments.LastOrDefault(m => m.Start <= ShownTimeline?.RevealTimeOf(ShownWords[word].Position))
            : AtInsertionPoint(line.Read, moments, anchor, delay);
        var live = cache.History.Through(line.Read, point).After.FirstOrDefault(SameObject);
        return live != null && cache.History.CanAddress(line.Read, point, live.Slot!) ? live : null;
    }

    private void PrefillObject(PendingCommand pending)
    {
        float? delay = pending.AtNeedle is { } at && at.Anchor == pending.Anchor ? at.Delay : null;
        if (!CharacterCommands.CanPrefill(pending.Spec) || ObjectAt(pending.Anchor, delay) is not { } live)
            return;
        pending.Values[0] = live.Slot!;
        pending.AutoTarget = live.Origin;
    }
}
