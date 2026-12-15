using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using St.Authoring.Reading;

namespace St.App.Views;

/// <summary>
/// 도감으로 서는 칸의 후보(docs/PLAN.md §2.15 — N1) — 꼴과, 칸에 적힌 글을 받아 도감의 칸들을 내는 함수.
/// 함수가 null을 내면(인물 · 옷을 모른다) 그 칸은 이름 딱지(<see cref="ArgFieldOptions.Candidates"/>)로 선다.
/// 넣기 전에 채우는 칸은 다른 칸(캐릭터 · 포즈 · 슬롯)이 바뀌면 <see cref="Refresh"/>로 다시 세운다 — 표정의 격자가 따라온다.
/// </summary>
internal sealed class BookChoices(BookShape shape, Func<string, IReadOnlyList<BookItem>?> items)
{
    public BookShape Shape { get; } = shape;

    /// <summary>칸에 적힌 글을 받아 보일 칸들 — null이면 이름 딱지로.</summary>
    public IReadOnlyList<BookItem>? Items(string current) => items(current);

    /// <summary>다시 세울 때.</summary>
    public event Action? Changed;
    public Action<string>? OpenAsset { get; set; }

    /// <summary>보이는 칸들을 다시 세운다 — 이 칸이 기대는 다른 칸이 바뀌었다.</summary>
    public void Refresh() => Changed?.Invoke();
}

internal static partial class ArgField
{
    private const string MissingText = "파일 없음";

    /// <summary>도감의 칸들 — 테스트가 보이는 것과 누르는 것을 여기서 읽는다.</summary>
    private sealed class BookPanel : StackPanel
    {
        /// <summary>보이는 칸 — 칸의 글과 파일이 없는가. 이름 딱지로 섰으면 빈 목록.</summary>
        public List<(string Key, bool Missing)> Shown { get; } = [];

        /// <summary>칸의 글 → 누르면 하는 일.</summary>
        public Dictionary<string, Action> Picks { get; } = new(StringComparer.Ordinal);

        /// <summary>칸의 글 → 크게 보기 아래의 글(파일이 없으면 그렇다는 글).</summary>
        public Dictionary<string, string> Captions { get; } = new(StringComparer.Ordinal);

        /// <summary>칸의 글 → 그 딱지.</summary>
        public Dictionary<string, Border> Chips { get; } = new(StringComparer.Ordinal);

        /// <summary>펴고 접는다. 펼 것이 없으면 null.</summary>
        public Action? Toggle { get; set; }

        /// <summary>도감의 칸이 아니라 이름 딱지로 섰다.</summary>
        public WrapPanel? Plain { get; set; }

        /// <summary>도감의 꼴.</summary>
        public BookShape Shape { get; init; }
    }

    /// <summary>도감의 칸이 선 칸이면 그 꼴. 아니면(이름 딱지 · 도감 밖) null(테스트 손잡이).</summary>
    public static BookShape? BookShapeOf(Control cell) => BookOf(cell) is { Plain: null } panel ? panel.Shape : null;

    /// <summary>도감의 칸에 보이는 것 — 칸의 글과 파일이 없는가, 차례대로(테스트 손잡이). 도감의 칸이 아니면 빈 목록.</summary>
    public static IReadOnlyList<(string Key, bool Missing)> BookItems(Control cell) => BookOf(cell) is { } panel ? [.. panel.Shown] : [];

    /// <summary>도감의 칸을 누른 것과 같다(테스트 손잡이). 보이는 칸에 그 글이 없으면 false.</summary>
    public static bool PickBook(Control cell, string key)
    {
        if (BookOf(cell) is not { } panel || !panel.Picks.TryGetValue(key, out Action? pick))
        {
            return false;
        }

        pick();
        return true;
    }

    /// <summary>그 칸에 마우스를 올리면 크게 보기 아래에 뜨는 글(테스트 손잡이). 보이지 않는 칸이면 null.</summary>
    public static string? BookCaption(Control cell, string key) => BookOf(cell)?.Captions.GetValueOrDefault(key);

