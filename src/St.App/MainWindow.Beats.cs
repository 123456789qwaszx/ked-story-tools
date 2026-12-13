using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;
using St.Authoring.Composing;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 박자 놓기(K8 I5 — docs/PLAN.md §2.5 L5) — 고른 줄의 글을 글자마다 펴고, 박자를 골라 놓을 글자를 누른다.
/// 박자의 자리는 시간이 아니라 "어느 글자 앞"이다 — 그 글자가 드러나기 직전에 그 박자의 커맨드가 열린다.
/// 글은 바뀌지 않는다(<see cref="EditSession.PlaceBeat"/>). 다시 볼 줄에서는 새 글 위에 놓는다 — 놓으면 그 줄은 확인된다(C7).
/// 새 박자를 놓고 빈 박자를 걷는 것도 이 칸이다(I8 — <see cref="EditSession.AddBeat"/> · <see cref="EditSession.RemoveBeat"/>).
/// 옮길 박자가 없는 줄에는 「＋ 새 박자」 단추 한 줄만 서고, 누르면 글자 칸이 펴진다.
/// </summary>
public partial class MainWindow
{
    // 고른 것이 새 박자일 때의 표시 — 박자의 차례(0부터)와 겹치지 않는다.
    private const int NewBeatPick = -1;

    private int? _pickedBeat;

    /// <summary>가운데에 편 줄의 글과 박자 — 줄 ID가 없으면 null(칸이 서지 않는다).</summary>
    internal BeatLine? ShownBeats { get; private set; }

    /// <summary>이 줄에 새 박자를 놓으면 붙을 이름 — 붙일 이름이 없으면 null.</summary>
    internal string? ShownNewBeat { get; private set; }

    /// <summary>이 줄의 빈 박자(커맨드도 간격도 걸리지 않은 것) — 「걷기」가 선다.</summary>
    internal IReadOnlySet<string> ShownEmptyBeats { get; private set; } = new HashSet<string>();

    /// <summary>글자 칸이 펴져 있는가 — 옮길 박자가 있거나 새 박자를 골랐을 때.</summary>
    internal bool BeatLettersShown { get; private set; }

    /// <summary>놓으려고 고른 박자의 이름. 새 박자를 골랐거나 고르지 않았으면 null.</summary>
    internal string? PickedBeat => _pickedBeat is { } index && index != NewBeatPick ? ShownBeats?.Beats.FirstOrDefault(b => b.Index == index)?.Name : null;

    /// <summary>새 박자를 골랐는가.</summary>
    internal bool PickingNewBeat => _pickedBeat == NewBeatPick;

