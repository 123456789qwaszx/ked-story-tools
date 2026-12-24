using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;

namespace St.App;

public partial class MainWindow
{
    internal enum BottomTab { Timing, Stage, Commands }
    internal enum StageView { Changes, All, Visible }

    private const double ObjectWidth = 400;
    private readonly Grid _dockBody = new();
    private readonly ScrollViewer _stageScroll = DetailScroll();
    private readonly ScrollViewer _commandScroll = DetailScroll();
    private readonly ComboBox _stageFilter = new()
    {
        ItemsSource = new[] { "변경만", "전체 자리", "등장 중" },
        Width = 106, MinHeight = 26, FontSize = 12, Padding = new Thickness(6, 2),
        HorizontalAlignment = HorizontalAlignment.Right,
    };
    private readonly Dictionary<BottomTab, ToggleButton> _dockButtons = [];
    private BottomTab _previousTab = BottomTab.Timing;
    internal BottomTab ActiveTab => _settings.StageSummaryOpen ? BottomTab.Stage
        : _settings.StepListOpen ? BottomTab.Commands : BottomTab.Timing;
    internal bool StepListOpen => ActiveTab == BottomTab.Commands;
    internal int ShownStepRows { get; private set; }
    internal string StepListLabel { get; private set; } = "";
    internal StageView StageMode => (StageView)_stageFilter.SelectedIndex;

    private static ScrollViewer DetailScroll() => new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Padding = new Thickness(12, 2, 12, 8),
    };

    private Control BuildBottomDock(Control timing)
    {
        StackPanel tabs = new() { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _timelineFold } };
        foreach (var (tab, title) in new[] { (BottomTab.Timing, "타이밍"), (BottomTab.Stage, "객체"), (BottomTab.Commands, "커맨드 목록") })
        {
            ToggleButton button = new() { Content = title, Classes = { "compact" }, VerticalAlignment = VerticalAlignment.Center };
            button.Click += (_, _) => ChooseBottomTab(tab);
            _dockButtons.Add(tab, button);
            tabs.Children.Add(button);
        }
        ToolTip.SetTip(_dockButtons[BottomTab.Stage], "선택 시점의 객체 상태와 이전 줄의 차이");
        ToolTip.SetTip(_stageFilter, "이 줄에서 변경된 속성만 · 모든 대상 · 현재 보이는 인물만");
        _stageFilter.SelectedIndex = Math.Clamp(_settings.StageFilter, 0, 2);
        _stageFilter.SelectionChanged += (_, _) =>
        {
            _settings.StageFilter = _stageFilter.SelectedIndex;
            _settings.Save(_settingsPath);
            _stageScroll.Offset = default;
            RefreshBottomDetails();
        };
        Grid head = new()
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(10, 5, 10, 5),
            Children = { tabs, _stageFilter },
        };
        Grid.SetColumn(_stageFilter, 1);
        DockPanel.SetDock(head, Dock.Top);
        head.HorizontalAlignment = HorizontalAlignment.Left;
        head.Width = ObjectWidth - head.Margin.Left - head.Margin.Right;
        _stageScroll.Name = "ObjectScroll";
        _stageScroll.Width = ObjectWidth;
        _stageScroll.HorizontalAlignment = HorizontalAlignment.Left;
        _stageScroll.BringIntoViewOnFocusChange = false;
        _dockBody.Children.Add(timing);
        _dockBody.Children.Add(_stageScroll);
        _dockBody.Children.Add(_commandScroll);
        BuildObjectTools();
        SyncBottomTabs();
        return new Border
        {
            BorderBrush = Palette.Line, BorderThickness = new Thickness(0, 1, 0, 0), Background = Palette.Panel,
            Child = new DockPanel { Children = { head, _objectTools, _dockBody } },
        };
    }

    private void SyncBottomTabs()
    {
        foreach (var (tab, button) in _dockButtons)
        {
            button.IsChecked = tab == ActiveTab;
            _dockBody.Children[(int)tab].IsVisible = tab == ActiveTab;
        }
        _stageFilter.IsVisible = ActiveTab == BottomTab.Stage;
        SyncObjectTools();
    }

    internal void ChooseBottomTab(BottomTab tab)
    {
        if (ActiveTab != BottomTab.Stage) _previousTab = ActiveTab;
        if (tab != BottomTab.Timing) StopTimelinePlayback();
        _settings.StepListOpen = tab == BottomTab.Commands;
        _settings.StageSummaryOpen = tab == BottomTab.Stage;
        _settings.Save(_settingsPath);
        SyncBottomTabs();
        if (TimelineCollapsed) SetTimelineCollapsed(false);
        RefreshBottomDetails();
    }

    internal void SetStageOpen(bool open) => ChooseBottomTab(open ? BottomTab.Stage : _previousTab);
    internal void SetStepListOpen(bool open) => ChooseBottomTab(open ? BottomTab.Commands : BottomTab.Timing);
    internal void SetStageMode(StageView mode) => _stageFilter.SelectedIndex = (int)mode;

    private void ClearBottomDetails()
    {
        _slotVisuals.Clear();
        ShownStage = [];
        ShownStepRows = 0;
        _stageScroll.Content = null;
        _commandScroll.Content = null;
    }

    private void RefreshBottomDetails()
    {
        ClearBottomDetails();
        if (SelectedLine is not { } line || ShownOutline is not { } outline) return;
        int commands = outline.Steps.SelectMany(s => s.Commands.Concat(s.Folded)).Select(c => c.Address).Distinct().Count();
        int folded = outline.Steps.Sum(s => s.Folded.Count);
        StepListLabel = $"앵커 {outline.Steps.Count} · 커맨드 {commands}" + (folded > 0 ? $" · 접어 둔 것 {folded}" : "");
        ToolTip.SetTip(_dockButtons[BottomTab.Commands], StepListLabel);
        if (ActiveTab == BottomTab.Stage)
        {
            _stageScroll.Content = StagePanel(line);
        }
        else if (StepListOpen)
        {
            StackPanel list = new() { Spacing = 6 };
            list.Children.Add(new TextBlock { Text = StepListLabel, Foreground = Palette.Dim, FontSize = 11 });
            foreach (var step in outline.Steps)
            {
                list.Children.Add(BuildStep(step));
                ShownStepRows++;
            }
            _commandScroll.Content = list;
        }
    }
}
