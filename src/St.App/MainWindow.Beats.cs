using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Composing;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 대사의 글자에서 앵커를 고른다(docs/PLAN.md §2.22 R5 — K8 I5 · I8의 박자 칸을 합쳤다). 고른 줄의 대사는 글자마다 누를 수 있다:
///   박자가 선 글자 → 그 앵커를 고른다 · 첫 글자 → 대사 시작(start) · 그 밖의 글자 → 거기에 새 박자를 놓고 더하기를 연다.
/// 박자의 표지(작은 이름 딱지)를 다른 글자로 끌면 박자를 옮긴다 — 다시 볼 줄에서는 새 글 위에 놓고 그 줄이 확인된다(C7).
/// 박자의 자리는 시간이 아니라 "어느 글자 앞"이다 — 그 글자가 드러나기 직전에 그 박자의 커맨드가 열린다. 글은 바뀌지 않는다.
/// 새 박자에 아무것도 넣지 않고 아래 칸을 닫거나 다른 글자 · 다른 줄로 가면 그 박자를 되돌린다 — 빈 박자를 흔적으로 남기지 않는다.
/// </summary>
public partial class MainWindow
{
    // 글자의 글 칸(차례 = 글의 자리)과 박자의 딱지 — 바늘의 밝힘과 시험이 쓴다.
    private readonly List<TextBlock> _glyphs = [];
    private readonly List<Border> _glyphSpots = [];
    private readonly Dictionary<string, Border> _beatBadges = new(StringComparer.Ordinal);

    // 글자를 눌러 막 놓은 박자 — 그 뒤로 고친 것이 없고 여전히 비었으면 닫을 때 되돌린다.
    private (string Line, string Name, int Revision)? _freshBeat;

    // 끄는 중인 박자의 딱지.
    private (string Name, Point From)? _draggingBeat;

    /// <summary>가운데에 편 줄의 글과 박자 — 줄 ID가 없으면 null(글자를 눌러 박자를 놓지 못한다).</summary>
    internal BeatLine? ShownBeats { get; private set; }

    /// <summary>이 줄에 새 박자를 놓으면 붙을 이름 — 붙일 이름이 없으면 null.</summary>
    internal string? ShownNewBeat { get; private set; }

    /// <summary>이 줄의 빈 박자(커맨드도 간격도 걸리지 않은 것).</summary>
    internal IReadOnlySet<string> ShownEmptyBeats { get; private set; } = new HashSet<string>();

    /// <summary>대사에 보인 글 — 다시 볼 줄이면 새 글.</summary>
    internal string ShownBody => _bodyString;

    /// <summary>그 자리의 글자 칸 — 시험이 진짜 마우스로 누른다.</summary>
    internal Control GlyphAt(int position) => _glyphSpots[position];

    /// <summary>그 박자의 딱지 — 시험이 진짜 마우스로 끈다. 없으면 null.</summary>
    internal Control? BeatBadgeOf(string name) => _beatBadges.GetValueOrDefault(name);

    /// <summary>글자를 눌러 놓고 아직 아무것도 넣지 않은 새 박자의 이름. 없으면 null.</summary>
    internal string? FreshBeat => _freshBeat?.Name;

    // 줄의 박자를 읽는다 — 머리를 짓기 전에.
    private void ReadBeats(LibraryLine line)
    {
        ShownBeats = _session?.BeatsOf(line);
        ShownNewBeat = ShownBeats is null ? null : _session!.NextBeatName(line);
        ShownEmptyBeats = ShownBeats is null ? new HashSet<string>() : _session!.EmptyBeats(line);
    }

