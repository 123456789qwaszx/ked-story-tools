using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 한 줄 보기와 연속 보기(docs/PLAN.md §2.21 W4 — 세로형 연출 편집기 4단계). 처음은 한 줄 보기 — 고른 줄만 편다.
/// 연속 보기는 고른 줄의 머리 앞뒤에 앞 대사 둘 · 뒤 대사 둘을 화자 · 본문 · 연출 요약으로 세운다 — 읽는 흐름은 위에, 고치는 것(박자 · 스텝)은 그 아래에.
/// 차례는 Space · R과 같다 — 거르기를 켰으면 걸린 줄의 차례이고 그 사이에 건너뛴 대사가 있으면 「… 건너뛴 대사 N줄」이 선다.
/// 앞뒤 줄을 누르면 그 줄로 간다(Space · R과 같은 길 — 고치는 대상은 여전히 고른 줄 하나다).
/// </summary>
public partial class MainWindow
{
    private const int NeighborCount = 2;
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
        ToolTip.SetTip(_continuousToggle, "켜면 고른 줄의 앞뒤 대사(둘씩)를 화자 · 본문 · 연출 요약으로 함께 본다 — 누르면 그 줄로 간다. 끄면 고른 줄만(한 줄 보기)");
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
        int StoryIndex(StoryPlace p) => IndexOf(places, p);
        int at = IndexOf(order, now);

        if (at < 0)
        {
            return [];
        }

        List<Neighbor> found = [];

        for (int i = Math.Max(0, at - NeighborCount); i < at; i++)
        {
            int skipped = FilterOn ? Math.Max(0, StoryIndex(order[i + 1]) - StoryIndex(order[i]) - 1) : 0;
            found.Add(new Neighbor(order[i], skipped, Before: true));
        }

        for (int i = at + 1; i <= Math.Min(order.Count - 1, at + NeighborCount); i++)
        {
            int skipped = FilterOn ? Math.Max(0, StoryIndex(order[i]) - StoryIndex(order[i - 1]) - 1) : 0;
            found.Add(new Neighbor(order[i], skipped, Before: false));
        }

        return found;
    }

    // 연속 보기 — 머리 앞에 앞 줄, 뒤에 뒷 줄, 그리고 「이 줄의 연출」의 가름. 한 줄 보기면 아무것도 더하지 않는다.
    private void AddNeighbors(LibraryLine line, Control header)
    {
        _neighborSummaries.Clear();
        ShownNeighbors = _settings.ContinuousView ? NeighborsOf() : [];

        if (ShownNeighbors.Count == 0)
        {
            return;
        }

        int index = _lineHost.Children.IndexOf(header);

        foreach (Neighbor before in ShownNeighbors.Where(n => n.Before))
        {
            _lineHost.Children.Insert(index++, NeighborRow(before));

            if (before.Skipped > 0)
            {
                _lineHost.Children.Insert(index++, SkippedRow(before.Skipped));
            }
        }

        int after = _lineHost.Children.IndexOf(header) + 1;

        foreach (Neighbor next in ShownNeighbors.Where(n => !n.Before))
        {
            if (next.Skipped > 0)
            {
                _lineHost.Children.Insert(after++, SkippedRow(next.Skipped));
            }

            _lineHost.Children.Insert(after++, NeighborRow(next));
        }

        _lineHost.Children.Insert(after, new Border
        {
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 6, 0, 0),
            Child = new TextBlock { Text = "이 줄의 연출", FontSize = 11, Foreground = Palette.Faint },
        });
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
            return body;
        }

        TextBlock number = new()
        {
            Text = (place.Index + 1).ToString("D3"),
            FontFamily = Palette.Mono,
            FontSize = 12,
            FontWeight = current ? FontWeight.Bold : FontWeight.Normal,
            Foreground = current ? Palette.PickedEdge : Palette.Faint,
            Margin = new Thickness(0, 2, 10, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        ToolTip.SetTip(number, $"{place.Episode.Title} · {place.Index + 1}/{place.Episode.Lines.Count}줄");
        Grid.SetColumn(body, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { number, body } };
    }

    private WrapPanel? DirectionSummary(LibraryLine line)
    {
        if (!_settings.ShowDirectionSummary)
        {
            return null;
        }

        var summary = SummaryOf(line);
        if (summary.Count == 0)
        {
            return null;
        }

        WrapPanel chips = new() { ItemSpacing = 4, LineSpacing = 3, Margin = new Thickness(0, 3, 0, 0) };
        foreach ((CommandKind kind, string text) in summary.Take(4))
        {
            chips.Children.Add(new Border
            {
                Background = Palette.Fill(kind), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 2),
                Child = new TextBlock { Text = text, FontSize = 11, Foreground = Palette.Of(kind), TextTrimming = TextTrimming.CharacterEllipsis },
            });
        }

        if (summary.Count > 4)
        {
            var more = Palette.Chip($"+{summary.Count - 4}", Palette.Dim);
            ToolTip.SetTip(more, string.Join("\n", summary.Skip(4).Select(s => s.Text)));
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
            body.Children.Add(new TextBlock { Text = line.Read.Speaker, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Palette.PickedEdge });
        }

        body.Children.Add(new TextBlock { Text = line.Read.Body, FontSize = 14, Foreground = Palette.Dim, TextWrapping = TextWrapping.Wrap });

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
            Padding = new Thickness(7, 4, 10, 4),
            Margin = new Thickness(-10, 0),
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Child = NumberedRow(neighbor.Place, body, current: false),
        };
        ToolTip.SetTip(row, $"{line.Id ?? "LineId 없음"} — 누르면 이 줄로 간다");
        row.PointerPressed += (_, _) => GoToNeighbor(line);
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
    internal static IReadOnlyList<(CommandKind Kind, string Text)> SummaryOf(LibraryLine line)
    {
        Dictionary<int, IReadOnlyDictionary<string, CastInfo>> casts = [];
        List<(CommandKind Kind, string Text)> summary = [];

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
            summary.Add((spec.Kind, who is null ? what : $"{who} {what}"));
        }

        return summary;
    }
}