    /// <summary>그 칸에 마우스를 올리면 뜨는 것 — 큰 그림과 글, 또는 글(테스트 손잡이 — 그림으로 뽑아 본다). 보이지 않는 칸이면 null.</summary>
    public static object? BookTip(Control cell, string key)
        => BookOf(cell)?.Chips.GetValueOrDefault(key) is { } chip ? ToolTip.GetTip(chip) : null;

    internal static ContextMenu? BookMenu(Control cell, string key)
        => BookOf(cell)?.Chips.GetValueOrDefault(key)?.ContextMenu;

    private static BookPanel? BookOf(Control cell) => (cell as Panel)?.Children.OfType<BookPanel>().FirstOrDefault();

    /// <summary>
    /// 도감의 칸들 — 그림 딱지(작은 그림과 이름 · 곁의 글)나 소리 딱지(이름과 길이). 마우스를 올리면 큰 그림과 크기가 뜨고, 누르면 그 값이 된다.
    /// 파일이 없는 이름(대본에만 쓰였다)은 점선의 빈 칸 「파일 없음」이다. 많으면 두 줄만 보이고 끝의 딱지로 편다.
    /// </summary>
    private static BookPanel BookChips(TextBox box, BookChoices book, IReadOnlyList<string>? candidates, Func<string, string?>? describe, Action send)
    {
        BookPanel panel = new() { Spacing = 2, Shape = book.Shape };
        bool expanded = false;

        string Now() => (box.Text ?? string.Empty).Trim();

        bool IsCurrent(string key, string now) => book.Shape switch
        {
            BookShape.Face => key == (ProjectBook.NormalizeFace(now) ?? now),
            BookShape.Emoji => key == now,
            _ => string.Equals(key, now, StringComparison.OrdinalIgnoreCase),
        };

        void Fill()
        {
            panel.Children.Clear();
            panel.Shown.Clear();
            panel.Picks.Clear();
            panel.Captions.Clear();
            panel.Chips.Clear();
            panel.Plain = null;
            panel.Toggle = null;

            string now = Now();

            if (book.Items(now) is not { } items)
            {
                // 인물 · 옷을 모른다 — 대본에 쓰인 값의 이름 딱지로.
                if (candidates is { Count: > 0 })
                {
                    panel.Plain = PlainChips(box, candidates, describe, send);
                    panel.Children.Add(panel.Plain);
                }

                return;
            }

            int? limit = PictureLayout.Shown(book.Shape);
            WrapPanel wrap = new();

            foreach (BookItem item in expanded || limit is null ? items : items.Take(limit.Value))
            {
                Border chip = book.Shape == BookShape.Sound ? SoundChip(item, IsCurrent(item.Key, now)) : Tile(book.Shape, item, IsCurrent(item.Key, now));
                chip.Margin = new Thickness(0, 0, 3, 3);
                chip.Cursor = new Cursor(StandardCursorType.Hand);

                string caption = item.Missing ? $"{item.Key} — 프로젝트에 이 이름의 파일이 없다" : PictureLayout.Caption(item);
                panel.Captions[item.Key] = caption;

                if (item.Missing || book.Shape == BookShape.Sound)
                {
                    ToolTip.SetTip(chip, caption);
                }
                else
                {
                    ToolTip.SetTip(chip, Preview(item, caption));
                }

                void Pick()
                {
                    box.Text = item.Key;
                    send();
                }

                if (item.File is { } file && book.OpenAsset is { } open)
                {
                    var inspect = new MenuItem { Header = "Story Assets에서 보기" };
                    inspect.Click += (_, _) => open(file);
                    chip.ContextMenu = new ContextMenu { Items = { inspect } };
                }
                chip.PointerPressed += (_, e) =>
                {
                    if (e.GetCurrentPoint(chip).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed) Pick();
                };
                panel.Picks[item.Key] = Pick;
                panel.Chips[item.Key] = chip;
                panel.Shown.Add((item.Key, item.Missing));
                wrap.Children.Add(chip);
            }

            if (limit is { } shown && items.Count > shown)
            {
                Border more = Palette.Chip(expanded ? "접기" : $"… {items.Count - shown}개 더", Palette.Faint, Brushes.Transparent);
                more.Tag = MoreTag;
                more.Margin = new Thickness(0, 0, 4, 3);
                more.VerticalAlignment = VerticalAlignment.Center;
                more.Cursor = new Cursor(StandardCursorType.Hand);
                ToolTip.SetTip(more, expanded ? "앞의 두 줄만 보인다" : "후보를 모두 편다");
                more.PointerPressed += (_, e) =>
                {
                    Toggle();
                    e.Handled = true;
                };
                wrap.Children.Add(more);
                panel.Toggle = Toggle;
            }

            panel.Children.Add(wrap);
        }

        void Toggle()
        {
            expanded = !expanded;
            Fill();
        }

        book.Changed += Fill;
        panel.DetachedFromVisualTree += (_, _) => book.Changed -= Fill;
        Fill();
        return panel;
    }

