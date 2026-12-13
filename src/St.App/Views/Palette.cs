using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;

namespace St.App.Views;

/// <summary>화면의 색과 작은 조각 — 종류마다 색 하나. 목록의 점 · 필터의 단추 · 커맨드 줄의 띠가 같은 색을 쓴다.</summary>
internal static class Palette
{
    public static readonly IBrush Panel = Brush.Parse("#1E1F22");
    public static readonly IBrush Raised = Brush.Parse("#2A2C30");
    public static readonly IBrush Line = Brush.Parse("#33888888");
    public static readonly IBrush Dim = Brush.Parse("#9AA0A6");
    public static readonly IBrush Faint = Brush.Parse("#6B7076");
    public static readonly IBrush Warning = Brush.Parse("#E0B15A");
    public static readonly IBrush Edited = Brush.Parse("#6FCF97");
    public static readonly IBrush Picked = Brush.Parse("#334A90D9");

    /// <summary>고른 그림 딱지의 테두리(도감 — N1).</summary>
    public static readonly IBrush PickedEdge = Brush.Parse("#4A90D9");

    /// <summary>덮는 화면 — 그 이름의 꼬리표 · 슬롯 후보의 자리 이름(§2.8 M1). 화면 종류의 색과 같다.</summary>
    public static readonly IBrush Overlay = Brush.Parse("#C58AF9");

    /// <summary>강한 글 — 고른 것의 글과 테두리, 설정 · 잇기 창의 설명 글.</summary>
    public static readonly IBrush Strong = Brushes.White;

    /// <summary>종류의 색 위에 쓰는 글 — 막대 · 고른 박자 딱지의 글.</summary>
    public static readonly IBrush OnColor = Brushes.Black;

    /// <summary>옅은 경고 바탕 — 다시 볼 줄의 머리.</summary>
    public static readonly IBrush WarningSoft = Brush.Parse("#33E0B15A");

    /// <summary>좁은 창의 겹친 칸 뒤의 흐린 바탕(§2.21 W2).</summary>
    /// <summary>타임라인의 바늘(미리 보기 · 타이밍 재생의 지금) — 노란 끝줄과 갈리게 붉다.</summary>
    public static readonly IBrush Playhead = Brush.Parse("#E5484D");

    public static readonly IBrush Scrim = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0));

    // 직접 그리는 면(타임라인 · 모션 커브) — 바탕 · 트랙 · 눈금 · 글. 테마를 바꿀 때 여기서 함께 바꾼다(§2.21 W5).

    /// <summary>그리는 면의 바탕.</summary>
    public static readonly IBrush Canvas = Brush.Parse("#17181B");

    /// <summary>그리는 면의 트랙 · 줄의 바탕.</summary>
    public static readonly IBrush CanvasLane = Brush.Parse("#202226");

    /// <summary>그리는 면의 눈금 · 세로줄.</summary>
    public static readonly IBrush CanvasRule = Brush.Parse("#44888888");

    /// <summary>그리는 면의 글.</summary>
    public static readonly IBrush CanvasInk = Brush.Parse("#C8CCD0");

    public static readonly FontFamily Mono = new("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace");

    /// <summary>종류의 색. 연출가의 종류가 아닌 것(세우기 · 소리 · 시간)은 회색이다.</summary>
    public static IBrush Of(CommandKind kind) => kind switch
    {
        CommandKind.Camera => Brush.Parse("#5AA9E6"),
        CommandKind.Placement => Brush.Parse("#7BC67B"),
        CommandKind.Expression => Brush.Parse("#F07FA8"),
        CommandKind.Acting => Brush.Parse("#F2A65A"),
        CommandKind.Emoji => Brush.Parse("#4FD1C5"),
        CommandKind.Screen => Brush.Parse("#C58AF9"),
        _ => Faint,
    };

    /// <summary>
    /// 슬롯 딱지(§2.8 M1 · M2) — 칸의 이름 · 누구 · 흐린 슬롯 키 · 덮는 화면의 꼬리표. 숨은 슬롯은 "누구"가 흐리고,
    /// 사라진 슬롯을 부르면 경고색이다.
    /// </summary>
    public static Border SlotChip(string label, St.Authoring.Reading.SlotBadge badge)
    {
        StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 5 };

        content.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = badge.Gone ? Warning : Dim, VerticalAlignment = VerticalAlignment.Center });

        if (badge.Who is not null)
        {
            TextBlock who = new() { Text = badge.Who, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

            if (!badge.Visible)
            {
                who.Foreground = Faint;
            }

            content.Children.Add(who);
        }

        content.Children.Add(new TextBlock
        {
            Text = badge.Key,
            FontFamily = Mono,
            FontSize = badge.Who is null ? 12 : 11,
            Foreground = badge.Gone ? Warning : badge.Who is null ? Dim : Faint,
            VerticalAlignment = VerticalAlignment.Center,
        });

        if (badge.Overlay is not null)
        {
            content.Children.Add(new Border
            {
                BorderBrush = badge.Gone ? Warning : Overlay,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = badge.Overlay, FontSize = 11, Foreground = badge.Gone ? Warning : Overlay },
            });
        }

        if (badge.Gone)
        {
            content.Children.Add(new TextBlock { Text = "사라짐", FontSize = 11, Foreground = Warning, VerticalAlignment = VerticalAlignment.Center });
        }

        return new Border
        {
            Background = Raised,
            BorderBrush = badge.Gone ? Warning : null,
            BorderThickness = new Thickness(badge.Gone ? 1 : 0),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
    }

    /// <summary>둥근 딱지 — 값 · 간격 · 앵커 이름.</summary>
    public static Border Chip(string text, IBrush? foreground = null, IBrush? background = null, FontFamily? font = null)
    {
        TextBlock label = new() { Text = text, FontSize = 12 };

        // null을 넣으면 테마의 글자색이 지워진다 — 준 것만 얹는다.
        if (foreground is not null)
        {
            label.Foreground = foreground;
        }

        if (font is not null)
        {
            label.FontFamily = font;
        }

        return new Border
        {
            Background = background ?? Raised,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = label,
        };
    }

    /// <summary>종류의 색 점.</summary>
    public static Border Dot(CommandKind kind, double size = 8)
        => new()
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = Of(kind),
            VerticalAlignment = VerticalAlignment.Center,
        };
}
