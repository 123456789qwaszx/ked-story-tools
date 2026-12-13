using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;

namespace St.App.Views;

/// <summary>화면의 색과 작은 조각 — 종류마다 색 하나. 목록의 점 · 필터의 단추 · 커맨드 줄의 띠가 같은 색을 쓴다.</summary>
internal static class Palette
{
    // 창과 직접 그리는 타임라인이 ClearSky의 같은 리소스를 읽는다.
    private static T Resource<T>(string key) where T : class
        => Application.Current!.Resources.TryGetResource(key, null, out object? value) && value is T item
            ? item : throw new InvalidOperationException($"화면 리소스가 없다 — {key}");

    public static readonly FontFamily UiFont = Resource<FontFamily>("UiFont");
    public static readonly IBrush Panel = Resource<IBrush>("StageSurface");
    public static readonly IBrush Raised = Resource<IBrush>("StageRaised");
    public static readonly IBrush Line = Resource<IBrush>("StageDivider");
    public static readonly IBrush TopBar = Resource<IBrush>("TopBarBackground");
    public static readonly IBrush Dim = Resource<IBrush>("StageDim");
    public static readonly IBrush Faint = Resource<IBrush>("StageFaint");
    public static readonly IBrush Warning = Resource<IBrush>("StageWarning");
    public static readonly IBrush Edited = Resource<IBrush>("StageEdited");
    public static readonly IBrush Picked = Resource<IBrush>("ToggleButtonBackgroundChecked");
    public static readonly IBrush PickedEdge = Resource<IBrush>("ChunkyPrimaryBackground");
    public static readonly IBrush Strong = Resource<IBrush>("ButtonForeground");
    public static readonly IBrush OnAccent = Resource<IBrush>("ChunkyPrimaryForeground");
    public static readonly IBrush WarningSoft = Resource<IBrush>("StageWarningSoft");
    public static readonly IBrush Playhead = Resource<IBrush>("StagePlayhead");
    public static readonly IBrush Scrim = Resource<IBrush>("StageScrim");
    public static readonly IBrush Canvas = Resource<IBrush>("StageCanvas");
    public static readonly IBrush CanvasLane = Resource<IBrush>("StageCanvasLane");
    public static readonly IBrush CanvasRule = Resource<IBrush>("StageCanvasRule");
    public static readonly IBrush CanvasInk = Resource<IBrush>("StageCanvasInk");
    public static readonly IBrush CurrentLine = Resource<IBrush>("StagePaperBlue");

    public static readonly FontFamily Mono = new("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace");

    private static readonly Dictionary<CommandKind, (IBrush Ink, IBrush Fill)> Tracks =
        MainWindow.DirectorKinds.ToDictionary(kind => kind, kind =>
            (Resource<IBrush>($"Stage{kind}"), Resource<IBrush>($"Stage{kind}Fill")));

    public static IBrush Of(CommandKind kind) => Tracks.TryGetValue(kind, out var pair) ? pair.Ink : Faint;
    public static IBrush Fill(CommandKind kind) => Tracks.TryGetValue(kind, out var pair) ? pair.Fill : Raised;
    public static IBrush Overlay => Of(CommandKind.Screen);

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