    /// <summary>
    /// 고른 줄의 대사 — 글자마다 누를 자리, 박자가 선 글자 앞에 그 이름의 딱지. 지금의 앵커가 덮는 글은 옅게 칠한다.
    /// 바늘(§2.22 R3)이 있으면 그 때까지 쳐진 글자만 밝다.
    /// </summary>
    private Control BuildBody(LibraryLine line, LineOutline outline)
    {
        _glyphs.Clear();
        _glyphSpots.Clear();
        _beatBadges.Clear();
        _bodyString = ShownBeats?.Body ?? line.Read.Body;

        WrapPanel body = new() { Orientation = Orientation.Horizontal };
        bool editable = outline.Editable && ShownBeats is not null;
        (int From, int To)? covered = CoveredByCurrentAnchor();

        for (int i = 0; i <= _bodyString.Length; i++)
        {
            foreach (BeatSpot beat in ShownBeats?.Beats.Where(b => b.Position == i || (i == _bodyString.Length && b.Position > i)) ?? [])
            {
                body.Children.Add(BuildBadge(beat, editable));
            }

            if (i == _bodyString.Length)
            {
                break;
            }

            int position = i;
            // 줄 높이를 고정한다 — 글자마다 따로 서서, 대신 쓰는 글꼴(한글 · 문장 부호)의 높이가 달라도 바닥이 맞게.
            TextBlock glyph = new() { Text = _bodyString[i].ToString(), FontSize = 17, LineHeight = 26 };
            Border spot = new()
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = covered is { } c && position >= c.From && position < c.To ? Palette.Picked : Brushes.Transparent,
                Padding = new Thickness(0, 1),
                Child = glyph,
                Cursor = new Cursor(StandardCursorType.Hand),
            };

            ToolTip.SetTip(spot, GlyphTip(position, editable));
            spot.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(spot).Properties.IsLeftButtonPressed)
                {
                    ClickGlyph(position);
                    e.Handled = true;
                }
            };

            _glyphs.Add(glyph);
            _glyphSpots.Add(spot);
            body.Children.Add(spot);
        }

        ApplyBodyReveal();
        return body;
    }

    // 박자의 딱지 — 누르면 그 앵커를 고르고, 다른 글자로 끌면 옮긴다. 지금의 앵커는 칠하고, 빈 박자는 흐리다.
    private Border BuildBadge(BeatSpot beat, bool editable)
    {
        bool current = beat.Name == CurrentAnchor;
        bool empty = ShownEmptyBeats.Contains(beat.Name);
        Border badge = new()
        {
            Background = current ? Palette.PickedEdge : Palette.Raised,
            BorderBrush = current ? Palette.PickedEdge : Palette.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(3, 0),
            Margin = new Thickness(1, 2, 1, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(beat.Movable && editable ? StandardCursorType.SizeWestEast : StandardCursorType.Hand),
            Child = new TextBlock
            {
                Text = beat.Name,
                FontFamily = Palette.Mono,
                FontSize = 10,
                Foreground = current ? Palette.Strong : empty ? Palette.Faint : Palette.Dim,
            },
        };

        string where = beat.Position >= _bodyString.Length ? "글 끝" : $"「{Word(beat.Position)}」 앞";
        ToolTip.SetTip(badge, $"박자 {beat.Name} — {where}{(empty ? " · 비었다(Delete로 걷는다)" : string.Empty)} · 누르면 이 앵커를 고른다"
                              + (beat.Movable && editable ? " · 다른 글자로 끌면 옮긴다" : string.Empty));

        string name = beat.Name;
        badge.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(badge).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _draggingBeat = beat.Movable && editable ? (name, e.GetPosition(this)) : null;
            e.Pointer.Capture(badge);
            e.Handled = true;
        };
        badge.PointerReleased += (_, e) =>
        {
            e.Pointer.Capture(null);
            (string Name, Point From)? drag = _draggingBeat;
            _draggingBeat = null;
            Point at = e.GetPosition(this);

            // 끌지 않고 놓았다 — 그 앵커를 고른다.
            if (drag is null || Math.Abs(at.X - drag.Value.From.X) + Math.Abs(at.Y - drag.Value.From.Y) < 4)
            {
                PickStep(name);
                e.Handled = true;
                return;
            }

            if (GlyphUnder(at) is { } position)
            {
                MoveBeat(name, position);
            }

            e.Handled = true;
        };

        _beatBadges[name] = badge;
        return badge;
    }

    // 창의 좌표 아래의 글자 자리 — 줄의 오른쪽 끝 너머면 글 끝. 없으면 null.
    private int? GlyphUnder(Point at)
    {
        for (int i = 0; i < _glyphSpots.Count; i++)
        {
            if (_glyphSpots[i].TranslatePoint(default, this) is { } origin
                && new Rect(origin, _glyphSpots[i].Bounds.Size).Contains(at))
            {
                return i;
            }
        }

        return null;
    }

    // 지금의 앵커가 덮는 글 — 그 박자의 자리부터 다음 박자 앞까지. start면 글 첫머리부터. 그 밖이면 null.
    private (int From, int To)? CoveredByCurrentAnchor()
    {
        if (ShownBeats is not { } beats || CurrentAnchor is not { } anchor || ShownOutline?.Steps.FirstOrDefault(s => s.Anchor == anchor) is not { } step)
        {
            return null;
        }

        int? from = step.Kind == LineAnchorKind.Start ? 0 : beats.Beats.FirstOrDefault(b => b.Name == anchor && b.Movable)?.Position;

        if (from is not { } start || step.Kind is not (LineAnchorKind.Start or LineAnchorKind.Text))
        {
            return null;
        }

        int to = beats.Beats.Where(b => b.Movable && b.Position > start).Select(b => b.Position).DefaultIfEmpty(_bodyString.Length).Min();
        return (start, to);
    }

    // 그 자리부터의 첫 낱말.
    private string Word(int position)
        => _bodyString[position..].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] ? first : _bodyString[position..];

    private string GlyphTip(int position, bool editable)
    {
        if (ShownBeats?.Beats.FirstOrDefault(b => b.Movable && b.Position == position) is { } beat)
        {
            return $"박자 {beat.Name} — 이 앵커를 고른다";
        }

        if (position == 0)
        {
            return "대사 시작(start) — 이 앵커를 고른다";
        }

        return editable && ShownNewBeat is { } next
            ? $"「{Word(position)}」 앞에 새 박자 {next}를 놓고 연출을 더한다 — 아무것도 넣지 않고 닫으면 되돌린다"
            : "여기에는 박자를 놓지 못한다(읽기만 · LineId가 없는 줄 · 붙일 이름이 없다)";
    }

    // ── 조작 · 테스트 손잡이 ────────────────────────────────────────────────

    /// <summary>
    /// 대사의 그 글자(0 ~ 글의 길이 − 1)를 누른 것과 같다 — 박자가 선 글자면 그 앵커를, 첫 글자면 start를 고른다.
    /// 그 밖이면 거기에 새 박자를 놓고(파일에 쓴다 — 되돌리기 한 칸) 그 자리의 더하기를 연다. 아무것도 하지 못했으면 false.
    /// </summary>
    internal bool ClickGlyph(int position)
    {
        if (ShownOutline is not { } outline || _lines.SelectedItem is not LibraryLine line || position < 0 || position >= _bodyString.Length)
        {
            return false;
        }

        if (ShownBeats?.Beats.FirstOrDefault(b => b.Movable && b.Position == position) is { } beat)
        {
            PickStep(beat.Name);
            return true;
        }

        if (position == 0)
        {
            if (outline.Steps.Any(s => s.Anchor == LineBeatSchedule.StartBeat))
            {
                PickStep(LineBeatSchedule.StartBeat);
                return true;
            }

            return false;
        }

        if (!outline.Editable || _session is null || ShownBeats is null)
        {
            _status.Text = outline.Editable ? "LineId가 없는 줄에는 박자를 놓지 못한다" : $"읽기만인 줄이다 — {DirectorText.Clean(outline.ReadOnlyReason)}";
            return false;
        }

        // 앞서 놓고 비워 둔 새 박자가 있으면 먼저 되돌린다.
        RevertFreshBeat();

        if (_lines.SelectedItem is not LibraryLine current)
        {
            return false;
        }

        string? name = _session.NextBeatName(current);
        bool review = ShownReview is not null;
        EditOutcome outcome = _session.AddBeat(current, position);

        if (!outcome.Ok)
        {
            _status.Text = $"놓지 못했다 — {DirectorText.Clean(outcome.Error)}";
            return false;
        }

        if (!outcome.Changed || name is null)
        {
            return false;
        }

        ReloadKeepingSelection();
        OpenAdd(name);
        _freshBeat = (LineKey(line), name, _session.Revision);

        string confirmed = review ? " — 이 줄을 새 글로 확인했다" : string.Empty;
        _status.Text = _session.ComposeProblem is { } held
            ? $"연출 층에 썼다 — {held}"
            : $"새 박자 {name}를 놓았다{confirmed} — 아래 칸에서 {name}에 연출을 더한다(넣지 않고 닫으면 되돌린다) · 되돌리기 Ctrl+Z";
        return true;
    }

    /// <summary>
    /// 박자를 그 글자 앞으로 옮긴다(딱지를 끈 것과 같다) — <paramref name="position"/>은 1 ~ 글의 길이(길이면 글 끝). 파일에 쓰고 되돌리기 한 칸이다.
    /// 다시 볼 줄이면 새 글 위에 놓고 그 줄이 확인된다. 옮기지 못했으면 false.
    /// </summary>
    internal bool MoveBeat(string name, int position)
    {
        if (_session is null || _lines.SelectedItem is not LibraryLine line || ShownOutline is not { Editable: true }
            || ShownBeats?.Beats.FirstOrDefault(b => b.Movable && b.Name == name) is not { } beat)
        {
            return false;
        }

        bool review = ShownReview is not null;
        EditOutcome outcome = _session.PlaceBeat(line, beat.Index, position);

        if (!outcome.Ok)
        {
            _status.Text = $"놓지 못했다 — {DirectorText.Clean(outcome.Error)}";
            return false;
        }

        if (!outcome.Changed)
        {
            return false;
        }

        // 옮긴 박자가 막 놓은 새 박자면 그대로 새 박자다 — 고친 수만 따라간다.
        if (_freshBeat is { } fresh && fresh.Name == name)
        {
            _freshBeat = fresh with { Revision = _session.Revision };
        }

        PickedAnchor = name;
        ReloadKeepingSelection();
        string confirmed = review ? " — 이 줄을 새 글로 확인했다" : string.Empty;
        _status.Text = _session.ComposeProblem is { } held
            ? $"연출 층에 썼다 — {held}"
            : $"박자 {name}를 놓았다{confirmed} · 되돌리기 Ctrl+Z";
        return true;
    }

    /// <summary>빈 박자를 걷는다 — 커맨드도 간격도 걸리지 않은 것만(Delete — 고른 커맨드가 없고 고른 앵커가 빈 박자일 때). 되돌리기 한 칸이다. 걷지 못했으면 false.</summary>
    internal bool RemoveEmptyBeat(string name)
    {
        if (_session is null || _lines.SelectedItem is not LibraryLine line || ShownBeats?.Beats.FirstOrDefault(b => b.Name == name) is not { } beat)
        {
            return false;
        }

        EditOutcome outcome = _session.RemoveBeat(line, beat.Index);

        if (!outcome.Ok)
        {
            _status.Text = $"걷지 못했다 — {DirectorText.Clean(outcome.Error)}";
            return false;
        }

        if (!outcome.Changed)
        {
            return false;
        }

        if (_freshBeat?.Name == name)
        {
            _freshBeat = null;
        }

        if (PickedAnchor == name)
        {
            PickedAnchor = null;
        }

        ReloadKeepingSelection();
        _status.Text = _session.ComposeProblem is { } held
            ? $"연출 층에 썼다 — {held}"
            : $"빈 박자 {name}를 걷었다 · 되돌리기 Ctrl+Z";
        return true;
    }

    /// <summary>Delete — 고른 커맨드를 뺀다(비게 된 박자는 함께 걷힌다). 고른 커맨드가 없고 고른 앵커가 빈 박자면 그 박자를 걷는다.</summary>
    internal bool DeletePicked()
        => RemovePicked() is not null
           || (_picked.Count == 0 && PickedAnchor is { } anchor && ShownEmptyBeats.Contains(anchor) && RemoveEmptyBeat(anchor));

    /// <summary>
    /// 글자를 눌러 놓고 아무것도 넣지 않은 새 박자를 되돌린다 — 그 뒤로 고친 것이 없으면 되돌리기로(기록이 남지 않는다),
    /// 다른 것을 고쳤으면 걷기로. 이미 무엇이 걸렸으면 그대로 둔다. 되돌렸으면 true.
    /// </summary>
    private bool RevertFreshBeat()
    {
        if (_freshBeat is not { } fresh || _session is null)
        {
            return false;
        }

        _freshBeat = null;

        if (_lines.SelectedItem is not LibraryLine line || LineKey(line) != fresh.Line || !ShownEmptyBeats.Contains(fresh.Name))
        {
            return false;
        }

        if (_session.Revision == fresh.Revision && _session.Undo())
        {
            if (PickedAnchor == fresh.Name)
            {
                PickedAnchor = null;
            }

            ReloadKeepingSelection();
            _status.Text = $"새 박자 {fresh.Name}에 아무것도 넣지 않아 되돌렸다";
            return true;
        }

        return RemoveEmptyBeat(fresh.Name);
    }

    // 다른 줄로 왔다 — 앞 줄에 막 놓고 비워 둔 새 박자는, 그 뒤로 고친 것이 없으면 되돌린다(그 줄을 다시 그리지 않아도 된다).
    private void ForgetFreshBeatOnOtherLine(string key)
    {
        if (_freshBeat is not { } fresh || fresh.Line == key || _session is null)
        {
            return;
        }

        _freshBeat = null;

        // 고친 수가 그대로면 마지막 고침이 그 새 박자다 — 그 뒤로 아무것도 걸리지 않았다.
        if (_session.Revision == fresh.Revision && _session.Undo())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(ReloadKeepingSelection);
        }
    }

    private static string LineKey(LibraryLine line) => $"{line.File.Script.Path}|{line.Read.LineId}";
}
