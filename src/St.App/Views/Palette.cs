using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Ked.Presentation.Core;

namespace St.App.Views;

/// <summary>화면의 색과 작은 조각 — 종류마다 색 하나. 목록의 점 · 필터의 단추 · 커맨드 줄의 띠가 같은 색을 쓴다.</summary>
internal static class Palette
{
    private static readonly Dictionary<string, SolidColorBrush> ThemeBrushes = new();
#if K05_MODULE
    // 호스트의 테마와 독립적으로 도구의 기존 트랙 색을 쓴다.
    private static readonly ResourceDictionary Tokens = (ResourceDictionary)Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(
        new Uri("avares://St.App/Themes/Dark/Tokens.axaml"));
    private static T Resource<T>(string key) where T : class
        => Tokens.TryGetValue(key, out object? value) && value is T item
            ? item : throw new InvalidOperationException($"타임라인 리소스가 없다 — {key}");
#else
    private static T Resource<T>(string key) where T : class
        => Application.Current!.Resources.TryGetResource(key, Application.Current.ActualThemeVariant, out object? value) && value is T item
            ? item : throw new InvalidOperationException($"화면 리소스가 없다 — {key}");

#endif
    // 코드로 만든 칸과 직접 그리는 트랙은 브러시를 계속 들고 있다.
    // 같은 브러시의 색만 바꿔 속성 창에서 입력 중인 값과 포커스를 보존한다.
    private static IBrush ThemeBrush(string key)
    {
        SolidColorBrush brush = new(Resource<ISolidColorBrush>(key).Color);
        ThemeBrushes.Add(key, brush);
        return brush;
    }

    public static void ApplyTheme(bool dark)
    {
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        foreach ((string key, SolidColorBrush brush) in ThemeBrushes)
        {
            brush.Color = Resource<ISolidColorBrush>(key).Color;
        }
    }

#if K05_MODULE
    public static readonly FontFamily UiFont = new("avares://St.App/Themes/ClearSky/Fonts#Pretendard");
#else
    public static readonly FontFamily UiFont = Resource<FontFamily>("UiFont");
#endif
    public static readonly IBrush Panel = ThemeBrush("StageSurface");
    public static readonly IBrush Raised = ThemeBrush("StageRaised");
    public static readonly IBrush Line = ThemeBrush("StageDivider");
    public static readonly IBrush TopBar = ThemeBrush("TopBarBackground");
    public static readonly IBrush Dim = ThemeBrush("StageDim");
    public static readonly IBrush Faint = ThemeBrush("StageFaint");
    public static readonly IBrush Warning = ThemeBrush("StageWarning");
    public static readonly IBrush Edited = ThemeBrush("StageEdited");
    public static readonly IBrush Picked = ThemeBrush("ToggleButtonBackgroundChecked");
    public static readonly IBrush PickedEdge = ThemeBrush("ChunkyPrimaryBackground");
    public static readonly IBrush Strong = ThemeBrush("ButtonForeground");
    public static readonly IBrush OnAccent = ThemeBrush("ChunkyPrimaryForeground");
    public static readonly IBrush WarningSoft = ThemeBrush("StageWarningSoft");
    public static readonly IBrush Playhead = ThemeBrush("StagePlayhead");
    public static readonly IBrush Scrim = ThemeBrush("StageScrim");
    public static readonly IBrush Canvas = ThemeBrush("StageCanvas");
    public static readonly IBrush CanvasLane = ThemeBrush("StageCanvasLane");
    public static readonly IBrush CanvasRule = ThemeBrush("StageCanvasRule");
    public static readonly IBrush CanvasInk = ThemeBrush("StageCanvasInk");
    public static readonly IBrush CurrentLine = ThemeBrush("StagePaperBlue");

    public static readonly FontFamily Mono = new("Cascadia Mono,Consolas,Menlo,DejaVu Sans Mono,monospace");

    private static readonly Dictionary<CommandKind, (IBrush Ink, IBrush Fill)> Tracks =
        MainWindow.DirectorKinds.ToDictionary(kind => kind, kind =>
            (ThemeBrush($"Stage{kind}"), ThemeBrush($"Stage{kind}Fill")));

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
