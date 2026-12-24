using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

public partial class MainWindow
{
    private Vector _objectOffset;
    private (string Anchor, float Delay)? NeedleTarget()
    {
        if (PickedCommand != null || CurrentAnchor != null || _pickedWord != null ||
            TimelinePlayhead is not { } time || ShownTimeline == null) return null;
        var anchor = ShownTimeline.Anchors.LastOrDefault(a => a.Open <= time);
        return anchor == null ? null : (anchor.Name, time - anchor.Open);
    }

    private StageSnapshot ObjectSnapshot(LibraryLine line, out string description)
    {
        var episode = Episode!;
        if (_stageCache is not { } cache || !ReferenceEquals(cache.Episode, episode) || cache.Speed != TypewriterSpeed)
        {
            var path = Chapter!.Id == ScriptLibrary.LooseChapterId ? Scene!.Episodes.TakeWhile(e => e != episode).Append(episode).ToArray()
                : new SceneEntry(Chapter, Scene!).PathTo(episode);
            var lines = (path ?? [episode]).SelectMany(e => e.Lines).Select(l => l.Read);
            var clips = _motions.GetValueOrDefault(line.File.Script.Path);
            var history = new StageHistory(lines, new TypewriterPacing { UnitsPerSecond = TypewriterSpeed },
                clips == null ? null : clips.LengthOf, VisualPreset.Load(Gathered()?.Book.Project));
            _stageCache = cache = (episode, TypewriterSpeed, history, path == null);
        }

        var read = line.Read;
        var moments = cache.History.Moments(read);
        string prefix = cache.Ambiguous ? "경로에 따라 다름 · 현재 에피소드만 · " : "";
        description = prefix + $"줄 끝 추정 · 추가 {AddLinkTarget()}";
        StageMoment? last;
        if (PickedCommand is { } address)
        {
            last = moments.FirstOrDefault(m => CommandAddress.Of(read, m.Command) == address);
            description = prefix + $"{address.Anchor} · {last?.Command.Name} 적용 후 추정";
        }
        else if (_pickedWord is { } word && ShownTimeline?.RevealTimeOf(ShownWords[word].Position) is { } when)
        {
            last = moments.LastOrDefault(m => m.Start <= when);
            description = prefix + $"{AddLinkTarget()} · 추정";
        }
        else if (CurrentAnchor is { } anchor)
        {
            last = AtInsertionPoint(line.Read, moments, anchor, null);
            description = prefix + $"{AddLinkTarget()} · 앵커 끝 추정";
        }
        else if (TimelinePlayhead is { } time)
        {
            last = moments.LastOrDefault(m => m.Start <= time);
            description = prefix + (NeedleTarget() is { } point
                ? $"{point.Anchor} + {point.Delay:0.###}초 · 추정" : "바늘 위치에 추가 불가");
        }
        else return cache.History.At(read);
        return cache.History.Through(read, last);
    }

    // Pre 끝과 start가 같은 시각이어도 뒤 앵커의 명령까지 끌어오지 않는다.
    private StageMoment? AtInsertionPoint(LineRead line, IReadOnlyList<StageMoment> moments, string anchor, float? delay)
    {
        var prior = ShownOutline!.Steps.TakeWhile(s => s.Anchor != anchor).Select(s => s.Anchor).ToHashSet();
        float open = ShownTimeline?.Anchors.FirstOrDefault(a => a.Name == anchor)?.Open ?? 0;
        float end = open + (delay ?? line.Step(anchor)?.Commands.Sum(c => c.Hold) ?? 0);
        return moments.LastOrDefault(m => m.Start < end || (m.Start == end &&
            (m.Command.Anchor == anchor || prior.Contains(m.Command.Anchor))));
    }

    private void PrepareSceneSlots(LibraryLine line, Button button)
    {
        if (_session == null) return;
        var count = _settings.SceneSlotCount;
        var plan = _session.PlanSlots(line, count);
        if (plan.Decision != SlotDecision.ManualOnly)
        {
            _status.Text = plan.Reason;
            return;
        }
        MenuItem apply = new() { Header = plan.Reason };
        apply.Click += (_, _) =>
        {
            var result = _session.FillSlots(line, count);
            if (result.Changed)
            {
                _picked.Clear();
                DiscardDraft();
                ReloadKeepingSelection();
            }
            _status.Text = !result.Ok ? result.Error : _session.ComposeProblem ?? $"준비 완료 · {string.Join(", ", plan.Add)} · Ctrl+Z로 취소";
        };
        new MenuFlyout { ItemsSource = new[] { apply } }.ShowAt(button);
    }