    // 그림 딱지 — 위에 작은 그림(파일이 없으면 점선의 빈 칸), 아래에 이름과 곁의 글.
    private static Border Tile(BookShape shape, BookItem item, bool current)
    {
        (double width, double height) = PictureLayout.Box(shape);
        Control picture;

        if (item.File is { } file)
        {
            Image image = new() { Width = width, Height = height, Stretch = Stretch.Uniform };
            (int X, int Y, int Side)? crop = shape == BookShape.Face && item.Width > 0 ? PictureLayout.FaceCrop(item.Width, item.Height) : null;
            Thumbs.Load(image, file, PictureLayout.DecodeWidth(shape, item.Width, item.Height), crop, item.Width);
            picture = new Border { Width = width, Height = height, Background = Palette.Panel, CornerRadius = new CornerRadius(2), ClipToBounds = true, Child = image };
        }
        else
        {
            picture = new Panel
            {
                Width = width,
                Height = height,
                Children =
                {
                    new Rectangle { Stroke = Palette.Faint, StrokeThickness = 1, StrokeDashArray = [3, 2], RadiusX = 2, RadiusY = 2 },
                    new TextBlock
                    {
                        Text = MissingText, FontSize = 10, Foreground = Palette.Warning, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    },
                },
            };
        }

        StackPanel content = new() { Spacing = 1, Width = width, Children = { picture } };
        TextBlock name = new() { Text = item.Key, FontFamily = Palette.Mono, FontSize = 11, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

        // null을 넣으면 테마의 글자색이 지워진다 — 고르지 않은 것만 흐리게.
        if (!current)
        {
            name.Foreground = Palette.Dim;
        }

        content.Children.Add(name);

        if (item.Note is { Length: > 0 } note)
        {
            content.Children.Add(new TextBlock { Text = note, FontSize = 10, Foreground = Palette.Faint, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        }

        return new Border
        {
            Background = current ? Palette.Picked : Palette.Raised,
            BorderBrush = current ? Palette.PickedEdge : Brushes.Transparent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(2),
            Child = content,
        };
    }

    // 소리 딱지 — 이름과 길이(초). 들어 보기는 하지 않는다.
    private static Border SoundChip(BookItem item, bool current)
    {
        StackPanel content = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            Children = { new TextBlock { Text = item.Key, FontFamily = Palette.Mono, FontSize = 12 } },
        };

        if (!current)
        {
            ((TextBlock)content.Children[0]).Foreground = Palette.Dim;
        }

        if (item.Missing || item.Note is not null)
        {
            content.Children.Add(new TextBlock
            {
                Text = item.Missing ? MissingText : item.Note,
                FontSize = 11,
                Foreground = item.Missing ? Palette.Warning : Palette.Edited,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        return new Border
        {
            Background = current ? Palette.Picked : Palette.Raised,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
    }

    // 크게 보기 — 마우스를 올리면 뜬다. 그림은 뜰 때 뒤에서 푼다.
    private static Control Preview(BookItem item, string caption)
    {
        (double width, double height) = PictureLayout.Preview(item.Width, item.Height);
        Image image = new() { Width = width, Height = height, Stretch = Stretch.Uniform };
        bool loaded = false;

        image.AttachedToVisualTree += (_, _) =>
        {
            if (!loaded && item.File is { } file)
            {
                loaded = true;
                Thumbs.Load(image, file, PictureLayout.PreviewDecodeWidth(item.Width, item.Height));
            }
        };

        return new StackPanel
        {
            Spacing = 4,
            Children =
            {
                image,
                new TextBlock { Text = caption, FontSize = 12, FontFamily = Palette.Mono },
            },
        };
    }
}
