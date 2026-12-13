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
/// 대사의 낱말에서 앵커를 고른다(docs/PLAN.md §2.24 — §2.22 R5의 글자를 낱말로 줄였다). 연출가는 박자의 이름(a · b)을 보지 않는다 —
/// 글은 띄어쓰기로 나뉜 낱말이고, 앵커는 낱말로 불린다(「시작」 · 「손님이」 · 「끝」).
///   연출이 걸린 낱말 → 그 앵커를 고른다 · 첫 낱말 → 대사 시작(start) · 그 밖의 낱말 → 그 낱말을 고른다(쓰지 않는다).
/// 고른 낱말에 「…에 연출 추가」를 누르면 그때 그 낱말의 첫머리에 박자를 놓고 더하기를 연다 — 아무것도 넣지 않고 닫거나 다른 곳으로 가면 되돌린다.
/// 박자는 낱말의 첫머리에만 놓는다. 박자를 다른 낱말로 옮기는 것은 그 앵커의 칸(「자리」)에서 한다 — 다시 볼 줄의 확인도 이 길이다.
/// 박자의 자리는 시간이 아니라 "어느 글자 앞"이다 — 그 글자가 드러나기 직전에 그 박자의 커맨드가 열린다. 글은 바뀌지 않는다.
/// </summary>
public partial class MainWindow
{
    // 글자의 글 칸(차례 = 글의 자리 — 띄어쓰기까지)과 낱말의 칸 — 바늘의 밝힘과 시험이 쓴다.
    private readonly List<TextBlock> _glyphs = [];
    private readonly List<Border> _wordSpots = [];
    private readonly Button _bodyAddLink = new() { Padding = new Thickness(4, 1), FontSize = 12, MinHeight = 0, Foreground = Palette.PickedEdge, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 2, 0, 0) };

    // 고른 낱말 — 아직 박자가 없는 낱말(차례). 박자가 있는 낱말은 그 앵커를 고른다.
    private int? _pickedWord;

    // 「…에 연출 추가」로 막 놓은 박자 — 그 뒤로 고친 것이 없고 여전히 비었으면 닫을 때 되돌린다.
    private (string Line, string Name, int Revision)? _freshBeat;

    /// <summary>가운데에 편 줄의 글과 박자 — 줄 ID가 없으면 null(박자를 놓지 못한다).</summary>
    internal BeatLine? ShownBeats { get; private set; }

    /// <summary>이 줄에 새 박자를 놓으면 붙을 이름 — 붙일 이름이 없으면 null.</summary>
    internal string? ShownNewBeat { get; private set; }

    /// <summary>이 줄의 빈 박자(커맨드도 간격도 걸리지 않은 것).</summary>
    internal IReadOnlySet<string> ShownEmptyBeats { get; private set; } = new HashSet<string>();

    /// <summary>대사에 보인 글 — 다시 볼 줄이면 새 글.</summary>
    internal string ShownBody => _bodyString;

    /// <summary>대사의 낱말.</summary>
    internal IReadOnlyList<WordSpot> ShownWords { get; private set; } = [];

    /// <summary>고른 낱말(아직 연출이 없는 낱말)의 이름. 없으면 null.</summary>
    internal string? PickedWord => _pickedWord is { } index && index < ShownWords.Count ? ShownWords[index].Label : null;

    /// <summary>그 낱말의 칸 — 시험이 진짜 마우스로 누른다.</summary>
    internal Control WordAt(int index) => _wordSpots[index];

    /// <summary>「…에 연출 추가」로 놓고 아직 아무것도 넣지 않은 새 박자의 이름. 없으면 null.</summary>
    internal string? FreshBeat => _freshBeat?.Name;

    /// <summary>대사 밑의 「…에 연출 추가」의 글. 서 있지 않으면 빈 글.</summary>
    internal string BodyAddLinkText => _bodyAddLink.IsVisible ? _bodyAddLink.Content as string ?? string.Empty : string.Empty;

    // 줄의 박자를 읽는다 — 머리를 짓기 전에.
    private void ReadBeats(LibraryLine line)
    {
        ShownBeats = _session?.BeatsOf(line);
        ShownNewBeat = ShownBeats is null ? null : _session!.NextBeatName(line);
        ShownEmptyBeats = ShownBeats is null ? new HashSet<string>() : _session!.EmptyBeats(line);
    }

    /// <summary>그 낱말에 선 박자(옮길 수 있는 것) — 박자의 자리가 든 낱말. 없으면 null.</summary>
    private BeatSpot? BeatOfWord(int index)
        => ShownBeats?.Beats.FirstOrDefault(b => b.Movable && BeatWords.WordAt(ShownWords, b.Position)?.Index == index);

    /// <summary>
    /// 앵커가 글의 어디인가 — 사람에게 보이는 이름. 앞 앵커는 「열리기 전」, start는 「시작」, end는 「끝」, 박자는 그 낱말(「손님이」),
    /// 글 끝에 밀린 박자는 「글 끝」. 모르면 앵커의 이름 그대로.
    /// </summary>
    internal string AnchorWord(string anchor)
    {
        OutlineStep? step = ShownOutline?.Steps.FirstOrDefault(s => s.Anchor == anchor);

        return step?.Kind switch
        {
            LineAnchorKind.Pre => "열리기 전",
            LineAnchorKind.Start => "시작",
            LineAnchorKind.End => "끝",
            _ when ShownBeats?.Beats.FirstOrDefault(b => b.Name == anchor) is { } beat
                => BeatWords.WordAt(ShownWords, beat.Position)?.Label ?? "글 끝",
            _ => step is not null ? BeatWords.FirstLabel(step.Text) ?? anchor : anchor,
        };
    }

    /// <summary>
    /// 고른 줄의 대사 — 낱말마다 누를 칸. 연출이 걸린 낱말은 밑줄, 지금의 앵커 · 고른 낱말은 테를 두른다.
    /// 바늘(§2.22 R3)이 있으면 그 때까지 쳐진 글자만 밝다. 밑에 「…에 연출 추가」.
    /// </summary>
    private Control BuildBody(LibraryLine line, LineOutline outline)
    {
        _glyphs.Clear();
        _wordSpots.Clear();
        _bodyString = ShownBeats?.Body ?? line.Read.Body;
        ShownWords = BeatWords.Split(_bodyString);

        if (_pickedWord is { } picked && (picked >= ShownWords.Count || BeatOfWord(picked) is not null))
        {
            _pickedWord = null;
        }

        WrapPanel body = new() { Orientation = Orientation.Horizontal };
        int next = 0;

        foreach (WordSpot word in ShownWords)
        {
            // 낱말 앞의 띄어쓰기.
            for (; next < word.Position; next++)
            {
                body.Children.Add(Glyph(next));
            }

            StackPanel letters = new() { Orientation = Orientation.Horizontal };

            for (; next < word.Position + word.Text.Length; next++)
            {
                letters.Children.Add(Glyph(next));
            }

            body.Children.Add(BuildWord(word, letters));
        }

        for (; next < _bodyString.Length; next++)
        {
            body.Children.Add(Glyph(next));
        }

        // 글 끝에 밀린 박자(다시 볼 줄 · 보관소에서 옮긴 줄) — 「글 끝」 칸. 누르면 그 앵커, 칸에서 「자리」로 옮긴다.
        foreach (BeatSpot beat in ShownBeats?.Beats.Where(b => b.Movable && BeatWords.WordAt(ShownWords, b.Position) is null) ?? [])
        {
            Button end = new() { Content = "⏎ 글 끝", FontSize = 11, Padding = new Thickness(5, 0), MinHeight = 0, Margin = new Thickness(4, 2, 0, 2), VerticalAlignment = VerticalAlignment.Bottom };
            ToolTip.SetTip(end, "글 끝에 밀린 앵커 — 누르고 칸의 「자리」에서 낱말로 옮긴다");
            string name = beat.Name;
            end.Click += (_, _) => PickStep(name);
            body.Children.Add(end);
        }

        ApplyBodyReveal();
        RefreshBodyAddLink();
        (_bodyAddLink.Parent as Panel)?.Children.Remove(_bodyAddLink);
        return new StackPanel { Spacing = 2, Children = { body, _bodyAddLink } };
    }

    // 글자 하나 — 줄 높이를 고정한다(글자마다 따로 서서, 대신 쓰는 글꼴의 높이가 달라도 바닥이 맞게).
    private TextBlock Glyph(int index)
    {
        TextBlock glyph = new() { Text = _bodyString[index].ToString(), FontSize = 17, LineHeight = 26, VerticalAlignment = VerticalAlignment.Bottom };
        _glyphs.Add(glyph);
        return glyph;
    }

    // 낱말 하나 — 누르면 그 앵커 · 시작 · 낱말을 고른다.
    private Border BuildWord(WordSpot word, Control letters)
    {
        BeatSpot? beat = BeatOfWord(word.Index);
        string? anchor = beat?.Name ?? (word.Index == 0 ? LineBeatSchedule.StartBeat : null);
        bool staged = anchor is not null && ShownOutline?.Steps.FirstOrDefault(s => s.Anchor == anchor) is { } step
                      && (step.Commands.Count > 0 || step.Folded.Count > 0 || step.Gap is not null);
        bool current = (anchor is not null && anchor == CurrentAnchor) || _pickedWord == word.Index;
        bool empty = beat is not null && ShownEmptyBeats.Contains(beat.Name);

        Border spot = new()
        {
            Child = letters,
            Padding = new Thickness(2, 0),
            Margin = new Thickness(0, 1),
            CornerRadius = new CornerRadius(3),
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = new Cursor(StandardCursorType.Hand),
            Background = current ? Palette.Picked : Brushes.Transparent,
            BorderBrush = current ? Palette.PickedEdge : staged ? Palette.PickedEdge : empty ? Palette.Faint : Brushes.Transparent,
            BorderThickness = current ? new Thickness(1) : new Thickness(0, 0, 0, staged || empty ? 1.5 : 0),
        };

        ToolTip.SetTip(spot, anchor is not null
            ? $"「{(word.Index == 0 && beat is null ? "시작" : word.Label)}」 — 이 앵커를 고른다{(empty ? " · 연출이 없다(Delete로 걷는다)" : string.Empty)}"
            : $"「{word.Label}」을 고른다 — 「…에 연출 추가」로 이 낱말 앞에 연출을 넣는다");

        int index = word.Index;
        spot.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(spot).Properties.IsLeftButtonPressed)
            {
                ClickWord(index);
                e.Handled = true;
            }
        };

        _wordSpots.Add(spot);
        return spot;
    }

    // 대사 밑의 「＋ 「손님이」 앞에 연출 추가」 — 타임라인 머리의 것과 같다.
    private void RefreshBodyAddLink()
    {
        bool editable = ShownOutline?.Editable == true;
        _bodyAddLink.IsVisible = editable && AddLinkTarget() is not null;
        _bodyAddLink.Content = AddLinkTarget() is { } where ? $"＋ {where}에 연출 추가" : null;
    }

    // ── 조작 · 테스트 손잡이 ────────────────────────────────────────────────

    /// <summary>
    /// 대사의 그 낱말(차례)을 누른 것과 같다 — 연출이 걸린 낱말이면 그 앵커를, 첫 낱말이면 start를 고른다.
    /// 그 밖이면 그 낱말을 고른다(쓰지 않는다 — 「…에 연출 추가」를 누를 때 박자를 놓는다). 아무것도 하지 못했으면 false.
    /// </summary>
    internal bool ClickWord(int index)
    {
        if (ShownOutline is not { } outline || index < 0 || index >= ShownWords.Count)
        {
            return false;
        }

        if (BeatOfWord(index) is { } beat)
        {
            PickStep(beat.Name);
            return true;
        }

        if (index == 0)
        {
            if (outline.Steps.Any(s => s.Anchor == LineBeatSchedule.StartBeat))
            {
                PickStep(LineBeatSchedule.StartBeat);
                return true;
            }

            return false;
        }

        PickWord(index);
        return true;
    }

    /// <summary>연출이 없는 낱말을 고른다 — 앵커와 커맨드의 고름은 풀린다. 앞서 놓고 비워 둔 새 박자는 되돌린다.</summary>
    private void PickWord(int index)
    {
        RevertFreshBeat();
        _picked.Clear();
        PickedAnchor = null;
        _pickedWord = index;
        _editMessage = null;
        ShowSelectedLine();
    }

    /// <summary>
    /// 고른 낱말의 첫머리에 박자를 놓고(파일에 쓴다 — 되돌리기 한 칸) 그 자리의 더하기를 연다 — 「…에 연출 추가」가 부른다.
    /// 읽기만 · LineId가 없는 줄 · 붙일 이름이 없으면 false.
    /// </summary>
    private bool PlaceWordBeat(int index)
    {
        if (ShownOutline is not { } outline || SelectedLine is not { } line || index < 0 || index >= ShownWords.Count)
        {
            return false;
        }

        if (!outline.Editable || _session is null || ShownBeats is null)
        {
            _status.Text = outline.Editable ? "LineId가 없는 줄에는 연출 자리를 놓지 못한다" : $"읽기만인 줄이다 — {DirectorText.Clean(outline.ReadOnlyReason)}";
            return false;
        }

        string label = ShownWords[index].Label;
        string? name = _session.NextBeatName(line);
        bool review = ShownReview is not null;
        EditOutcome outcome = _session.AddBeat(line, ShownWords[index].Position);

        if (!outcome.Ok)
        {
            _status.Text = $"놓지 못했다 — {DirectorText.Clean(outcome.Error)}";
            return false;
        }

        if (!outcome.Changed || name is null)
        {
            return false;
        }

        _pickedWord = null;
        ReloadKeepingSelection();
        OpenAdd(name);
        _freshBeat = (LineKey(line), name, _session.Revision);

        string confirmed = review ? " — 이 줄을 새 글로 확인했다" : string.Empty;
        _status.Text = _session.ComposeProblem is { } held
            ? $"연출 층에 썼다 — {held}"
            : $"「{label}」 앞에 연출 자리를 놓았다{confirmed} — 아래 칸에서 더한다(넣지 않고 닫으면 되돌린다) · 되돌리기 Ctrl+Z";
        return true;
    }

    /// <summary>
    /// 박자를 그 글자 앞으로 옮긴다 — <paramref name="position"/>은 1 ~ 글의 길이(길이면 글 끝). 파일에 쓰고 되돌리기 한 칸이다.
    /// 다시 볼 줄이면 새 글 위에 놓고 그 줄이 확인된다. 옮기지 못했으면 false.
    /// </summary>
    internal bool MoveBeat(string name, int position)
    {
        if (_session is null || SelectedLine is not { } line || ShownOutline is not { Editable: true }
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
            : $"「{AnchorWord(name)}」 앞으로 옮겼다{confirmed} · 되돌리기 Ctrl+Z";
        return true;
    }

    /// <summary>앵커를 그 낱말(차례)의 첫머리로 옮긴다 — 앵커 칸의 「자리」. 첫 낱말(대사 시작의 자리)로는 옮기지 않는다. 옮기지 못했으면 false.</summary>
    internal bool MoveBeatToWord(string name, int index)
        => index >= 1 && index < ShownWords.Count && BeatOfWord(index) is null && MoveBeat(name, ShownWords[index].Position);

    /// <summary>빈 박자를 걷는다 — 커맨드도 간격도 걸리지 않은 것만(Delete — 고른 커맨드가 없고 고른 앵커가 빈 박자일 때). 되돌리기 한 칸이다. 걷지 못했으면 false.</summary>
    internal bool RemoveEmptyBeat(string name)
    {
        if (_session is null || SelectedLine is not { } line || ShownBeats?.Beats.FirstOrDefault(b => b.Name == name) is not { } beat)
        {
            return false;
        }

        string word = AnchorWord(name);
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
            : $"「{word}」 앞의 빈 연출 자리를 걷었다 · 되돌리기 Ctrl+Z";
        return true;
    }

    /// <summary>Delete — 고른 커맨드를 뺀다(비게 된 박자는 함께 걷힌다). 고른 커맨드가 없고 고른 앵커가 빈 박자면 그 박자를 걷는다.</summary>
    internal bool DeletePicked()
        => RemovePicked() is not null
           || (_picked.Count == 0 && PickedAnchor is { } anchor && ShownEmptyBeats.Contains(anchor) && RemoveEmptyBeat(anchor));

    /// <summary>
    /// 「…에 연출 추가」로 놓고 아무것도 넣지 않은 새 박자를 되돌린다 — 그 뒤로 고친 것이 없으면 되돌리기로(기록이 남지 않는다),
    /// 다른 것을 고쳤으면 걷기로. 이미 무엇이 걸렸으면 그대로 둔다. 되돌렸으면 true.
    /// </summary>
    private bool RevertFreshBeat()
    {
        if (_freshBeat is not { } fresh || _session is null)
        {
            return false;
        }

        _freshBeat = null;

        if (SelectedLine is not { } line || LineKey(line) != fresh.Line || !ShownEmptyBeats.Contains(fresh.Name))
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
            _status.Text = "연출을 넣지 않아 그 자리를 되돌렸다";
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
