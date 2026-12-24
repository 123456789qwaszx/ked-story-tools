using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App;

public partial class MainWindow
{
    private (StoryEpisode Episode, float Speed, StageHistory History, bool Ambiguous)? _stageCache;
    internal IReadOnlyList<StageRow> ShownStage { get; private set; } = [];

    private static TextBlock StageText(string text, IBrush ink, int size = 12) => new()
    {
        Text = text, Foreground = ink, FontSize = size, TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Control StagePanel(LibraryLine line)
    {
        var snapshot = ObjectSnapshot(line, out string description);
        var sources = Library!.StoryLines.GroupBy(p => p.Line.Read).ToDictionary(g => g.Key, g => g.First());
        Button Edit(StageProperty field, Control text, string tip)
        {
            var button = SlotCell(text, tip);
            button.IsEnabled = ShownOutline?.Editable == true;
            button.Click += (_, _) => EditObject(field, button);
            if (field.HasSource && sources.TryGetValue(field.Source, out var source))
            {
                var jump = new MenuItem { Header = $"원본으로 이동 · {source.Episode.Title} {source.Index + 1:D3}줄 · {field.Change.Name}" };
                jump.Click += (_, _) => JumpToChange(source, field);
                button.ContextMenu = new ContextMenu { ItemsSource = new[] { jump } };
            }
            return button;
        }
        var panel = new StackPanel { Spacing = 6 };
        var note = StageText(description, Palette.Faint, 11);
        ToolTip.SetTip(note, "대본 기준 목표값입니다. 전환 중 실제값은 재생으로 확인하세요. 값을 우클릭하면 원본으로 이동할 수 있습니다.");
        var head = new DockPanel();
        var fill = SmallButton("자리 보충");
        fill.Click += (_, _) => PrepareSceneSlots(line, fill);
        DockPanel.SetDock(fill, Dock.Right);
        head.Children.Add(fill);
        head.Children.Add(note);
        panel.Children.Add(head);
        List<StageRow> characters = [];
        List<StageRow> shown = [];
        var rows = StageMode == StageView.Changes ? snapshot.After.Concat(snapshot.Removed) : snapshot.After;
        foreach (var row in rows)
        {
            if (StageMode == StageView.Visible && (row.Kind != StageTarget.Character || !row.Visible || row.Find("표정") is null))
            {
                continue;
            }
            var fields = row.Properties.Where(p => StageMode != StageView.Changes || snapshot.Changed(row, p)).ToList();
            if (fields.Count == 0) continue;
            shown.Add(row);
            if (row.Kind == StageTarget.Character && row.Find("등장") == null) characters.Add(row);
            else if (row.Find("등장") is { } removed)
            {
                var source = sources.GetValueOrDefault(removed.Source);
                var jump = SlotCell(SlotText($"{row.Slot} · {row.Target}   퇴장", Palette.Dim), "퇴장 원본으로 이동");
                jump.IsEnabled = source != null;
                if (source != null) jump.Click += (_, _) => JumpToChange(source, removed);
                panel.Children.Add(jump);
            }
            else panel.Children.Add(StageStrip(row, snapshot, Edit));
        }
        if (characters.Count > 0) panel.Children.Insert(1, ObjectTable(characters, snapshot, Edit));
        ShownStage = shown;
        if (shown.Count == 0)
        {
            panel.Children.Add(StageText(StageMode switch
            {
                StageView.Changes => "이번 줄에서 달라진 속성이 없습니다.",
                StageView.Visible => "현재 보이는 인물이 없습니다.",
                _ => "이 시점에 자리가 없습니다. 첫 대사에 자리를 보충하거나 슬롯을 추가하세요.",
            }, Palette.Dim));
            if (StageMode != StageView.All)
            {
                Button all = SmallButton("전체 자리 보기");
                all.Click += (_, _) => SetStageMode(StageView.All);
                panel.Children.Add(all);
            }
        }
        return panel;
    }

    private Control StageStrip(StageRow row, StageSnapshot snapshot, Func<StageProperty, Control, string, Button> edit)
    {
        bool camera = row.Kind == StageTarget.Camera;
        var area = new StackPanel { Name = camera ? "CameraTable" : "BackgroundTable" };
        var title = new DockPanel { Height = 23 };
        var add = SlotCell(SlotText("＋ 연출", Palette.PickedEdge, 11), "새 명령 추가");
        add.Flyout = new MenuFlyout { ItemsSource = StageActions(row).ToList() };
        add.IsEnabled = ShownOutline?.Editable == true;
        DockPanel.SetDock(add, Dock.Right);
        title.Children.Add(add);
        var label = SlotText(camera ? "카메라" : $"배경   {row.Slot}  ·  {(row.Visible ? "표시" : "숨김")}", Palette.Strong);
        label.FontWeight = FontWeight.SemiBold;
        title.Children.Add(label);
        area.Children.Add(title);

        void Group(string widths, params string[] keys)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths), Height = 37 };
            for (int i = 0; i < keys.Length; i++)
            {
                var field = row.Find(keys[i])!;
                var old = snapshot.Previous(row)?.Find(field.Label);
                bool changed = snapshot.Changed(row, field);
                string value = field.Value;
                string tip = changed && old != null && old.Value != value ? $"{old.Value} → {value}" : value;
                var name = SlotText(field.Label, Palette.Dim, 11);
                var text = SlotText(value, changed ? Palette.PickedEdge : Palette.Strong, 12);
                var cell = new StackPanel { Margin = new Thickness(4, 0), Children = { name, text } };
                var button = edit(field, cell, $"{field.Label} · {tip}\n{field.Command} 편집");
                button.BorderThickness = new Thickness(i == 0 ? 0 : 1, 1, 0, 0);
                button.BorderBrush = Palette.Line;
                Put(grid, i, button);
            }
            area.Children.Add(grid);
        }

        if (camera)
        {
            Group("*,*,*", "달리", "줌", "롤");
            Group("*,*,*", "트랙", "팬", "초점");
        }
        else Group("1.8*,2*,*,0.8*,1.2*", "배경", "위치", "크기", "깊이", "불투명도");
        return area;
    }

    private IEnumerable<MenuItem> StageActions(StageRow row)
    {
        foreach (var field in row.Properties.Where(f => row.Kind != StageTarget.Character || f.Label != "위치")
            .DistinctBy(f => f.Command))
        {
            string action = row.Kind != StageTarget.Character ? field.Label : field.Command switch
            {
                "move_reset" => "누적 이동 초기화",
                "rotate_by" => "상대 회전",
                "char_move_to" => "연기 이동량 추가",
                _ => ObjectLabel(field.Label),
            };
            var choice = new MenuItem { Header = $"{action}   {field.Command}" };
            choice.Click += (_, _) => AddOnObject(row, field.Command, field.Arguments);
            yield return choice;
        }
        if (row.Kind != StageTarget.Character) yield break;
        foreach (var (label, command) in new[] { ("왼쪽", "left"), ("오른쪽", "right"), ("위", "up"), ("아래", "down"), ("모션", "motion"), ("이모지", "emoji"), ("누적 회전 초기화", "rotate_reset"), ("구도 보정 초기화", "focus_reset"), ("비주얼 해제", "char_visual_clear") })
        {
            var choice = new MenuItem { Header = $"{label}   {command}" };
            choice.Click += (_, _) => AddOnObject(row, command, [row.Slot!]);
            yield return choice;
        }
    }

    internal bool AddStageProperty(StageProperty field) => EditObject(field, null);

    private bool PrepareStageAdd(string name, string[] args, string? anchor = null)
    {
        if (FindEntry(name) is not { IsCard: false } entry || !StartAdd(entry, anchor) || Pending.Count != 1)
        {
            return false;
        }
        var command = Pending[0];
        command.AutoTarget = null;
        Array.Copy(args, command.Values, Math.Min(args.Length, command.Values.Length));
        RefreshInspector();
        SetConsoleOpen(true, activate: true);
        return true;
    }

    private void JumpToChange(StoryPlace source, StageProperty field)
    {
        GoTo(source);
        if (field.Address is not { } address)
        {
            _status.Text = $"원문 {field.Change.Line}행 · {field.Change.Name}";
            return;
        }
        if (_kindButtons.TryGetValue(address.Kind, out var toggle)) toggle.IsChecked = true;
        PickCommand(address);
    }
}
