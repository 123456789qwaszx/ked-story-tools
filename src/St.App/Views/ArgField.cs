using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App.Views;

/// <summary>칸 하나를 어떻게 세울지.</summary>
/// <param name="Enabled">고칠 수 있는가 — 읽기만인 줄이면 잠근다.</param>
/// <param name="Live">글이 바뀔 때마다 알리는가(넣기 전에 채우는 칸). 아니면 Enter를 치거나 포커스가 떠날 때 알린다(이미 있는 커맨드의 칸).</param>
/// <param name="Candidates">값의 후보 — 누르는 딱지로 선다.</param>
/// <param name="Fill">카드의 채울 자리 이름(표정 · 인물 …). 빈 칸에 흐리게 보인다.</param>
/// <param name="Describe">값에 대한 풀이 — 슬롯 칸이면 거기 누가 서 있는가. 칸과 후보 딱지에 마우스를 올리면 뜬다. 풀 것이 없으면 null을 돌려준다.</param>
/// <param name="Slots">슬롯 칸의 후보를 자리별로 묶은 것 — 주면 <paramref name="Candidates"/> 대신 이것이 선다(본 무대 · 덮는 화면의 이름 아래에, "누구"를 앞세워).</param>
/// <param name="Book">도감(N1) — 주면 후보가 그림 딱지 · 표정 격자 · 소리 딱지로 선다. 도감이 그 칸을 모르면(인물 · 옷을 모른다) <paramref name="Candidates"/>의 이름 딱지로.</param>
internal sealed record ArgFieldOptions(
    bool Enabled = true, bool Live = false, IReadOnlyList<string>? Candidates = null, string? Fill = null, Func<string, string?>? Describe = null,
    SlotChoices? Slots = null, BookChoices? Book = null);

/// <summary>
/// 커맨드의 인자 칸 하나를 화면의 칸으로 — 갈래가 모양을 정한다(docs/PLAN.md §4.5 · §4.6):
/// 낱말 칸은 체크, 정해진 낱말은 고르는 칸, 이징은 곡선이 딸린 고르는 칸, 그 밖은 글 칸(후보가 있으면 딱지가 딸린다).
/// 이미 있는 커맨드를 고치는 칸과 넣기 전에 채우는 칸이 같은 것을 쓴다.
/// </summary>
internal static partial class ArgField
{
    private const string Unwritten = "(적지 않음)";
    private const int ShownCandidates = 14;
    private const string MoreTag = "more";

    // 이만큼 끌 때마다 한 걸음.
    private const double ScrubPixelsPerStep = 6;

    /// <summary>칸을 세운다.</summary>
    /// <param name="written">대본에 적힌 글(또는 채우고 있는 글). 적지 않았으면 빈 글.</param>
    /// <param name="commit">값이 바뀌었다 — null이면 그 칸을 비운다(적지 않는다).</param>
    public static Control Create(CommandArgSpec spec, string written, ArgFieldOptions options, Action<string?> commit)
    {
        // 낱말이 하나인 낱말 칸은 켜고 끈다(keep_y · flip). 여럿이면 고르는 칸이다(읽는 법 — 적지 않음 · relative · absolute).
        if (spec.Flag && spec.Choices.Count == 1)
        {
            CheckBox box = new() { Content = spec.Choices[0], IsChecked = written.Length > 0, IsEnabled = options.Enabled };
            box.IsCheckedChanged += (_, _) => commit(box.IsChecked == true ? spec.Choices[0] : null);
            return box;
        }

        if (spec.Kind == ArgKind.Ease)
        {
            return EaseField(written, options, commit);
        }

        if (spec.Choices.Count > 0)
        {
            return ChoiceField(spec, written, options, commit);
        }

        return TextField(spec, written, options, commit);
    }

