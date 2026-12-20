using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Catalog;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 속성 창(§2.31) — 커맨드 선택과 연출 추가에서 잠시 열고 바깥을 누르면 숨긴다.
/// 「고정」은 바깥을 눌러도 남기며 「늘 맨 위」는 다른 앱과의 앞뒤만 바꾼다.
/// F4와 창의 닫기는 입력을 버리지 않고 숨긴다. 창의 키는 본창과 같은 단축키를 쓴다.
/// 「…에 연출 추가」는 이 대본에서 자주 쓴 커맨드와 찾기로 연다 — 고르면 그 커맨드 · 카드의 칸만 서고 「넣기」로 넣는다.
/// </summary>
public partial class MainWindow
{
    // 처음 크기 · 본창 오른쪽 위에서 떨어진 자리.
    private const double ConsoleDefaultWidth = 420;
    private const double ConsoleDefaultHeight = 560;
    private const int ConsoleInset = 24;

    private readonly ScrollViewer _consoleScroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    private Window? _console;

    private bool _consoleWanted;
    // 이전 창의 비활성화 알림이 방금 다시 연 창을 숨기지 않게 한다.
    private int _consoleRevision;

    private void HideTransientConsole()
    {
        if (!_settings.ConsolePinned && ConsoleOpen && !_mainClosing)
        {
            SetConsoleOpen(false);
        }
    }

    // 본창에서 속성 창으로 넘어가는 순간에 닫히지 않게 활성 창이 정해진 뒤 확인한다.
    private void OnEditorDeactivated(object? sender, EventArgs args)
    {
        if (!InlineOpen && ConsoleOpen && !_settings.ConsolePinned)
        {
            int revision = _consoleRevision;
            Dispatcher.UIThread.Post(() =>
            {
                if (revision == _consoleRevision && _console?.IsActive != true && (!IsActive || sender == _console))
                {
                    HideTransientConsole();
                }
            });
        }
    }

    // 기억한 자리 · 크기 — 창을 처음 띄울 때 쓴다. 없으면 처음 자리.
    private PixelPoint? _consolePosition;
    private Size _consoleSize = new(ConsoleDefaultWidth, ConsoleDefaultHeight);

    // 본창이 닫히는 중 — 속성 창의 닫기를 숨기기로 바꾸지 않는다.
    private bool _mainClosing;

    // 타임라인 머리의 「＋ 「손님이」 앞에 연출 추가」.
    private readonly Button _addLink = new() { Classes = { "link" } };

    // 채우던 것이 딸린 줄 — 다른 줄로 가면 버린다. 고친 뒤 다시 읽는 동안(_reloading)은 고른 줄이 잠깐 비어도 그대로 둔다.
    private string? _draftLine;
    private bool _reloading;

    // 빠른 추가의 찾는 말 — 칸을 다시 지어도 남는다. 결과만 다시 채운다(적는 칸의 포커스를 잃지 않게).
    private string _addSearch = string.Empty;
    private StackPanel? _addResults;
    private TextBox? _addSearchBox;

    /// <summary>속성 창이 떠 있는가.</summary>
    internal bool ConsoleOpen => InlineOpen || _console?.IsVisible == true;

    /// <summary>속성 창(시험이 그림을 뽑고 키를 보낸다). 아직 띄운 적이 없으면 null.</summary>
    internal Window? ConsoleWindow => _console;

    /// <summary>속성 창의 제목 — 무엇의 칸인가. 아무것도 고르지 않았으면 「속성」.</summary>
    internal string ConsoleTitle { get; private set; } = "속성";

    /// <summary>속성 창이 비어 있는가 — 아무것도 고르지 않았을 때.</summary>
    internal bool ConsoleEmpty => _inspector.Children.Count == 0;

    /// <summary>「…에 연출 추가」의 글. 줄이 없으면 빈 글.</summary>
    internal string AddLinkText => _addLink.IsVisible ? _addLink.Content as string ?? string.Empty : string.Empty;