    private static string ObjectLabel(string key) => key switch
    {
        "크기" => "구도 보정 배율",
        "포커스 위치" => "구도 보정 위치",
        "포커스 회전" => "구도 보정 회전",
        _ => key,
    };

    private Control ObjectTable(List<(StageRow Row, List<StageProperty> Fields)> rows, StageSnapshot snapshot, ProjectBook? book, DockPanel head)
    {
        var labels = new[] { "포즈", "표정", "기본 위치", "포커스 위치", "깊이", "비주얼", "블러", "내부 림", "외부 림",
            "누적 이동", "누적 회전", "포커스 회전", "크기", "방향", "불투명도", "연기 이동", "연기 배율", "연기 회전" };
        var sources = Library!.StoryLines.GroupBy(p => p.Line.Read).ToDictionary(g => g.Key, g => g.First());
        var columns = labels.Where(key => rows.Any(r => r.Fields.Any(f => f.Label == key))).ToList();
        var names = new StackPanel();
        var values = new StackPanel();
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("148,*"), ColumnSpacing = 5 };
        var scroll = new ScrollViewer
        {
            Name = "ObjectProperties", HorizontalScrollBarVisibility = ScrollBarVisibility.Visible, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = values,
        };
        scroll.AttachedToVisualTree += (_, _) => scroll.Offset = _objectOffset;
        scroll.ScrollChanged += (_, _) => _objectOffset = scroll.Offset;
        Grid.SetColumn(scroll, 1);
        table.Children.Add(names);
        table.Children.Add(scroll);
        // 여러 자리가 있어 아래쪽 가로 스크롤 막대가 보이지 않을 때도 첫 행에서 이동할 수 있다.
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var previous = SmallButton("←");
        var next = SmallButton("→");
        ToolTip.SetTip(previous, "앞 속성");
        ToolTip.SetTip(next, "다음 속성");
        previous.Click += (_, _) => scroll.Offset = new Vector(Math.Max(0, scroll.Offset.X - 118), 0);
        next.Click += (_, _) => scroll.Offset = new Vector(scroll.Offset.X + 118, 0);
        navigation.Children.Add(previous);
        navigation.Children.Add(next);
        DockPanel.SetDock(navigation, Dock.Right);
        head.Children.Insert(0, navigation);
        foreach (var (row, fields) in rows)
        {
            var cast = row.Find("배역")!;
            var title = row.Find("표정") == null ? "배역 지정" : row.Target;
            var identity = SmallButton(title);
            identity.IsEnabled = ShownOutline?.Editable == true;
            identity.HorizontalAlignment = HorizontalAlignment.Stretch;
            identity.Click += (_, _) => EditObject(cast, identity);
            ToolTip.SetTip(identity, $"{row.Stage} · {row.Slot} · {title}\n배역 변경 시 기본 위치와 누적 이동, 초상 연기 변환을 초기화합니다. 깊이와 구도 보정은 유지됩니다.");
            var header = new DockPanel { Height = 70, LastChildFill = true };
            if (row.Find("표정") is { } face && row.Find("포즈") is { } pose)
            {
                var item = book?.Faces(row.Target, pose.Value)?.FirstOrDefault(i => i.Key == (ProjectBook.NormalizeFace(face.Value) ?? face.Value));
                if (item?.File != null)
                {
                    var thumb = StageThumb(face, BookShape.Face, item);
                    DockPanel.SetDock(thumb, Dock.Left);
                    header.Children.Add(thumb);
                }
            }
            string status = row.Find("표정") == null ? "빈 자리" : row.Visible ? "표시" : "숨김";
            var label = StageText($"{(row.Stage == StageRoles.MainStageKey ? "" : row.Stage + "/")}{row.Slot} · {status}", Palette.Dim, 11);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            bool selected = SameObject(row);
            var select = new ToggleButton
            {
                Content = label, Classes = { "compact" }, IsChecked = selected,
                HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(3, 1),
            };
            ToolTip.SetTip(select, $"{row.Stage} / {row.Slot} · 편집 대상 선택 또는 해제");
            select.Click += (_, _) => SelectObject(selected ? null : row);
            var menu = SmallButton("＋");
            menu.Flyout = new MenuFlyout { ItemsSource = StageActions(row).ToList() };
            menu.IsEnabled = identity.IsEnabled;
            DockPanel.SetDock(menu, Dock.Right);
            var top = new DockPanel { Children = { menu, select } };
            header.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { top, identity } });
            names.Children.Add(header);

            var strip = new StackPanel { Orientation = Orientation.Horizontal, Height = 70, Spacing = 6 };
            foreach (var key in columns)
            {
                var field = row.Find(key);
                var cell = new StackPanel { Width = key.Contains("위치") || key == "누적 이동" ? 160 : 112,
                    VerticalAlignment = VerticalAlignment.Center };
                strip.Children.Add(cell);
                if (field == null || !fields.Contains(field))
                {
                    if (field == null && key is "포즈" or "표정")
                        cell.Children.Add(StageText(key + "  —", Palette.Faint, 11));
                    continue;
                }
                var heading = new DockPanel();
                var source = sources.GetValueOrDefault(field.Source);
                if (source != null && field.HasSource)
                {
                    var jump = SmallButton(source.Episode == Episode ? $"{source.Index + 1:D3}" : $"↖ {source.Index + 1:D3}");
                    jump.Click += (_, _) => JumpToChange(source, field);
                    ToolTip.SetTip(jump, $"{source.Episode.Title} · {field.Change.Name} {string.Join(" ", field.Change.Args)} 원본으로 이동");
                    DockPanel.SetDock(jump, Dock.Right);
                    heading.Children.Add(jump);
                }
                heading.Children.Add(StageText(ObjectLabel(key), Palette.Dim, 11));
                cell.Children.Add(heading);
                var button = SmallButton(field.Value);
                if (key == "포즈")
                {
                    var item = book?.Outfits(row.Target)?.FirstOrDefault(i => i.Key == field.Value);
                    if (item?.File != null)
                    {
                        button = StageThumb(field, BookShape.Portrait, item);
                        button.Height = 34;
                        if (button.Content is Image image) image.Height = 30;
                    }
                }
                if (button.Content is not Image) button.Click += (_, _) => EditObject(field, button);
                if (button.Content is Image portrait)
                {
                    button.Content = null;
                    button.Width = double.NaN;
                    button.Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 6,
                        Children = { portrait, StageText(field.Value, Palette.Strong) },
                    };
                }
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.IsEnabled = identity.IsEnabled;
                if (snapshot.Changed(row, field)) button.Foreground = Palette.PickedEdge;
                string before = snapshot.Previous(row)?.Find(key) is { } old && old.Value != field.Value ? old.Value + " → " : "";
                string hint = field.Command switch
                {
                    "char_move_to" or "rotate_by" => "표시는 누적값입니다. 추가할 때는 변화량만 입력하세요.",
                    "move_reset" => "기본 위치는 유지하고 누적 이동을 걷습니다.",
                    "focus_scale" or "focus_move" or "focus_rotate" => "배치와 분리된 구도 보정입니다. focus_reset으로 세 축을 함께 걷습니다.",
                    _ => $"{field.Command} 편집",
                };
                ToolTip.SetTip(button, $"{row.Slot} · {ObjectLabel(key)} · {before}{field.Value}\n{hint}");
                cell.Children.Add(button);
            }
            if (selected) header.Background = strip.Background = Palette.Picked;
            values.Children.Add(strip);
        }
        return table;
    }

    private bool EditObject(StageProperty field, Button? sender)
    {
        if (SelectedLine is not { } line || _session == null || !_session.IsCurrent(line))
        {
            _status.Text = "대본을 다시 읽고 대상을 선택하세요.";
            return false;
        }
        var row = ShownStage.FirstOrDefault(r => r.Properties.Contains(field));
        if (row == null) return false;
        if (row.Kind != StageTarget.Character) return PrepareStageAdd(field.Command, field.Arguments);
        if (_stageCache is not { } cache || row.Declaration == null) return false;
        var needle = NeedleTarget();
        var anchor = needle?.Anchor ?? AddTarget()?.Anchor;
        if (anchor == null) return false;
        var moments = cache.History.Moments(line.Read);
        var matches = moments.Where(m => _pickedWord == null && m.Command.Anchor == anchor &&
            (needle == null || Math.Abs(m.Command.Delay - needle.Value.Delay) < 0.0001f) &&
            m.Matches(row, field, PickedCommand, line.Read) && CommandAddress.Of(line.Read, m.Command) != null).ToArray();
        void Open(StageMoment moment)
        {
            if (SelectedLine?.Read != line.Read || !_session.IsCurrent(line)) return;
            var address = CommandAddress.Of(line.Read, moment.Command)!.Value;
            if (PickedCommand != address)
            {
                DiscardDraft();
                if (_kindButtons.TryGetValue(address.Kind, out var toggle)) toggle.IsChecked = true;
                PickCommand(address);
            }
            SetConsoleOpen(true, activate: true);
        }
        if (matches.Length == 1 || matches.Any(m => CommandAddress.Of(line.Read, m.Command) == PickedCommand))
        {
            Open(matches.FirstOrDefault(m => CommandAddress.Of(line.Read, m.Command) == PickedCommand) ?? matches[0]);
            return true;
        }
        if (matches.Length > 1)
        {
            if (sender == null) return false;
            var choices = matches.Select(m =>
            {
                MenuItem item = new() { Header = $"{m.Command.Line}행 · +{m.Command.Delay:0.###}초 · {m.Command.Name} {string.Join(" ", m.Command.Args)}" };
                item.Click += (_, _) => Open(m);
                return item;
            }).ToList();
            new MenuFlyout { ItemsSource = choices }.ShowAt(sender);
            return true;
        }

        return AddOnObject(row, field.Command, field.Arguments, field);
    }

    private bool AddOnObject(StageRow row, string command, string[] args, StageProperty? field = null)
    {
        if (SelectedLine is not { } line || _session == null || !_session.IsCurrent(line) || !ShownStage.Contains(row)) return false;
        if (row.Kind != StageTarget.Character) return PrepareStageAdd(command, args);
        if (_stageCache is not { } cache || row.Declaration == null) return false;
        var moments = cache.History.Moments(line.Read);
        var needle = NeedleTarget();
        var anchor = needle?.Anchor ?? AddTarget()?.Anchor;
        if (anchor == null) return false;
        var step = line.Read.Step(anchor);
        float floor = step?.Commands.Sum(c => c.Hold) ?? 0;
        var moment = _pickedWord is { } word
            ? moments.LastOrDefault(m => m.Start <= ShownTimeline?.RevealTimeOf(ShownWords[word].Position))
            : AtInsertionPoint(line.Read, moments, anchor, needle?.Delay);
        var current = cache.History.Through(line.Read, moment).After;
        var live = current.FirstOrDefault(r => r.Declaration == row.Declaration);
        if (live == null || !cache.History.CanAddress(line.Read, moment, row.Slot!) || (command != "cast" && live.Target != row.Target) || needle?.Delay < floor - 0.0001f ||
            (TimelinePlayhead != null && CurrentAnchor == null && _pickedWord == null && needle == null))
        {
            _status.Text = "이 시점에 추가할 수 없습니다. 슬롯 생성과 대기 시간을 확인하고 앵커를 선택하세요.";
            return false;
        }
        if (field != null && Pending.Count == 1 && Pending[0].Spec.Name == command && Pending[0].Values[0] == row.Slot &&
            Pending[0].Anchor == (FreshBeat ?? anchor) && Pending[0].AtNeedle == needle)
        {
            SetConsoleOpen(true, activate: true);
            return true;
        }
        if (field != null && live.Find(field.Label) is { } initial) args = initial.Arguments;
        if (!PrepareStageAdd(command, args, needle?.Anchor)) return false;
        Pending[0].AtNeedle = needle;
        RefreshConsoleTitle();
        return true;
    }
}
