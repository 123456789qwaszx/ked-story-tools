using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 한 줄 보기와 연속 보기(docs/PLAN.md §2.21 W4 — 세로형 연출 편집기 4단계). 처음은 한 줄 보기 — 고른 줄만 편다.
/// 연속 보기는 고른 줄의 머리 앞뒤에 같은 에피소드의 대사을 화자 · 본문 · 연출 요약으로 세운다 — 읽는 흐름은 위에, 고치는 것(박자 · 스텝)은 그 아래에.
/// 차례는 Space · R과 같다 — 거르기를 켰으면 걸린 줄의 차례이고 그 사이에 건너뛴 대사가 있으면 「… 건너뛴 대사 N줄」이 선다.
/// 앞뒤 줄을 누르면 그 줄로 간다(Space · R과 같은 길 — 고치는 대상은 여전히 고른 줄 하나다).
/// </summary>
public partial class MainWindow
{
    // 줄을 바꿀 때 읽기 전용 행의 컨트롤과 캐스팅 조회 결과를 재사용한다.
    private readonly Dictionary<StoryPlace, Control> _rows = [];
    private readonly HashSet<LibraryLine> _expandedSummaries = [];
    private StoryEpisode? _rowEpisode;
    private (bool Dark, bool Numbers, bool Speaker, bool Summary, string Kinds) _rowStyle;
    private readonly List<WrapPanel> _neighborSummaries = [];

    private void UpdateNeighborSummaries()
    {
        foreach (WrapPanel summary in _neighborSummaries)
        {
            summary.IsVisible = LineScroll.Bounds.Height >= 200;
        }
    }

    private readonly ToggleButton _continuousToggle = new() { Content = "연속 보기", Classes = { "compact" } };

    /// <summary>앞뒤 줄 하나 — 이야기 속 자리와, 그 줄과 고른 줄 사이에 건너뛴 대사의 수(거르기를 켰을 때).</summary>
    internal sealed record Neighbor(StoryPlace Place, int Skipped, bool Before)
    {
        public LibraryLine Line => Place.Line;
    }

    /// <summary>연속 보기인가. 아니면 한 줄 보기.</summary>
    internal bool ContinuousView => _settings.ContinuousView;

    /// <summary>연속 보기에서 고른 줄 앞뒤에 선 줄 — 위에서부터. 한 줄 보기면 빈 것.</summary>
    internal IReadOnlyList<Neighbor> ShownNeighbors { get; private set; } = [];

    private void BuildContinuousToggle()
    {
        _continuousToggle.IsChecked = _settings.ContinuousView;
        _continuousToggle.IsCheckedChanged += (_, _) => SetContinuousView(_continuousToggle.IsChecked == true);
        ToolTip.SetTip(_continuousToggle, "켜면 현재 에피소드의 대사를 화자 · 본문 · 연출 요약으로 함께 본다 — 누르면 그 줄로 간다. 끄면 고른 줄만(한 줄 보기)");
        _lineBar.Children.Add(_continuousToggle);
    }

    /// <summary>연속 보기를 켜고 끈다 — 설정에 남는다.</summary>
    internal void SetContinuousView(bool on)
    {
        _continuousToggle.IsChecked = on;

        if (_settings.ContinuousView != on)
        {
            _revealLine = true;
            _settings.ContinuousView = on;
            _settings.Save(_settingsPath);
            ShowSelectedLine();
        }
    }

    /// <summary>
    /// 고른 줄의 앞뒤 줄 — Space · R의 차례(이야기 차례, 거르기를 켰으면 걸린 줄만). 거르기를 켰으면 이야기 차례로 그 사이에 든 줄의 수를 센다.
    /// </summary>
    private IReadOnlyList<Neighbor> NeighborsOf()
    {
        if (Library is null || CurrentPlace is not { } now)
        {
            return [];
        }

        IReadOnlyList<StoryPlace> places = Library.StoryLines;
        IReadOnlyList<StoryPlace> order = StepOrder();
        var positions = FilterOn ? places.Select((place, i) => (place, i)).ToDictionary(x => x.place, x => x.i) : null;
        int StoryIndex(StoryPlace p) => positions![p];
        int at = IndexOf(order, now);

        if (at < 0)
        {
            return [];
        }

        List<Neighbor> found = [];

        int first = at;
        while (first > 0 && ReferenceEquals(order[first - 1].Episode, now.Episode))
        {
            first--;
        }

        for (int i = first; i < at; i++)
        {
            int skipped = FilterOn ? Math.Max(0, StoryIndex(order[i + 1]) - StoryIndex(order[i]) - 1) : 0;
            found.Add(new Neighbor(order[i], skipped, Before: true));
        }

        for (int i = at + 1; i < order.Count && ReferenceEquals(order[i].Episode, now.Episode); i++)
        {
            int skipped = FilterOn ? Math.Max(0, StoryIndex(order[i]) - StoryIndex(order[i - 1]) - 1) : 0;
            found.Add(new Neighbor(order[i], skipped, Before: false));
        }

        return found;
    }

