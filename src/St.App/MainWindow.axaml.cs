using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Layout;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;
using St.Authoring.Settings;

namespace St.App;

/// <summary>
/// 셸 — 위에 도구 모음과 자리 막대(챕터 · 장면 · 에피소드 고르기 · 줄 찾기 · 거르기 — §2.23), 가운데에 머리(종류 필터)와 고른 줄, 그 아래에 고정된 타임라인(§2.18),
/// 오른쪽에 접히는 카탈로그 칸(§2.4 — K7), 아래에 상태(docs/PLAN.md §4.5 · §4.7). 고른 커맨드 · 앵커의 칸은 별도의 속성 창이다(§2.28).
/// 고치는 일은 모두 <see cref="EditSession"/>을 지난다 — 조작(<c>LineEdit</c>) 하나가 되돌리기 한 칸이고, 바로 파일에 쓴다(U1).
/// 맡은 일별 partial: <c>Files</c>(열기 · 되돌리기) · <c>Library</c>(자리 막대 — 고르기 · 찾기 · 넘기기) · <c>Line</c>(스텝 목록 · 고르기) ·
/// <c>Edit</c>(칸 고치기 · 빼기 · 복사) · <c>Add</c>(더하기 · 카드) · <c>Catalog</c>(카탈로그 칸) · <c>Timeline</c>(타임라인) · <c>Keys</c>(단축키) · <c>Link</c>(이야기 잇기) · <c>Play</c>(재생 — 플레이어에서 튼다) · <c>Console</c>(속성 창 · 빠른 추가 — §2.28) · <c>Narrow</c>(좁은 창에서 카탈로그 숨기기).
/// 칸의 모양은 <c>Views/ArgField</c> · <c>Views/FormGrid</c>가 맡는다 — 고치는 칸과 채우는 칸이 같은 것을 쓴다.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>종류 필터에 오르는 연출가의 종류(여섯) — 차례가 단추의 차례다.</summary>
    internal static readonly CommandKind[] DirectorKinds = CommandKinds.All.Where(CommandKinds.IsDirectorKind).ToArray();

    /// <summary>
    /// 더하기와 카탈로그에서 고르는 종류 — 연출가의 여섯 뒤에 세우기(docs/PLAN.md §2.8 M4). 세우기는 무대를 세우는 준비라
    /// 종류 필터 · 줄 목록 · 타임라인에는 오르지 않는다 — 가운데에서는 「세우기 N — 펴기」로 편다.
    /// </summary>
    internal static readonly CommandKind[] AddKinds = [.. DirectorKinds, CommandKind.Setup];

    private readonly string _settingsPath;
    private readonly ToolSettings _settings;
    private readonly TextBlock _counts = new() { FontSize = 11, Foreground = Palette.PickedEdge, Margin = new Thickness(6, 0, 0, 0) };

    private void RefreshCounts()
    {
        List<string> items = [];
        if (PickedCommands.Count > 0)
        {
            items.Add($"선택 {PickedCommands.Count}");
        }
        if (ShownProblems.Count > 0 || ShownChecks.Count > 0)
        {
            items.Add($"문제 {ShownProblems.Count} · 점검 {ShownChecks.Count}");
        }
        _counts.Text = string.Join(" · ", items);
        _counts.Foreground = ShownProblems.Count + ShownChecks.Count > 0 ? Palette.Warning : Palette.PickedEdge;
    }

    private readonly TextBlock _status = new() { FontSize = 11, Foreground = Palette.Dim, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };

    private const double MinWindow = 400;

    // 가운데 칸의 최소 폭 — 가름대를 끌어도 이보다 좁아지지 않는다. 카탈로그 칸의 최소 폭은 그 칸의 것이다.
    private const double CenterMin = 320;

    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("*,4,280") };

    private EditSession? _session;

    /// <summary>열어 둔 대본 — 고칠 때마다 새로 읽은 것이다.</summary>
    private ScriptLibrary? Library => _session?.Library;

    public MainWindow() : this(ToolSettings.DefaultPath())
    {
    }

    private readonly bool _workspace;

    /// <param name="settingsPath">설정 파일 자리 — 테스트가 임시 경로를 준다.</param>
    /// <param name="startPath">켤 때 받은 열 것(명령줄의 경로) — 있으면 마지막에 연 것 대신 이것을 연다(<see cref="OpenStartPath"/>).</param>
    /// <param name="startLine">Story Assets에서 선택한 줄의 ID.</param>
    /// <param name="workspace">런처에서 연 창은 단독 실행의 마지막 대본을 바꾸지 않는다.</param>
    internal MainWindow(string settingsPath, string? startPath = null, string? startLine = null, bool workspace = false)
    {
        _workspace = workspace;
        _settingsPath = settingsPath;
        _settings = ToolSettings.Load(settingsPath);
        Palette.ApplyTheme(_settings.DarkMode);
        InitializeComponent();

        DockPanel shell = new();

        Border top = new() { Background = Palette.TopBar, Padding = new Thickness(8, 6), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Palette.Line, Child = BuildToolbar() };
        DockPanel.SetDock(top, Dock.Top);
        shell.Children.Add(top);

        // 자리 막대 — 챕터 / 장면 / 에피소드 · n/m줄 · ↑↓ · 거르기 · 찾기(§2.23).
        Border location = new() { Padding = new Thickness(8, 5), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Palette.Line, Child = BuildLocationBar() };
        DockPanel.SetDock(location, Dock.Top);
        shell.Children.Add(location);
        shell.Children.Add(BuildUpgradeBar());

        DockPanel.SetDock(_counts, Dock.Right);
        Border bottom = new() { Background = Palette.TopBar, Padding = new Thickness(8, 4), BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Palette.Line, Child = new DockPanel { Children = { _counts, _status } } };
        _status.Bind(ToolTip.TipProperty, _status.GetObservable(TextBlock.TextProperty));
        DockPanel.SetDock(bottom, Dock.Bottom);
        shell.Children.Add(bottom);

        Grid body = _body;
        body.ColumnDefinitions[0].MinWidth = CenterMin;
        Control[] columns =
        [
            BuildLinePanel(),
            new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Background = Avalonia.Media.Brushes.Transparent },
            BuildCatalogPanel(),
        ];

        for (int i = 0; i < columns.Length; i++)
        {
            Grid.SetColumn(columns[i], i);
            body.Children.Add(columns[i]);
        }

        // 몸 위에 좁은 창의 겹친 칸을 얹는다(§2.21 W2).
        shell.Children.Add(BuildBodyHost(body));

        Root.Child = shell;

        AddHandler(KeyDownEvent, OnEarlyKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnEarlyKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        if (startPath is { Length: > 0 })
        {
            OpenStartPath(startPath, startLine);
        }
        else if (_settings.LastPath is { Length: > 0 } last && (File.Exists(last) || Directory.Exists(last)))
        {
            OpenPath(last);
        }
        else
        {
            ResetPickers();
        }

        RestoreLayout();

        // 원래 누른 곳의 클릭도 그대로 처리한다. 커맨드를 누르면 새 대상의 속성이 다시 열린다.
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is Visual source && (source == _inline || _inline.IsVisualAncestorOf(source))) return;
            HideTransientConsole();
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        Deactivated += OnEditorDeactivated;
        Opened += (_, _) => SetConsoleOpen(_consoleWanted);
        Closing += (_, _) =>
        {
            _mainClosing = true;
            StopTimelinePlayback();
            DisconnectLivePreview();
            SaveLayout();
            // Hide()한 속성 창은 소유 창 목록에서 빠져 본창과 함께 닫히지 않는다.
            if (_console is { IsVisible: false } hidden) hidden.Close();
        };

        if (_settings.LoadProblem is { } problem)
        {
            _status.Text = problem;
        }
    }

    // ── 창의 꼴 — 크기와 양쪽 칸의 폭을 이 컴퓨터에 기억해 둔다 ─────────────

    private void RestoreLayout()
    {
        if (_settings.Window is not { } layout)
        {
            return;
        }

        if (layout.Width >= MinWindow && layout.Height >= MinWindow)
        {
            (Width, Height) = (layout.Width, layout.Height);
        }

        SetTimelineHeight(layout.TimelineHeight);
        SetTimelineCollapsed(layout.TimelineCollapsed);
        SetCatalogWidth(layout.Catalog);
        SetCatalogOpen(!layout.CatalogClosed);
        SetCatalogFold(commands: true, layout.CommandsFolded);
        SetCatalogFold(commands: false, layout.CardsFolded);
        ApplyCompact();

        _consolePosition = layout.ConsoleX is { } x && layout.ConsoleY is { } y ? new PixelPoint(x, y) : null;
        if (layout.ConsoleWidth >= 300 && layout.ConsoleHeight >= 200)
        {
            _consoleSize = new Size(layout.ConsoleWidth, layout.ConsoleHeight);
        }

        SetConsoleOpen(_settings.ConsolePinned && !layout.ConsoleClosed);
    }

    /// <summary>창의 꼴을 설정에 남긴다 — 창을 닫을 때.</summary>
    internal void SaveLayout()
    {
        Size size = ClientSize.Width > 0 ? ClientSize : new Size(Width, Height);

        if (_console is { IsVisible: true } console)
        {
            RememberConsole(console);
        }

        _settings.Window = new WindowLayout
        {
            Width = double.IsFinite(size.Width) ? size.Width : 0,
            Height = double.IsFinite(size.Height) ? size.Height : 0,
            // 카탈로그 칸은 픽셀로 선 칸이다 — 가름대를 끌면 이 값이 바뀐다.
            Catalog = CatalogWidth,
            CatalogClosed = !_catalogOpen,
            TimelineCollapsed = TimelineCollapsed,
            TimelineHeight = TimelineHeight,
            CommandsFolded = _foldCommands,
            CardsFolded = _foldCards,
            ConsoleX = _consolePosition?.X,
            ConsoleY = _consolePosition?.Y,
            ConsoleWidth = _consoleSize.Width,
            ConsoleHeight = _consoleSize.Height,
            ConsoleClosed = !_consoleWanted,
        };
        _settings.Save(_settingsPath);
    }

    /// <summary>칸마다 실제로 그려진 폭 — 가운데 · 카탈로그(시험이 본다).</summary>
    internal (double Center, double Catalog) ActualWidths
        => (_body.ColumnDefinitions[0].ActualWidth, _body.ColumnDefinitions[2].ActualWidth);

    /// <summary>가운데와 카탈로그 사이의 가름대 — 시험이 끈다.</summary>
    internal GridSplitter Splitter => _body.Children.OfType<GridSplitter>().Single();

    /// <summary>칸마다의 최소 폭 — 가운데 · 카탈로그(시험이 본다).</summary>
    internal (double Center, double Catalog) MinWidths
        => (_body.ColumnDefinitions[0].MinWidth, _body.ColumnDefinitions[2].MinWidth);

    /// <summary>상태 줄의 글.</summary>
    internal string StatusLine => _status.Text ?? string.Empty;
}