    /// <summary>박자를 놓는 칸 — 줄 ID가 있는 줄에 선다.</summary>
    private Control? BuildBeats(LibraryLine line, bool otherLine)
    {
        if (otherLine)
        {
            _pickedBeat = null;
        }

        ShownBeats = _session?.BeatsOf(line);
        ShownNewBeat = ShownBeats is null ? null : _session!.NextBeatName(line);
        ShownEmptyBeats = ShownBeats is null ? new HashSet<string>() : _session!.EmptyBeats(line);
        BeatLettersShown = false;

        if (ShownBeats is not { } shown)
        {
            _pickedBeat = null;
            return null;
        }

        List<BeatSpot> movable = shown.Beats.Where(b => b.Movable).ToList();

        // 고른 것이 없어졌으면 놓는다. 옮길 박자가 하나뿐이면 고를 것이 없다 — 이미 골라 둔다.
        bool stillThere = _pickedBeat == NewBeatPick ? ShownNewBeat is not null : movable.Any(b => b.Index == _pickedBeat);

        if (_pickedBeat is null || !stillThere)
        {
            _pickedBeat = movable.Count == 1 ? movable[0].Index : null;
        }

        // 옮길 박자가 없고 새 박자도 고르지 않았다 — 단추 한 줄만.
        if (movable.Count == 0 && _pickedBeat != NewBeatPick)
        {
            return ShownNewBeat is { } next ? BuildNewBeatRow(next) : null;
        }

        BeatLettersShown = true;
        WrapPanel chips = new() { Orientation = Orientation.Horizontal, ItemSpacing = 4, LineSpacing = 4 };

        foreach (BeatSpot beat in movable)
        {
            bool empty = ShownEmptyBeats.Contains(beat.Name);
            string where = beat.Position >= shown.Body.Length ? "글 끝" : $"{beat.Position}번째 글자 앞";

            ToggleButton chip = new()
            {
                IsChecked = beat.Index == _pickedBeat,
                Padding = new Thickness(8, 2),
                Content = new TextBlock
                {
                    Text = empty ? $"{beat.Name} · {where} · 비었다" : $"{beat.Name} · {where}",
                    FontFamily = Palette.Mono,
                    FontSize = 12,
                },
            };

            int index = beat.Index;
            chip.Click += (_, _) =>
            {
                _pickedBeat = index;
                ShowSelectedLine();
            };
            chips.Children.Add(chip);

            if (empty)
            {
                Button remove = new() { Content = "걷기", Padding = new Thickness(6, 2), FontSize = 11 };
                ToolTip.SetTip(remove, $"빈 박자 {beat.Name}를 걷는다 — 커맨드도 간격도 걸리지 않았다. 글은 그대로다");
                string name = beat.Name;
                remove.Click += (_, _) => RemoveEmptyBeat(name);
                chips.Children.Add(remove);
            }
        }

        if (ShownNewBeat is { } fresh)
        {
            ToggleButton chip = new()
            {
                IsChecked = _pickedBeat == NewBeatPick,
                Padding = new Thickness(8, 2),
                Content = new TextBlock { Text = $"＋ 새 박자 {fresh}", FontFamily = Palette.Mono, FontSize = 12 },
            };
            chip.Click += (_, _) => PickNewBeat();
            chips.Children.Add(chip);
        }

        // 글자마다 누를 자리 — 그 글자 앞에 놓는다. 이미 놓인 박자는 그 자리에 이름으로 선다.
        WrapPanel letters = new() { Orientation = Orientation.Horizontal };

        for (int i = 0; i <= shown.Body.Length; i++)
        {
            foreach (BeatSpot beat in shown.Beats.Where(b => b.Position == i || (i == shown.Body.Length && b.Position > i)))
            {
                letters.Children.Add(new Border
                {
                    Background = beat.Index == _pickedBeat ? Palette.Warning : Palette.Line,
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(3, 0),
                    Margin = new Thickness(1, 3),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = beat.Name, FontFamily = Palette.Mono, FontSize = 10, Foreground = beat.Index == _pickedBeat ? Palette.OnColor : Palette.Dim },
                });
            }

            bool end = i == shown.Body.Length;
            int position = i;

            TextBlock letter = new() { Text = end ? "⏎ 글 끝" : shown.Body[i].ToString(), FontSize = end ? 11 : 16, VerticalAlignment = VerticalAlignment.Center };

            if (end)
            {
                letter.Foreground = Palette.Faint;
            }

            Border spot = new() { Background = Brushes.Transparent, Padding = new Thickness(end ? 6 : 1, 2), Child = letter };

            // 글 첫머리(0)에는 놓지 않는다 — 앞 앵커의 자리다.
            if (i >= 1)
            {
                spot.Cursor = new Cursor(StandardCursorType.Hand);
                spot.PointerPressed += (_, _) => PlaceBeatAt(position);
            }

            letters.Children.Add(spot);
        }

        string hint = ShownReview is not null
            ? "박자 놓기 — 새 글 위에 놓는다. 놓으면 이 줄은 확인된다"
            : _pickedBeat == NewBeatPick
                ? $"새 박자 {ShownNewBeat} — 놓을 글자를 누른다. 그 글자가 드러나기 직전에 열린다. 놓으면 아래 칸에서 커맨드를 더한다"
                : "박자 놓기 — 박자를 고르고 놓을 글자를 누른다. 그 글자가 드러나기 직전에 열린다";