    // 선택한 줄의 상세 목록과 점검은 그 줄 바로 밑에 둔다.
    private void AddNeighbors()
    {
        var style = (_settings.DarkMode, _settings.ShowLineNumbers, _settings.ShowDialogueSpeaker,
            _settings.ShowDirectionSummary, string.Join(',', Kinds));
        if (!ReferenceEquals(_rowEpisode, Episode) || _rowStyle != style)
        {
            _rows.Clear();
            _neighborSummaries.Clear();
            if (!ReferenceEquals(_rowEpisode, Episode))
            {
                _expandedSummaries.Clear();
            }
            _rowEpisode = Episode;
            _rowStyle = style;
        }

        ShownNeighbors = ContinuousView ? NeighborsOf() : [];
        List<Control> before = [];
        foreach (Neighbor neighbor in ShownNeighbors)
        {
            if (!_rows.TryGetValue(neighbor.Place, out Control? row))
            {
                row = NeighborRow(neighbor);
                _rows.Add(neighbor.Place, row);
            }

            if (neighbor.Before)
            {
                before.Add(row);
                if (neighbor.Skipped > 0)
                {
                    before.Add(SkippedRow(neighbor.Skipped));
                }
            }
            else
            {
                if (neighbor.Skipped > 0)
                {
                    _lineHost.Children.Add(SkippedRow(neighbor.Skipped));
                }
                _lineHost.Children.Add(row);
            }
        }
        _lineHost.Children.InsertRange(0, before);
    }

    private static TextBlock SkippedRow(int count)
        => new() { Text = $"… 건너뛴 대사 {count}줄", FontSize = 11, Foreground = Palette.Faint, Margin = new Thickness(10, 0, 0, 0) };

    // 거르기와 관계없이 자리 막대와 같은 에피소드 내 순번을 쓴다.
    private Control NumberedRow(StoryPlace place, StackPanel body, bool current)
    {
        if (!SamePlace(place.Episode, place.Scene, place.Chapter))
        {
            body.Children.Insert(0, new TextBlock
            {
                Text = place.Episode.Title, Foreground = Palette.Faint, FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }

        if (!_settings.ShowLineNumbers)
        {
            if (MarkFor(place.Line) != default)
            {
                StackPanel marks = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
                AddMarkBadge(marks, place.Line);
                body.Children.Insert(0, marks);
            }
            AttachMarkerMenu(body, place.Line);
            return body;
        }

        TextBlock number = new()
        {
            Text = (IsMarker(place.Line) ? "▶" : "") + (place.Index + 1).ToString("D3"),
            FontFamily = Palette.Mono,
            FontSize = 12,
            FontWeight = current ? FontWeight.Bold : FontWeight.Normal,
            Foreground = current ? Palette.PickedEdge : Palette.Faint,
            Margin = new Thickness(0, 2, 10, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        var gutter = MarkGutter(place, number, current);
        Grid.SetColumn(body, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { gutter, body } };
    }

    private WrapPanel? DirectionSummary(LibraryLine line)
    {
        if (!_settings.ShowDirectionSummary)
        {
            return null;
        }

        var kinds = Kinds;
        var summary = SummaryOf(line).Where(c => kinds.Contains(c.Kind)).ToList();
        if (summary.Count == 0)
        {
            return null;
        }

        WrapPanel chips = new() { ItemSpacing = 4, LineSpacing = 3, Margin = new Thickness(0, 3, 0, 0) };
        bool expanded = _expandedSummaries.Contains(line);
        bool current = line == SelectedLine;
        var picked = summary.Where(c => c.Address is { } a && current && _picked.Contains(a)).ToList();
        var shown = expanded ? summary : summary.Take(4).Union(picked).ToList();
        foreach (var entry in shown)
        {
            Border chip = new()
            {
                Background = Palette.Fill(entry.Kind), CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 2),
                BorderThickness = new Thickness(1), BorderBrush = picked.Contains(entry) ? Palette.PickedEdge : Brushes.Transparent,
                Child = new TextBlock { Text = entry.Text, FontSize = 11, Foreground = Palette.Of(entry.Kind), TextTrimming = TextTrimming.CharacterEllipsis },
            };
            if (entry.Address is { } address)
            {
                ToolTip.SetTip(chip, $"{entry.Text} · 눌러서 편집");
                chip.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                chip.PointerPressed += (_, e) =>
                {
                    if (e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed)
                    {
                        e.Handled = true;
                        if (line == SelectedLine || GoToNeighbor(line))
                        {
                            PickCommand(address, e.KeyModifiers);
                        }
                    }
                };
            }
            chips.Children.Add(chip);
        }

        if (summary.Count > shown.Count || (expanded && summary.Count > 4))
        {
            var more = Palette.Chip(expanded ? "접기" : $"+{summary.Count - shown.Count}", Palette.Dim);
            more.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
            more.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(more).Properties.IsLeftButtonPressed)
                {
                    return;
                }
                e.Handled = true;
                if (!_expandedSummaries.Add(line))
                {
                    _expandedSummaries.Remove(line);
                }
                if (line == SelectedLine)
                {
                    // 이미 만들어 둔 읽기 행도 다음 이동 때 같은 펼침 상태로 다시 만든다.
                    if (CurrentPlace is { } place && _rows.Remove(place, out var oldRow))
                    {
                        foreach (var panel in oldRow.GetVisualDescendants().OfType<WrapPanel>())
                        {
                            _neighborSummaries.Remove(panel);
                        }
                    }
                }
                if (chips.Parent is StackPanel parent && DirectionSummary(line) is { } updated)
                {
                    parent.Children[parent.Children.IndexOf(chips)] = updated;
                    if (_neighborSummaries.Remove(chips))
                    {
                        _neighborSummaries.Add(updated);
                    }
                }
            };
            chips.Children.Add(more);
        }
        return chips;
    }

    // 앞뒤 줄 — 화자 · 본문 · 연출 요약. 누르면 그 줄로 간다.
    private Control NeighborRow(Neighbor neighbor)
    {
        LibraryLine line = neighbor.Line;
        StackPanel body = new() { Spacing = 2 };

        if (_settings.ShowDialogueSpeaker && line.Read.Speaker.Length > 0)
        {
            body.Children.Add(new TextBlock { Text = line.Read.Speaker, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Palette.PickedEdge });
        }

        body.Children.Add(new TextBlock { Text = line.Read.Body, FontSize = 17, LineHeight = 30, Foreground = Palette.Dim, TextWrapping = TextWrapping.Wrap });

        if (DirectionSummary(line) is { } summary)
        {
            summary.IsVisible = LineScroll.Bounds.Height >= 200;
            _neighborSummaries.Add(summary);
            body.Children.Add(summary);
        }

        Border row = new()
        {
            Background = Brushes.Transparent,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(3, 0, 0, 0),
            Padding = new Thickness(7, 8, 10, 8),
            Margin = new Thickness(-10, 0),
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Child = NumberedRow(neighbor.Place, body, current: false),
        };
        ToolTip.SetTip(row, $"{line.Id ?? "LineId 없음"} — 누르면 이 줄로 간다");
        row.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
            {
                GoTo(neighbor.Place);
            }
        };
        return row;
    }