    /// <summary>「…에 연출 추가」를 누를 수 있는가 — 읽기만인 줄이면 아니다.</summary>
    internal bool AddLinkEnabled => _addLink.IsVisible && _addLink.IsEnabled;

    // 속성 창을 짓는다 — 한 번. 닫기는 숨기기다(본창이 닫히는 중이 아니면).
    private readonly TextBlock _consoleHeading = new()
    {
        VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold,
        TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0),
    };

    private Window BuildConsole()
    {
        _consoleScroll.Content = _inspector;
        CheckBox pin = new() { Content = "고정", IsChecked = _settings.ConsolePinned };
        ToolTip.SetTip(pin, "바깥을 눌러도 창을 열어 둡니다. F4로 잠시 숨길 수 있습니다.");
        pin.IsCheckedChanged += (_, _) =>
        {
            _settings.ConsolePinned = pin.IsChecked == true;
            _settings.Save(_settingsPath);
        };
        Button hide = new() { Content = "숨기기  F4", Classes = { "small" } };
        hide.Click += (_, _) => SetConsoleOpen(false);
        Button dock = new() { Content = "본문에", Classes = { "small" } };
        dock.Click += (_, _) => DockFields(true);
        DockPanel.SetDock(dock, Dock.Right);
        DockPanel.SetDock(hide, Dock.Right);
        DockPanel.SetDock(pin, Dock.Left);
        _consoleHeading.Text = ConsoleTitle;
        Border bar = new()
        {
            Padding = new Thickness(12, 4), Background = Palette.TopBar,
            BorderBrush = Palette.Line, BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new DockPanel { Children = { hide, dock, pin, _consoleHeading } },
        };
        DockPanel.SetDock(bar, Dock.Top);

        Window console = new()
        {
            Title = ConsoleTitle,
            Width = _consoleSize.Width,
            Height = _consoleSize.Height,
            MinWidth = 300,
            MinHeight = 200,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = _settings.ConsoleOnTop,
            Background = Palette.Panel,
            Content = new DockPanel { Children = { bar, _consoleScroll } },
        };

        console.Deactivated += OnEditorDeactivated;

        // 사람이 닫으면 숨긴다. 본창 · 앱이 닫히는 길이면 그대로 닫힌다 — 막으면 본창의 닫기까지 막힌다.
        console.Closing += (_, e) =>
        {
            if (!_mainClosing && e.CloseReason is not (WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown))
            {
                e.Cancel = true;
                SetConsoleOpen(false);
            }
        };

        // 창의 키는 본창의 표를 그대로 듣는다(§2.28 C6) — 먼저 듣는 키(Space · R)도 같은 길로.
        console.KeyDown += (_, e) => HandleKey(e);
        console.AddHandler(KeyDownEvent, OnEarlyKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        console.AddHandler(KeyUpEvent, OnEarlyKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        return console;
    }

    /// <summary>
    /// 속성 창을 띄우거나 숨긴다. 숨겨도 고른 것 · 채우던 것은 그대로다.
    /// 본창이 아직 뜨지 않았으면 뜰 때 띄운다.
    /// </summary>
    internal void SetConsoleOpen(bool open, bool activate = false)
    {
        _consoleRevision++;
        _consoleWanted = open;

        if (!IsVisible)
        {
            return;
        }

        if (!open)
        {
            ShowInline(false);
            if (_console is { IsVisible: true } shown)
            {
                RememberConsole(shown);
                shown.Hide();
            }

            return;
        }

        if (InlineOpen || (_console?.IsVisible != true &&
            (_preferInline ?? (Bounds.Width <= 520 && !_settings.ConsolePinned))))
        {
            ShowInline(true);
            return;
        }

        _console ??= BuildConsole();

        if (!_console.IsVisible)
        {
            PlaceConsole(_console);
            _console.Show(this);
        }

        if (activate)
        {
            _console.Activate();
        }
    }

    // 좁은 본창을 가리지 않도록 화면 안의 빈 쪽부터 쓴다. 사람이 옮긴 자리가 있으면 우선한다.
    private void PlaceConsole(Window console)
    {
        console.Width = _consoleSize.Width;
        console.Height = _consoleSize.Height;

        PixelPoint? remembered = _consolePosition is { } at && Screens.ScreenFromPoint(at) is not null ? at : null;
        double scale = RenderScaling > 0 ? RenderScaling : 1;
        int width = (int)Math.Ceiling(_consoleSize.Width * scale);
        int height = (int)Math.Ceiling((_consoleSize.Height + 40) * scale);
        int x = Position.X + (int)((Bounds.Width - _consoleSize.Width - ConsoleInset) * scale);
        int y = Position.Y + (int)(ConsoleInset * 4 * scale);
        if (Screens.ScreenFromWindow(this) is { } screen)
        {
            PixelRect area = screen.WorkingArea;
            int right = Position.X + (int)(Bounds.Width * scale) + 12;
            int left = Position.X - width - 12;
            x = right + width <= area.Right ? right : left >= area.X ? left : x;
            x = Math.Clamp(x, area.X, Math.Max(area.X, area.Right - width));
            y = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - height));
        }
        console.Position = remembered ?? new PixelPoint(x, y);
    }

    private void RememberConsole(Window console)
    {
        _consolePosition = console.Position;

        if (console.Bounds.Width > 0 && console.Bounds.Height > 0)
        {
            _consoleSize = console.Bounds.Size;
        }
    }

    /// <summary>속성 창을 늘 맨 위에 두는가(아니면 이 툴 창보다만 위) — 설정에 남는다. 설정 창의 칸을 누른 것과 같다.</summary>
    internal void SetConsoleOnTop(bool onTop)
    {
        _settings.ConsoleOnTop = onTop;
        _settings.Save(_settingsPath);

        if (_console is not null)
        {
            _console.Topmost = onTop;
        }
    }

    /// <summary>속성 창이 늘 맨 위인가.</summary>
    internal bool ConsoleOnTop => _console?.Topmost ?? _settings.ConsoleOnTop;

    // F4 — 속성 창을 띄우고 숨긴다.
    private bool ToggleConsole()
    {
        SetConsoleOpen(!ConsoleOpen);
        return true;
    }

    // Esc — 좁은 창의 겹친 칸 → 채우던 더하기 · 바꾸기 → 바늘 → 고른 것(§2.28 C8). 고정하지 않은 창도 닫는다.
    private bool CloseOrRelease()
    {
        if (CloseDrawer())
        {
            return true;
        }

        bool hidden = ConsoleOpen && !_settings.ConsolePinned;
        HideTransientConsole();
        if (_replaceWith is not null)
        {
            CancelReplace();
            return true;
        }

        if (HasDraft)
        {
            DiscardDraft();
            RefreshInspector();
            RefreshConsoleTitle();
            return true;
        }

        // 바늘(미리 보기 · 타이밍 재생)을 걷는다.
        if (TimelinePlayhead is not null)
        {
            StopTimelinePlayback();
            ShowPlayhead(null);
            return true;
        }

        return ReleasePicks() || hidden;
    }

    // 채우던 더하기 · 카드 바꾸기가 있는가 — 고른 것(새 낱말 · 커맨드 · 카드)이나 찾는 말. 앵커만 고른 것은 채우던 것이 아니다.
    private bool HasDraft => _wordDraft is not null || _addChoice is not null || _replacingCard is not null || _addSearch.Length > 0;

    // 채우던 더하기 · 바꾸기를 버린다 — 줄을 바꾸거나 Esc. 이미 쓴 고침은 건드리지 않는다.
    private void DiscardDraft()
    {
        _wordDraft = null;
        _pendingFields.Clear();
        _addChoice = null;
        _addPart = 0;
        _addFor = null;
        _addSearch = string.Empty;
        _replacingCard = null;
        Pending.Clear();
        PendingGaps.Clear();
    }

    private void RefreshConsoleTitle()
    {
        LineOutline? outline = ShownOutline;
        OutlineCommand? command = PickedCommand is { } address ? outline?.Steps.SelectMany(s => s.Commands).FirstOrDefault(c => c.Address == address) : null;
        OutlineStep? step = PickedAnchor is { } anchor ? outline?.Steps.FirstOrDefault(s => s.Anchor == anchor) : null;

        ConsoleTitle = _picked.Count > 1 ? $"커맨드 {_picked.Count}개"
            : command is not null ? CommandTitle(command)
            : PickedWord is { } word ? $"「{word}」 앞"
            : step is not null ? WhereOf(step)
            : "속성";
        RefreshAnchorHint();

        if (_console is not null)
        {
            _consoleHeading.Text = ConsoleTitle;
            _console.Title = ConsoleTitle;
        }
    }

    // 「「손님이」 앞」 · 「대사 시작」 — 앵커가 글의 어디인가. 박자는 그 낱말(§2.24)로 부른다.
    private string WhereOf(OutlineStep step) => step.Kind switch
    {
        LineAnchorKind.Pre => "대사창이 열리기 전",
        LineAnchorKind.Start => "대사 시작",
        LineAnchorKind.Text when AnchorWord(step.Anchor) is { } word && word != "글 끝" => $"「{word}」 앞",
        LineAnchorKind.Text => "글 끝",
        _ => "대사 끝",
    };

    // 「…에 연출 추가」가 드러낼 자리 — 고른 낱말이 있으면 그 낱말, 아니면 더할 앵커. 없으면 null.
    private string? AddLinkTarget()
        => PickedWord is { } word ? $"「{word}」 앞" : AddTarget() is { } step ? WhereOf(step) : null;

    // 타임라인 머리의 추가 링크 — 지금의 앵커(없으면 start)를 글로 드러낸다. 읽기만인 줄이면 누르지 못하고 까닭이 툴팁에.
    private void RefreshAddLink()
    {
        if (ShownOutline is not { } outline || AddLinkTarget() is not { } where)
        {
            _addLink.IsVisible = false;
            return;
        }

        _addLink.IsVisible = true;
        _addLink.Content = $"＋ {where}에 연출 추가";
        _addLink.IsEnabled = outline.Editable;
        ToolTip.SetTip(_addLink, outline.Editable
            ? $"{where}에 커맨드 · 카드를 더한다 — 자주 쓴 것과 찾기에서 고르면 그 칸만 선다"
            : $"읽기만 — {DirectorText.Clean(outline.ReadOnlyReason)}");
    }

    // 더할 앵커 — 지금의 앵커(고른 커맨드의 앵커, 없으면 고른 앵커), 없으면 start, 그것도 없으면 첫 앵커.
    private OutlineStep? AddTarget()
        => ShownOutline is not { } outline ? null
            : outline.Steps.FirstOrDefault(s => s.Anchor == CurrentAnchor)
              ?? outline.Steps.FirstOrDefault(s => s.Anchor == LineBeatSchedule.StartBeat)
              ?? outline.Steps.FirstOrDefault();

    /// <summary>
    /// 「…에 연출 추가」를 누른 것과 같다 — 그 앵커(없으면 지금의 앵커)를 고르고 속성 창에 더하기를 연다.
    /// 읽기만인 줄이면 열지 않고 false — 까닭은 칸에 보인다.
    /// </summary>
    internal bool OpenAdd(string? anchor = null)
    {
        // 바깥을 눌러 숨긴 뒤 같은 추가 링크를 누르면 작성 중이던 칸으로 돌아간다.
        if (anchor is null && !ConsoleOpen && HasDraft && !ConsoleEmpty && PickedCommand is null)
        {
            SetConsoleOpen(true, activate: true);
            return true;
        }
        return StartAdd(null, anchor);
    }

    // 링크, 빠른 추가, 카탈로그가 같은 자리를 쓴다. 박자가 없는 낱말을 start로 바꾸지 않는다.
    private bool StartAdd(CatalogEntry? entry, string? anchor = null)
    {
        if (ShownOutline is not { } outline || SelectedLine is not { } line || _session is null)
        {
            return false;
        }

        if (!outline.Editable)
        {
            _editMessage = $"더하지 못한다 — 읽기만인 줄이다: {DirectorText.Clean(outline.ReadOnlyReason)}";
            RefreshInspector();
            return false;
        }

        int? word = anchor is null ? _pickedWord : null;
        var draft = word is { } i ? _session.PrepareBeat(line, ShownWords[i].Position) : null;
        if (word is not null && draft is null)
        {
            _status.Text = "이 낱말 앞에 새 박자를 놓을 수 없다 — 줄 ID와 남은 박자 이름을 확인한다";
            return false;
        }

        string? target = anchor ?? AddTarget()?.Anchor;
        if (draft is null && !outline.Steps.Any(s => s.Anchor == target))
        {
            return false;
        }

        DiscardDraft();
        _wordDraft = draft;
        _editMessage = null;
        if (entry is not null)
        {
            _addKind = entry.Kind;
            _addFromCards = entry.IsCard;
            _addChoice = entry.Id;
        }

        if (draft is not null)
        {
            RefreshInspector();
        }
        else
        {
            PickStep(target!);
        }

        // 넣으려고 누른 것 — 닫힌 창을 연다. 「…에 연출 추가」는 쳐 넣으려고 누른 것이라 창을 앞으로 내고 찾기 칸에 들어간다(§2.28 C4 · C7).
        RefreshConsoleTitle();
        SetConsoleOpen(true, activate: entry is null);
        if (entry is null)
        {
            _addSearchBox?.Focus();
        }

        return true;
    }

    /// <summary>
    /// 빠른 추가 · 찾기에서 그 항목(커맨드 이름 · 카드 ID)을 고른 것과 같다 — 카탈로그 칸의 찾는 말 · 종류와 상관없이 찾는다.
    /// 없거나 · 줄이 없거나 · 읽기만이면 false.
    /// </summary>
    internal bool QuickAdd(string id)
    {
        if (ShownOutline is not { Editable: true } || FindEntry(id) is not { } entry)
        {
            return false;
        }

        return StartAdd(entry);
    }

    // 모든 종류의 어휘와 카드에서 그 ID를 찾는다(명세 표 · 카탈로그 — 화면의 칸이 보이는 것과 상관없이).
    private CatalogEntry? FindEntry(string id)
        => AddKinds.SelectMany(k => CatalogIndex.Commands(Specs, k).Concat(CatalogIndex.Cards(_catalog, k))).FirstOrDefault(e => e.Id == id);

    /// <summary>
    /// 빠른 추가에 서는 것 — 이 대본 파일에서 자주 쓴 커맨드(많이 쓴 차례, 여섯까지). 쓴 것이 모자라면 표정 · 포즈 · 모션 · 이모지 · 자리로 채운다.
    /// </summary>
    internal IReadOnlyList<CatalogEntry> QuickEntries()
    {
        if (SelectedLine is not { } line)
        {
            return [];
        }

        Dictionary<string, CatalogEntry> addable = AddKinds.SelectMany(k => CatalogIndex.Commands(Specs, k)).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
        IEnumerable<string> used = line.File.Read.Lines
            .SelectMany(l => l.Steps.SelectMany(s => s.Commands))
            .Where(c => c.Spec is { Kind: not CommandKind.Time and not CommandKind.Sound })
            .GroupBy(c => c.Name)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key);
        string[] fallback = ["face", "pose", "motion", "emoji", "left", "right"];

        return [.. used.Concat(fallback).Distinct().Where(addable.ContainsKey).Take(6).Select(id => addable[id])];
    }

    /// <summary>빠른 추가의 찾기에 적는다 — 사람이 적은 것과 같다. 결과가 그 차례로 선다.</summary>
    internal IReadOnlyList<CatalogEntry> SearchAdd(string text)
    {
        _addSearch = text;
        FillAddResults();
        return AddResults;
    }

    /// <summary>빠른 추가의 찾기 결과 — 모든 종류의 커맨드가 먼저, 카드가 뒤. 찾는 말이 없으면 빈 것.</summary>
    internal IReadOnlyList<CatalogEntry> AddResults
        => string.IsNullOrWhiteSpace(_addSearch) ? [] : CatalogIndex.Find(Specs, _catalog, _addKind, AddKinds, _addSearch);

    // 더하기의 첫 화면 — 고른 것이 없을 때: 자주 쓴 것 · 찾기 · (접힌) 종류에서 고르기.
    private void BuildQuickAdd(int build)
    {
        WrapPanel quick = new() { Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 6 };

        foreach (CatalogEntry entry in QuickEntries())
        {
            quick.Children.Add(EntryButton(entry, build));
        }

        _inspector.Children.Add(FormGrid.Hint("자주 쓴 것", Palette.Faint));
        _inspector.Children.Add(quick);

        TextBox search = new() { Text = _addSearch, PlaceholderText = _catalog is null ? "커맨드 찾기 — 이름 · 설명" : "커맨드 · 카드 찾기 — 이름 · 설명 · ID", FontSize = 12 };
        search.TextChanged += (_, _) =>
        {
            if (build == _inspectorBuild)
            {
                _addSearch = search.Text ?? string.Empty;
                FillAddResults();
            }
        };
        _addSearchBox = search;
        _addResults = new StackPanel { Spacing = 2 };
        _inspector.Children.Add(search);
        _inspector.Children.Add(_addResults);
        FillAddResults();
    }

    private void FillAddResults()
    {
        if (_addResults is not { } results)
        {
            return;
        }

        results.Children.Clear();
        int build = _inspectorBuild;
        IReadOnlyList<CatalogEntry> found = AddResults;

        foreach (CatalogEntry entry in found.Take(12))
        {
            Border row = new()
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 3),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        Palette.Dot(entry.Kind, 7),
                        new TextBlock { Text = entry.IsCard ? $"카드 {entry.Id}" : entry.Id, FontFamily = Palette.Mono, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = entry.IsCard ? entry.Name : entry.Summary, FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            row.PointerPressed += (_, _) =>
            {
                if (build == _inspectorBuild)
                {
                    StartAdd(entry, PickedAnchor);
                }
            };
            results.Children.Add(row);
        }

        if (!string.IsNullOrWhiteSpace(_addSearch) && found.Count == 0)
        {
            results.Children.Add(FormGrid.Hint("찾은 것이 없다", Palette.Faint));
        }
        else if (found.Count > 12)
        {
            results.Children.Add(FormGrid.Hint($"… {found.Count - 12}개 더 — 낱말을 더 적는다", Palette.Faint));
        }
    }

    private Button EntryButton(CatalogEntry entry, int build)
    {
        Button button = new()
        {
            Classes = { "compact" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children = { Palette.Dot(entry.Kind), new TextBlock { Text = entry.Id, FontFamily = Palette.Mono, FontSize = 12 } },
            },
        };
        ToolTip.SetTip(button, $"{CommandKinds.Label(entry.Kind)} — {entry.Summary}");
        button.Click += (_, _) =>
        {
            if (build == _inspectorBuild)
            {
                StartAdd(entry, PickedAnchor);
            }
        };
        return button;
    }
}