    /// <summary>칸의 이름을 옆으로 끌어 값을 바꾸게 한다 — 수로 읽히는 칸만. 끄는 동안 글이 따라오고 놓을 때 알린다.</summary>
    public static void AttachScrub(TextBlock caption, CommandArgSpec spec, Control cell)
    {
        if (!ValueScrub.CanScrub(spec) || TextBoxOf(cell) is not { IsEnabled: true } box)
        {
            return;
        }

        caption.Cursor = new Cursor(StandardCursorType.SizeWestEast);
        ToolTip.SetTip(caption, "이름을 옆으로 끌면 값이 바뀐다 — Shift를 누르면 잘게");

        double? from = null;
        string start = string.Empty;

        caption.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(caption).Properties.IsLeftButtonPressed)
            {
                return;
            }
            from = e.GetPosition(caption).X;
            start = box.Text ?? string.Empty;
            e.Pointer.Capture(caption);
            e.Handled = true;
        };

        caption.PointerMoved += (_, e) =>
        {
            if (from is { } origin)
            {
                int steps = (int)Math.Round((e.GetPosition(caption).X - origin) / ScrubPixelsPerStep);
                box.Text = ValueScrub.Step(spec, start, steps, e.KeyModifiers.HasFlag(KeyModifiers.Shift)) ?? start;
            }
        };

        caption.PointerReleased += (_, e) =>
        {
            if (from is null)
            {
                return;
            }

            from = null;
            e.Pointer.Capture(null);
            Commit(box);
        };
    }

    /// <summary>
    /// 사람이 하듯 칸에 적는다(테스트 손잡이) — 글 칸은 적고 Enter, 고르는 칸은 그 낱말을 고르고, 낱말 칸은 "켬" · "끔".
    /// 잠긴 칸이거나 그런 낱말이 없으면 false.
    /// </summary>
    public static bool TrySet(Control cell, string text)
    {
        switch (Editor(cell))
        {
            case TextBox box when box.IsEnabled:
                box.Text = text;
                Commit(box);
                return true;

            case ComboBox combo when combo.IsEnabled:
            {
                // 글의 줄이면 그 글, 아니면(앵커 · 자리의 낱말) 보이는 이름이 같은 줄.
                object wanted = text.Length == 0 ? Unwritten : text;
                object? item = combo.Items.Cast<object?>().FirstOrDefault(i => Equals(i, wanted)) ?? combo.Items.Cast<object?>().FirstOrDefault(i => i?.ToString() == text);
                combo.SelectedItem = item;
                return item is not null && Equals(combo.SelectedItem, item);
            }

            case CheckBox check when check.IsEnabled:
                check.IsChecked = text == "켬";
                return true;

            default:
                return false;
        }
    }

    /// <summary>칸의 이름을 걸음 수만큼 끈 것과 같다(테스트 손잡이). 끌 수 없는 칸이면 false.</summary>
    public static bool TryScrub(CommandArgSpec spec, Control cell, int steps, bool fine)
    {
        if (TextBoxOf(cell) is not { IsEnabled: true } box || ValueScrub.Step(spec, box.Text, steps, fine) is not { } moved)
        {
            return false;
        }

        box.Text = moved;
        Commit(box);
        return true;
    }

    /// <summary>칸에 마우스를 올리면 뜨는 글(테스트 손잡이). 없으면 null.</summary>
    public static string? TipOf(Control cell) => TextBoxOf(cell) is { } box ? ToolTip.GetTip(box) as string : null;

    /// <summary>칸에 딸린 후보 딱지의 수(펴고 접는 딱지는 빼고). 후보가 없는 칸이면 0.</summary>
    public static int CandidateCount(Control cell)
        => SlotsOf(cell) is { } slots ? slots.Shown.Sum(g => g.Keys.Count)
            : BookOf(cell) is { } book ? book.Plain?.Children.Count(c => !Equals(c.Tag, MoreTag)) ?? book.Shown.Count
            : Chips(cell)?.Children.Count(c => !Equals(c.Tag, MoreTag)) ?? 0;

    /// <summary>후보를 모두 펴거나 다시 접는다 — 끝의 딱지를 누른 것과 같다. 펼 것이 없으면 false.</summary>
    public static bool ToggleCandidates(Control cell)
    {
        if (SlotsOf(cell) is { } slots)
        {
            slots.Toggle?.Invoke();
            return slots.Toggle is not null;
        }

        if (BookOf(cell) is { } book)
        {
            Action? flip = book.Plain is { Tag: Action plain } && book.Plain.Children.Any(c => Equals(c.Tag, MoreTag)) ? plain : book.Toggle;
            flip?.Invoke();
            return flip is not null;
        }

        if (Chips(cell) is not { Tag: Action toggle } chips || chips.Children.All(c => !Equals(c.Tag, MoreTag)))
        {
            return false;
        }

        toggle();
        return true;
    }

    /// <summary>슬롯 칸에 보이는 후보 — 자리의 이름과 그 아래 딱지가 적는 글, 위에서부터(테스트 손잡이). 자리별 후보가 없는 칸이면 빈 목록.</summary>
    public static IReadOnlyList<(string Title, IReadOnlyList<string> Keys)> SlotGroups(Control cell)
        => SlotsOf(cell) is { } slots ? [.. slots.Shown.Select(g => (g.Title, (IReadOnlyList<string>)[.. g.Keys]))] : [];

    /// <summary>슬롯 후보의 딱지를 누른 것과 같다(테스트 손잡이). 보이는 딱지에 그 글이 없으면 false.</summary>
    public static bool PickSlot(Control cell, string key)
    {
        if (SlotsOf(cell) is not { } slots || !slots.Picks.TryGetValue(key, out Action? pick))
        {
            return false;
        }

        pick();
        return true;
    }

    private static WrapPanel? Chips(Control cell) => (cell as Panel)?.Children.OfType<WrapPanel>().FirstOrDefault();

    private static SlotPanel? SlotsOf(Control cell) => (cell as Panel)?.Children.OfType<SlotPanel>().FirstOrDefault();

    // 글 칸에 Enter를 친 것과 같다 — 칸이 제 손으로 알린다.
    private static void Commit(TextBox box) => box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

    // 후보나 곡선이 딸린 칸은 한 덩이로 싸여 있다 — 그 안의 고치는 칸.
    private static Control Editor(Control cell) => cell is Panel panel ? panel.Children.FirstOrDefault(c => c is TextBox or ComboBox or CheckBox) ?? cell : cell;

    private static TextBox? TextBoxOf(Control cell) => Editor(cell) as TextBox;

    /// <summary>
    /// 범위가 있는 칸 — 글 칸 아래에 슬라이더가 선다(명세 표의 최소 · 최대 안에서만 움직인다).
    /// 끄는 동안은 글만 따라오고, 놓을 때 한 번 알린다(되돌리기 한 칸).
    /// </summary>
    private static Control WithSlider(CommandArgSpec spec, TextBox box, (double Min, double Max) range, Action send)
    {
        Slider slider = new()
        {
            Minimum = range.Min,
            Maximum = range.Max,
            SmallChange = (range.Max - range.Min) / 100,
            LargeChange = (range.Max - range.Min) / 10,
            Value = ValueScrub.ValueOf(spec, box.Text) ?? range.Min,
            Margin = new Thickness(0, -6, 0, -6),
        };
        ToolTip.SetTip(slider, $"{range.Min:0.##} ~ {range.Max:0.##}");

        bool sliding = false;

        slider.ValueChanged += (_, e) =>
        {
            if (sliding)
            {
                return;
            }

            // 손잡이를 움직였다 — 칸에 적을 글로 옮긴다. 글이 바뀌며 손잡이를 다시 놓지 않게 막는다.
            sliding = true;
            box.Text = ValueScrub.Slide(spec, box.Text, e.NewValue) ?? box.Text;
            sliding = false;
        };

        box.TextChanged += (_, _) =>
        {
            if (!sliding && ValueScrub.ValueOf(spec, box.Text) is { } value)
            {
                sliding = true;
                slider.Value = value;
                sliding = false;
            }
        };

        slider.AddHandler(InputElement.PointerReleasedEvent, (_, _) => send(), Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        slider.PointerCaptureLost += (_, _) => send();
        slider.KeyUp += (_, _) => send();

        return new StackPanel { Spacing = 0, Children = { box, slider } };
    }

    /// <summary>슬라이더를 그 값에 놓고 뗀 것과 같다(테스트 손잡이). 슬라이더가 없는 칸이면 false.</summary>
    public static bool TrySlide(Control cell, double value)
    {
        if (cell is not Panel panel || panel.Children.OfType<Slider>().FirstOrDefault() is not { } slider || TextBoxOf(cell) is not { IsEnabled: true } box)
        {
            return false;
        }

        slider.Value = value;
        Commit(box);
        return true;
    }

    /// <summary>그 칸의 슬라이더가 서 있는 값. 슬라이더가 없으면 null.</summary>
    public static double? SliderValue(Control cell)
        => cell is Panel panel && panel.Children.OfType<Slider>().FirstOrDefault() is { } slider ? slider.Value : null;

    private static Control TextField(CommandArgSpec spec, string written, ArgFieldOptions options, Action<string?> commit)
    {
        string placeholder = options.Fill is { } fill ? $"{fill} — 채운다"
            : spec.Default is { Length: > 0 } fallback ? $"{fallback} — 적지 않음"
            : spec.Optional ? "적지 않음" : "꼭 적는다";

        TextBox box = new() { Text = written, PlaceholderText = placeholder, IsEnabled = options.Enabled, FontFamily = Palette.Mono, FontSize = 13 };
        string last = written;

        void Send()
        {
            string now = (box.Text ?? string.Empty).Trim();

            if (now != last)
            {
                last = now;
                commit(now.Length == 0 ? null : now);
            }
        }

        if (options.Live)
        {
            box.TextChanged += (_, _) => Send();
        }
        else
        {
            box.LostFocus += (_, _) => Send();
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Send();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && !options.Live)
            {
                box.Text = written;
                last = written;
                e.Handled = true;
            }
        };

        if (options.Describe is { } describe)
        {
            // 잠긴 칸(읽기만인 줄)에서도 뜨게 한다 — 누가 서 있는지는 고치지 않아도 알고 싶다.
            ToolTip.SetShowOnDisabled(box, true);
            void Explain() => ToolTip.SetTip(box, describe((box.Text ?? string.Empty).Trim()));
            box.TextChanged += (_, _) => Explain();
            Explain();
        }

        // 범위가 있고 적힌 글이 그 범위로 읽힐 때(수 · 같은 단위)만 슬라이더가 선다.
        if (options.Enabled && ValueScrub.RangeOf(spec) is { } range && ValueScrub.ValueOf(spec, written) is not null)
        {
            return WithSlider(spec, box, range, Send);
        }

        // 슬롯 칸 — 후보가 자리별로 선다.
        if (options.Enabled && options.Slots is { } slots && (slots.Groups.Count > 0 || slots.Elsewhere.Count > 0))
        {
            return new StackPanel { Spacing = 3, Children = { SlotChips(box, slots, options.Describe, Send), box } };
        }

        // 도감 — 그림 딱지 · 표정 격자 · 소리 딱지(N1).
        if (options.Enabled && options.Book is { } book)
        {
            return new StackPanel { Spacing = 3, Children = { BookChips(box, book, options.Candidates, options.Describe, Send), box } };
        }

        if (!options.Enabled || options.Candidates is not { Count: > 0 } candidates)
        {
            return box;
        }

        return new StackPanel { Spacing = 3, Children = { box, PlainChips(box, candidates, options.Describe, Send) } };
    }

    /// <summary>
    /// 이름 딱지 — 후보를 누르면 그 값이 된다. 많으면 앞의 몇만 보이고, 끝의 딱지를 누르면 모두 펴진다(다시 누르면 접힌다).
    /// 펴고 접는 일은 <see cref="WrapPanel.Tag"/>에 든다.
    /// </summary>
    private static WrapPanel PlainChips(TextBox box, IReadOnlyList<string> candidates, Func<string, string?>? describe, Action send)
    {
        WrapPanel chips = new();
        bool expanded = false;

        void Fill()
        {
            chips.Children.Clear();
            string now = (box.Text ?? string.Empty).Trim();

            foreach (string candidate in expanded ? candidates : candidates.Take(ShownCandidates))
            {
                bool current = candidate == now;
                Border chip = Palette.Chip(candidate, current ? null : Palette.Dim, current ? Palette.Picked : null, Palette.Mono);
                chip.Margin = new Thickness(0, 0, 4, 3);
                chip.Cursor = new Cursor(StandardCursorType.Hand);

                if (describe?.Invoke(candidate) is { } about)
                {
                    ToolTip.SetTip(chip, about);
                }

                chip.PointerPressed += (_, _) =>
                {
                    box.Text = candidate;
                    send();
                };
                chips.Children.Add(chip);
            }

            if (candidates.Count > ShownCandidates)
            {
                Border more = Palette.Chip(expanded ? "접기" : $"… {candidates.Count - ShownCandidates}개 더", Palette.Faint, Brushes.Transparent);
                more.Tag = MoreTag;
                more.Margin = new Thickness(0, 0, 4, 3);
                more.Cursor = new Cursor(StandardCursorType.Hand);
                ToolTip.SetTip(more, expanded ? "앞의 몇 개만 보인다" : "후보를 모두 편다");
                more.PointerPressed += (_, e) =>
                {
                    Toggle();
                    e.Handled = true;
                };
                chips.Children.Add(more);
            }
        }

        void Toggle()
        {
            expanded = !expanded;
            Fill();
        }

        chips.Tag = (Action)Toggle;
        Fill();
        return chips;
    }

    // 자리의 이름이 서는 너비 — 딱지들의 왼쪽이 줄마다 맞는다.
    private const double PlaceTitleWidth = 52;
    private const string ElsewhereTitle = "이 줄에 없음";

    /// <summary>슬롯 후보의 묶음 — 자리마다 한 줄. 테스트가 보이는 것과 누르는 것을 여기서 읽는다.</summary>
    private sealed class SlotPanel : StackPanel
    {
        /// <summary>보이는 줄 — 자리의 이름과 딱지가 적는 글.</summary>
        public List<(string Title, List<string> Keys)> Shown { get; } = [];

        /// <summary>딱지가 적는 글 → 누르면 하는 일.</summary>
        public Dictionary<string, Action> Picks { get; } = new(StringComparer.Ordinal);

        /// <summary>"이 줄에 없는 슬롯"을 펴고 접는다. 접을 것이 없으면 null.</summary>
        public Action? Toggle { get; set; }
    }

    /// <summary>
    /// 슬롯 칸의 후보(docs/PLAN.md §2.7 L3 ~ L5) — 그 줄에 살아 있는 슬롯이 선 자리(본 무대 · 덮는 화면의 이름) 아래에 선다.
    /// 딱지는 "누구"를 앞세우고 슬롯 키를 뒤에 흐리게 단다. 숨은 슬롯은 흐리다. 그 줄에 없는 슬롯은 접혀 있다 —
    /// 살아 있는 것이 하나도 없으면(무대를 세우는 줄 앞이다) 접지 않고 그대로 늘어놓는다.
    /// </summary>
    private static SlotPanel SlotChips(TextBox box, SlotChoices slots, Func<string, string?>? describe, Action send)
    {
        SlotPanel panel = new() { Spacing = 2 };
        bool foldable = slots.Groups.Count > 0 && slots.Elsewhere.Count > 0;
        bool expanded = !foldable;

        Border Chip(string key, string? who, bool faint, List<string> keys)
        {
            bool current = key == (box.Text ?? string.Empty).Trim();
            StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 5 };

            if (who is not null)
            {
                TextBlock name = new() { Text = who, FontSize = 13, FontWeight = FontWeight.SemiBold };

                if (faint)
                {
                    name.Foreground = Palette.Faint;
                }

                content.Children.Add(name);
            }

            content.Children.Add(new TextBlock
            {
                IsVisible = who != key,
                Text = key,
                FontSize = who is null ? 12 : 11,
                FontFamily = Palette.Mono,
                Foreground = who is null && !faint ? Palette.Dim : Palette.Faint,
                VerticalAlignment = VerticalAlignment.Center,
            });

            Border chip = new()
            {
                Background = current ? Palette.Picked : Palette.Raised,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1),
                Margin = new Thickness(0, 0, 4, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = content,
            };

            if (describe?.Invoke(key) is { } about)
            {
                ToolTip.SetTip(chip, about);
            }

            void Pick()
            {
                box.Text = key;
                send();
            }

            chip.PointerPressed += (_, _) => Pick();
            panel.Picks[key] = Pick;
            keys.Add(key);
            return chip;
        }

        void Row(string title, List<string> keys, IEnumerable<Control> chips, IBrush? titleBrush = null)
        {
            WrapPanel wrap = new();
            wrap.Children.AddRange(chips);

            TextBlock caption = new()
            {
                Text = title,
                Width = PlaceTitleWidth,
                FontSize = 11,
                Foreground = titleBrush ?? Palette.Faint,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 6, 0),
            };
            ToolTip.SetTip(caption, title);
            DockPanel.SetDock(caption, Dock.Left);

            panel.Children.Add(new DockPanel { Children = { caption, wrap } });
            panel.Shown.Add((title, keys));
        }

        Border More(string text, string tip)
        {
            Border more = Palette.Chip(text, Palette.Faint, Brushes.Transparent);
            more.Tag = MoreTag;
            more.Margin = new Thickness(0, 0, 4, 3);
            more.Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(more, tip);
            more.PointerPressed += (_, e) =>
            {
                Toggle();
                e.Handled = true;
            };
            return more;
        }

        void Fill()
        {
            panel.Children.Clear();
            panel.Shown.Clear();
            panel.Picks.Clear();

            foreach (SlotChoiceGroup group in slots.Groups)
            {
                List<string> keys = [];
                // 덮는 화면의 이름은 그 색으로 — 가운데의 꼬리표와 같다(§2.8 M1).
                Row(group.Title, keys, [.. group.Slots.Select(s => Chip(s.Key, s.Who ?? "빈 슬롯", !s.Visible, keys))], group.Main ? null : Palette.Overlay);
            }

            if (slots.Elsewhere.Count == 0)
            {
                return;
            }

            if (!expanded)
            {
                WrapPanel folded = new() { Children = { More($"… 이 줄에 없는 슬롯 {slots.Elsewhere.Count}개", "아직 세우지 않았거나 닫혀 사라진 슬롯을 편다") } };
                panel.Children.Add(folded);
                return;
            }

            List<string> elsewhere = [];
            List<Control> chips = [.. slots.Elsewhere.Select(key => Chip(key, null, foldable, elsewhere))];

            if (foldable)
            {
                chips.Add(More("접기", "이 줄에 살아 있는 슬롯만 보인다"));
                Row(ElsewhereTitle, elsewhere, chips);
            }
            else
            {
                // 살아 있는 슬롯이 없다 — 자리의 이름 없이 대본에 쓰인 슬롯을 그대로 늘어놓는다.
                WrapPanel flat = new();
                flat.Children.AddRange(chips);
                panel.Children.Add(flat);
                panel.Shown.Add((string.Empty, elsewhere));
            }
        }

        void Toggle()
        {
            expanded = !expanded;
            Fill();
        }

        panel.Toggle = foldable ? Toggle : null;
        Fill();
        return panel;
    }

    private static Control ChoiceField(CommandArgSpec spec, string written, ArgFieldOptions options, Action<string?> commit)
    {
        List<string> items = [.. spec.Choices];

        if (spec.Optional)
        {
            items.Insert(0, Unwritten);
        }

        ComboBox combo = new()
        {
            ItemsSource = items,
            SelectedIndex = written.Length > 0 ? items.FindIndex(i => string.Equals(i, written, StringComparison.OrdinalIgnoreCase)) : spec.Optional ? 0 : -1,
            IsEnabled = options.Enabled,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string picked)
            {
                commit(picked == Unwritten ? null : picked);
            }
        };

        return combo;
    }

    // 이징 — 이름을 고르면 곁의 곡선이 그 모양을 보인다. 표에 없는 이름이 적혀 있으면 그것도 목록에 남긴다.
    private static Control EaseField(string written, ArgFieldOptions options, Action<string?> commit)
    {
        List<string> items = [Unwritten, .. Enum.GetNames<EaseKind>()];

        if (written.Length > 0 && !items.Contains(written))
        {
            items.Add(written);
        }

        ComboBox combo = new()
        {
            ItemsSource = items,
            SelectedItem = written.Length > 0 ? written : Unwritten,
            IsEnabled = options.Enabled,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        EaseCurve curve = new() { Kind = Enum.TryParse(written, out EaseKind kind) ? kind : null };

        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string picked)
            {
                curve.Kind = Enum.TryParse(picked, out EaseKind now) ? now : null;
                commit(picked == Unwritten ? null : picked);
            }
        };

        DockPanel.SetDock(curve, Dock.Right);
        curve.Margin = new Thickness(6, 0, 0, 0);
        return new DockPanel { Children = { curve, combo } };
    }
}