    /// <summary>앞뒤 줄을 누른 것과 같다 — Space · R과 같은 길로 그 줄에 간다. 연속 보기에 선 줄이 아니면 false.</summary>
    internal bool GoToNeighbor(LibraryLine line)
        => ShownNeighbors.FirstOrDefault(n => n.Line == line) is { } neighbor && GoTo(neighbor.Place);

    /// <summary>연속 보기의 그 줄(LineId)로 간다(시험 손잡이).</summary>
    internal bool GoToNeighbor(string lineId)
        => ShownNeighbors.FirstOrDefault(n => n.Line.Id == lineId) is { } neighbor && GoToNeighbor(neighbor.Line);

    /// <summary>
    /// 줄의 연출 요약 — 연출가의 종류만, 줄에 쓴 차례. 「dain 표정 04」(누구 + 종류 + 슬롯 · 길이 · 이징 밖의 첫 적힌 값), 값이 없으면 커맨드 이름.
    /// 누구는 그 커맨드 앞에서 슬롯에 선 캐릭터다(그 줄의 대본 파일을 앞에서부터 센다 — §2.22 R8). 모르면(배경 · 세운 적 없는 슬롯) 붙이지 않는다.
    /// </summary>
    internal static IReadOnlyList<(CommandKind Kind, string Text, CommandAddress? Address)> SummaryOf(LibraryLine line)
    {
        Dictionary<int, IReadOnlyDictionary<string, CastInfo>> casts = [];
        List<(CommandKind Kind, string Text, CommandAddress? Address)> summary = [];

        foreach (LineReadCommand command in line.Read.Steps.SelectMany(s => s.Commands))
        {
            if (command.Spec is not { } spec || !CommandKinds.IsDirectorKind(spec.Kind))
            {
                continue;
            }

            string? slot = command.Bound.Where(b => b.Token is not null && b.Spec.Kind == ArgKind.Slot).Select(b => b.Value).FirstOrDefault();
            string? who = null;

            if (slot is { Length: > 0 })
            {
                if (!casts.TryGetValue(command.Line, out IReadOnlyDictionary<string, CastInfo>? cast))
                {
                    casts[command.Line] = cast = SlotCast.Before(line.File.Read, command.Line);
                }

                who = cast.TryGetValue(slot, out CastInfo? info) && !info.Background ? info.Character : null;
            }

            string? value = command.Bound.Where(b => b.Token is not null && b.Spec.Kind is not (ArgKind.Slot or ArgKind.Duration or ArgKind.Ease)).Select(b => b.Value).FirstOrDefault();
            string what = value is { Length: > 0 } ? $"{CommandKinds.Label(spec.Kind)} {value}" : command.Name;
            summary.Add((spec.Kind, who is null ? what : $"{who} {what}", CommandAddress.Of(line.Read, command)));
        }

        return summary;
    }
}