        return BeatsBox(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = hint, FontSize = 12, Foreground = Palette.Dim, TextWrapping = TextWrapping.Wrap },
                chips,
                letters,
            },
        });
    }

    // 옮길 박자가 없는 줄 — 「＋ 새 박자」 단추 한 줄. 누르면 글자 칸이 펴진다.
    private Control BuildNewBeatRow(string next)
    {
        Button add = new() { Content = $"＋ 새 박자 {next}", Padding = new Thickness(8, 2), FontSize = 12 };
        ToolTip.SetTip(add, "말 도중에 커맨드를 열 자리를 놓는다 — 누르고 글자를 고른다");
        add.Click += (_, _) => PickNewBeat();

        return BeatsBox(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "박자", FontSize = 12, Foreground = Palette.Dim, VerticalAlignment = VerticalAlignment.Center },
                add,
            },
        });
    }

    private static Border BeatsBox(Control child) => new()
    {
        BorderBrush = Palette.Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(10, 8),
        Child = child,
    };

    // ── 조작 · 테스트 손잡이 ────────────────────────────────────────────────

    /// <summary>놓을 박자를 이름으로 고른다. 옮길 수 있는 그 이름의 박자가 없으면 false.</summary>
    internal bool PickBeat(string name)
    {
        if (ShownBeats?.Beats.FirstOrDefault(b => b.Movable && b.Name == name) is not { } beat)
        {
            return false;
        }

        _pickedBeat = beat.Index;
        ShowSelectedLine();
        return true;
    }

    /// <summary>새 박자를 고른다 — 다음에 누르는 글자 앞에 선다. 붙일 이름이 없으면 false.</summary>
    internal bool PickNewBeat()
    {
        if (ShownNewBeat is null)
        {
            return false;
        }

        _pickedBeat = NewBeatPick;
        ShowSelectedLine();
        return true;
    }

    /// <summary>
    /// 고른 박자를 그 글자 앞에 놓는다 — 새 박자를 골랐으면 새로 놓는다. <paramref name="position"/>은 화자를 뺀 글에서의 자리
    /// (1 ~ 글의 길이, 길이면 글 끝). 파일에 쓰고 되돌리기 한 칸이다. 놓지 못했으면 false.
    /// </summary>
    internal bool PlaceBeatAt(int position)
    {
        if (_session is null || _lines.SelectedItem is not LibraryLine line)
        {
            return false;
        }

        if (_pickedBeat is not { } beat)
        {
            _status.Text = "놓을 박자를 먼저 고른다";
            return false;
        }

        bool fresh = beat == NewBeatPick;
        string? name = fresh ? ShownNewBeat : PickedBeat;
        bool review = ShownReview is not null;
        EditOutcome outcome = fresh ? _session.AddBeat(line, position) : _session.PlaceBeat(line, beat, position);

        if (!outcome.Ok)
        {
            _status.Text = $"놓지 못했다 — {DirectorText.Clean(outcome.Error)}";
            return false;
        }

        if (!outcome.Changed)
        {
            return false;
        }

        ReloadKeepingSelection();

        // 새 박자는 놓은 뒤 그것을 고르고 더하기를 연다(§2.20) — 다시 옮길 수 있고, 더하기를 닫아도 빈 박자는 골라진 채라 걷을 수 있다.
        if (fresh && name is not null && ShownBeats?.Beats.FirstOrDefault(b => b.Name == name) is { } placed)
        {
            _pickedBeat = placed.Index;
            OpenAdd(name);
        }

        string confirmed = review ? " — 이 줄을 새 글로 확인했다" : string.Empty;
        _status.Text = _session.ComposeProblem is { } held
            ? $"연출 층에 썼다 — {held}"
            : fresh
                ? $"새 박자 {name}를 놓았다{confirmed} — 아래 칸에서 {name}에 커맨드를 더한다 · 되돌리기 Ctrl+Z"
                : $"박자 {name}를 놓았다{confirmed} · 되돌리기 Ctrl+Z";
        return true;
    }

    /// <summary>빈 박자를 걷는다 — 커맨드도 간격도 걸리지 않은 것만. 파일에 쓰고 되돌리기 한 칸이다. 걷지 못했으면 false.</summary>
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

        // 박자의 차례가 당겨진다 — 고른 것은 놓고 다시 고르게 한다.
        _pickedBeat = null;
        ReloadKeepingSelection();
        _status.Text = _session.ComposeProblem is { } held
            ? $"연출 층에 썼다 — {held}"
            : $"빈 박자 {name}를 걷었다 · 되돌리기 Ctrl+Z";
        return true;
    }
}
