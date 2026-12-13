using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace St.App.Views;

/// <summary>
/// 접히는 옆 칸(docs/PLAN.md §2.17 L3) — 머리(이름 · 접기 단추)와 접힌 띠. 접으면 폭을 기억해 두고 좁은 띠(› 이름)만 남아,
/// 띠를 누르면 편다. 칸의 최소 폭은 가름대를 끌어도 지킨다(<see cref="ColumnDefinition.MinWidth"/>) — 접힌 동안만 풀린다.
/// 왼쪽 칸은 ‹로 접고 ›로 펴며, 오른쪽 칸은 거꾸로다.
/// </summary>
internal sealed class SidePanel
{
    public const double StripWidth = 28;

    private readonly ColumnDefinition _column;
    private readonly ColumnDefinition _splitter;
    private readonly Control _body;
    private readonly Button _fold;
    private readonly Button _strip;
    private double _width;

    /// <param name="column">칸이 선 열.</param>
    /// <param name="splitter">칸 곁의 가름대가 선 열 — 접으면 0이다.</param>
    /// <param name="min">편 칸의 최소 폭 — 이보다 좁게는 끌리지도 정해지지도 않는다.</param>
    /// <param name="onRight">오른쪽에 붙은 칸인가 — 접기 단추의 방향이 바뀐다.</param>
    /// <param name="keyTip">접고 펴는 단축키(툴팁에 든다).</param>
    public SidePanel(ColumnDefinition column, ColumnDefinition splitter, double min, string title, bool onRight, string keyTip, Control content)
    {
        _column = column;
        _splitter = splitter;
        Min = min;
        _width = column.Width.Value;
        _column.MinWidth = min;

        _fold = new Button { Content = onRight ? "›" : "‹", Padding = new Thickness(8, 0), FontSize = 14 };
        _fold.Click += (_, _) => SetOpen(false);
        ToolTip.SetTip(_fold, $"{keyTip} — {title} 칸을 접는다");

        DockPanel head = new() { LastChildFill = true, Margin = new Thickness(8, 8, 8, 2) };
        DockPanel.SetDock(_fold, Dock.Right);
        head.Children.Add(_fold);
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(head, Dock.Top);

        _body = new DockPanel { Children = { head, content } };

        // 접힌 띠 — 어디를 눌러도 편다. 이름은 세로로 선다.
        _strip = new Button
        {
            Width = StripWidth,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(0, 10),
            Background = Palette.Panel,
            CornerRadius = new CornerRadius(0),
            IsVisible = false,
            Content = new StackPanel
            {
                Spacing = 10,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = onRight ? "‹" : "›", FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center },
                    new LayoutTransformControl
                    {
                        LayoutTransform = new RotateTransform(90),
                        Child = new TextBlock { Text = title, FontSize = 12, Foreground = Palette.Dim },
                    },
                },
            },
        };
        _strip.Click += (_, _) => SetOpen(true);
        ToolTip.SetTip(_strip, $"{keyTip} — {title} 칸을 편다");

        View = new Panel { Children = { _body, _strip } };
    }

    /// <summary>열에 놓을 것 — 칸과 접힌 띠.</summary>
    public Control View { get; }

    /// <summary>펴 두기로 한 것(사람이 정한 것 — 창의 꼴에 남는다).</summary>
    public bool IsOpen { get; private set; } = true;

    public event Action? Closed;

    /// <summary>편 칸의 최소 폭.</summary>
    public double Min { get; }

    /// <summary>칸의 폭 — 펴 두기로 한 폭(접었거나 숨겼으면 펼 때의 폭).</summary>
    public double Width => Showing ? _column.Width.Value : _width;

    /// <summary>접힌 띠가 서 있는가.</summary>
    public bool StripShown => _strip.IsVisible && View.IsVisible;

    /// <summary>칸째 숨겼는가 — 띠도 남지 않는다(커맨드 칸의 속성이 아래 칸으로 갔을 때 — §2.20).</summary>
    public bool IsHidden { get; private set; }

    // 열이 편 폭으로 서 있는가 — 그때만 열의 폭이 사람이 정한 폭이다.
    private bool Showing => IsOpen && !IsHidden;

    /// <summary>펴거나 접는다(사람이 정한 것) — 접으면 폭을 기억해 두었다가 펼 때 돌려준다.</summary>
    public void SetOpen(bool open)
    {
        if (open != IsOpen)
        {
            Capture();
            IsOpen = open;
            Apply();
            if (!open)
            {
                Closed?.Invoke();
            }
        }
    }

    /// <summary>칸째 숨기거나 되살린다 — 숨기면 열의 폭이 0이고 띠도 없다. 되살리면 앞의 상태로 돌아간다.</summary>
    public void SetHidden(bool hidden)
    {
        if (hidden != IsHidden)
        {
            Capture();
            IsHidden = hidden;
            Apply();
        }
    }

    /// <summary>폭을 정한다 — 최소 폭보다 좁으면 받지 않는다. 펴 있지 않으면 펼 때 쓴다. 받았으면 true.</summary>
    public bool SetWidth(double width)
    {
        if (!double.IsFinite(width) || width < Min)
        {
            return false;
        }

        _width = width;

        if (Showing)
        {
            _column.Width = new GridLength(width);
        }

        return true;
    }

    // 열이 편 폭으로 서 있었으면 그 폭(가름대로 끈 것)을 기억해 둔다 — 줄이거나 숨기기 전에.
    private void Capture()
    {
        if (Showing)
        {
            _width = _column.Width.Value;
        }
    }

    private void Apply()
    {
        bool showing = Showing;
        bool strip = !IsHidden && !showing;

        View.IsVisible = !IsHidden;
        _column.MinWidth = showing ? Min : 0;
        _column.Width = new GridLength(IsHidden ? 0 : showing ? _width : StripWidth);
        _splitter.Width = new GridLength(showing ? 4 : 0);
        _strip.IsVisible = strip;
        _body.IsVisible = showing;
    }

    /// <summary>접기 단추(false)나 접힌 띠(true)를 누른 것과 같다(시험 손잡이).</summary>
    public void Click(bool strip) => (strip ? _strip : _fold).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
}
