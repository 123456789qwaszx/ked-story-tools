using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

public partial class MainWindow
{
    private const int ExcerptLength = 34;

    private readonly ComboBox _chapters = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _scenes = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _episodes = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _search = new() { PlaceholderText = "줄 찾기 — 대사 글 · 화자 · LineId" };
    private readonly Dictionary<SearchScope, ToggleButton> _scopeButtons = [];
    private readonly List<Control> _chapterRow = [];
    private readonly List<Control> _sceneRows = [];
    private SearchScope _scope;

    // 줄 목록 칸 — 접히는 옆 칸(§2.17 L3). 접으면 왼쪽에 좁은 띠(› 목록)가 남는다.
    private const double LibraryMin = 240;
    private SidePanel? _libraryPanel;

    private readonly Dictionary<CommandKind, ToggleButton> _kindButtons = [];
    private readonly CheckBox _onlyWithKind = new() { Content = "고른 종류가 있는 줄만", FontSize = 12 };

    // 종류 단추(여섯)의 자리 — 가운데 머리의 자리 글 뒤. 좁으면 다음 줄로 넘긴다.
    private readonly WrapPanel _kindBar = new() { Orientation = Orientation.Horizontal, ItemSpacing = 4, LineSpacing = 4 };
    private readonly ListBox _lines = new();
    private readonly TextBlock _listCount = new() { FontSize = 11, Foreground = Palette.Dim };

    private bool _refreshing;

    // 접어 둔 머리 — 에피소드는 Id, 장면 · 챕터는 SceneKey · ChapterKey. 머리만 보인다.
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);

    private static readonly (SearchScope Scope, string Label)[] ScopeLabels =
    [
        (SearchScope.Scene, "장면"),
        (SearchScope.Chapter, "챕터"),
        (SearchScope.All, "전체"),
    ];

    // 마지막으로 고른 줄 — 에피소드의 머리를 눌러 접고 펼 때 고른 줄을 돌려놓는다.
    private LibraryLine? _currentLine;

    /// <summary>목록의 에피소드 머리 — 그 아래에 그 에피소드의 줄이 선다.</summary>
    private sealed record EpisodeHeader(StoryEpisode Episode, int Total, bool Collapsed);

    /// <summary>목록의 장면 머리 — 범위가 장면이 아닐 때(§2.17 L2).</summary>
    private sealed record SceneHeader(SceneHits Hits, bool Collapsed);

    /// <summary>목록의 챕터 머리 — 범위가 전체일 때.</summary>
    private sealed record ChapterHeader(StoryChapter Chapter, int Shown, bool Collapsed);

    private static string SceneKey(StoryChapter chapter, StoryScene scene) => $"scene:{chapter.Id}/{scene.Id}";

    private static string ChapterKey(StoryChapter chapter) => $"chapter:{chapter.Id}";

    /// <summary>찾는 범위 — 장면 · 챕터 · 전체(§2.17 L2).</summary>
    internal SearchScope Scope => _scope;

    /// <summary>종류 필터에서 켜진 종류. 처음에는 모두 켜져 있다.</summary>
    internal IReadOnlySet<CommandKind> Kinds
        => _kindButtons.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToHashSet();

    /// <summary>고른 챕터. 대본을 열지 않았으면 null.</summary>
    internal StoryChapter? Chapter
        => Library is not null && _chapters.SelectedIndex >= 0 && _chapters.SelectedIndex < Library.Chapters.Count
            ? Library.Chapters[_chapters.SelectedIndex]
            : null;

    /// <summary>고른 장면 — 그 장면의 에피소드가 한 번에 목록에 선다.</summary>
    internal StoryScene? Scene
        => Chapter is { } chapter && _scenes.SelectedIndex >= 0 && _scenes.SelectedIndex < chapter.Scenes.Count
            ? chapter.Scenes[_scenes.SelectedIndex]
            : null;

    /// <summary>하나만 골라 보는 에피소드. "전체"면 null.</summary>
    internal StoryEpisode? Episode
        => Scene is { } scene && _episodes.SelectedIndex >= 1 && _episodes.SelectedIndex <= scene.Episodes.Count
            ? scene.Episodes[_episodes.SelectedIndex - 1]
            : null;

    /// <summary>목록에 선 장면마다의 찾은 것 — 찾기와 필터를 지난 줄만 든 채로.</summary>
    internal IReadOnlyList<SceneHits> ListedScenes { get; private set; } = [];

    /// <summary>목록에 선 에피소드 — 찾기와 필터를 지난 줄만 든 채로.</summary>
    internal IReadOnlyList<StoryEpisode> ListedEpisodes => [.. ListedScenes.SelectMany(h => h.Episodes)];

    /// <summary>목록에 보이는 줄 — 에피소드의 차례대로.</summary>
    internal IReadOnlyList<LibraryLine> ListedLines => ListedEpisodes.SelectMany(e => e.Lines).ToList();

    private Control BuildLibraryPanel()
    {
        _chapters.SelectionChanged += (_, _) => OnChapterPicked();
        _scenes.SelectionChanged += (_, _) => OnScenePicked();
        _episodes.SelectionChanged += (_, _) => RefreshLibrary();
        _search.TextChanged += (_, _) => RefreshLibrary();
        _onlyWithKind.IsCheckedChanged += (_, _) => RefreshLibrary();
        _lines.SelectionChanged += (_, _) =>
        {
            if (_refreshing)
            {
                return;
            }

            // 머리는 고르는 줄이 아니다 — 누르면 접고 편다.
            switch (_lines.SelectedItem)
            {
                case EpisodeHeader header:
                    ToggleEpisode(header.Episode.Id);
                    return;
                case SceneHeader header:
                    ToggleHeader(SceneKey(header.Hits.Chapter, header.Hits.Scene));
                    return;
                case ChapterHeader header:
                    ToggleHeader(ChapterKey(header.Chapter));
                    return;
            }

            _currentLine = _lines.SelectedItem as LibraryLine;
            ShowSelectedLine();

            // 좁은 창의 겹친 칸에서 줄을 골랐다 — 닫고 가운데를 보인다. 고르는 중의 목록을 떼지 않게 한 박자 뒤에.
            if (_drawerKind == DrawerKind.Library && _currentLine is not null)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => CloseDrawer());
            }
        };

        // 목록을 갈아 끼우는 사이에 틀이 빈 항목으로 불릴 수 있다.
        _lines.ItemTemplate = new FuncDataTemplate<object>(
            (item, _) => item switch
            {
                EpisodeHeader header => BuildEpisodeRow(header),
                SceneHeader header => BuildSceneRow(header),
                ChapterHeader header => BuildChapterRow(header),
                LibraryLine line => BuildLineRow(line, _session?.IsEdited(line) == true),
                _ => new Control(),
            },
            supportsRecycling: false);

        // 종류 단추는 가운데 머리에 선다(§2.17 L4) — 줄 보기 · 타임라인을 정하는 스위치라 목록 칸을 접어도 보여야 한다.
        foreach (CommandKind kind in DirectorKinds)
        {
            ToggleButton button = new()
            {
                IsChecked = true,
                Padding = new Thickness(8, 3),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 5,
                    Children = { Palette.Dot(kind), new TextBlock { Text = CommandKinds.Label(kind), FontSize = 12 } },
                },
            };

            button.IsCheckedChanged += (_, _) =>
            {
                RefreshLibrary();
                ShowSelectedLine();
            };

            _kindButtons.Add(kind, button);
            _kindBar.Children.Add(button);
        }

        // 찾는 범위 — 하나만 켜진다. 범위마다 고르는 칸이 준다(장면: 챕터 · 장면 · 에피소드 / 챕터: 챕터 / 전체: 없음).
        StackPanel scopes = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 0, 4) };
        _scope = _settings.ListScope;

        foreach ((SearchScope scope, string label) in ScopeLabels)
        {
            ToggleButton button = new() { IsChecked = scope == _scope, Padding = new Thickness(10, 3), Content = new TextBlock { Text = label, FontSize = 12 } };
            button.Click += (_, _) => SetScope(scope);
            _scopeButtons.Add(scope, button);
            scopes.Children.Add(button);
        }

        ToolTip.SetTip(scopes, "찾는 범위 — 고른 장면 하나 · 고른 챕터의 모든 장면 · 대본 전체. 찾는 말을 비우면 그 범위가 모두 펼쳐진다");

        Grid pickers = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto") };
        AddPicker(pickers, 0, "범위", scopes);
        _chapterRow.AddRange(AddPicker(pickers, 1, "챕터", _chapters));
        _sceneRows.AddRange(AddPicker(pickers, 2, "장면", _scenes));
        _sceneRows.AddRange(AddPicker(pickers, 3, "에피소드", _episodes));
        RefreshPickerRows();

        StackPanel head = new()
        {
            Spacing = 6,
            Margin = new Thickness(8, 8, 8, 4),
            Children = { pickers, _search, _onlyWithKind, BuildCheckFilter() },
        };

        // 연출 층을 열었을 때만 서는 "할 일" 필터와 덮어쓰기(K8 I4).
        head.Children.AddRange(BuildTodoControls());
        head.Children.Add(_listCount);
        DockPanel.SetDock(head, Dock.Top);

        _libraryPanel = new SidePanel(_body.ColumnDefinitions[0], _body.ColumnDefinitions[1], LibraryMin, "목록", onRight: false, "F3", new DockPanel { Children = { head, _lines } })
        {
            // 좁은 창에서는 띠 · 접기가 겹친 칸을 여닫는다(§2.21 W2).
            OpenDrawer = () => OpenLibraryDrawer(),
            CloseDrawer = () => CloseDrawer(),
        };
        return _libraryPanel.View;
    }

    /// <summary>접힌 띠가 서 있는가.</summary>
    internal bool LibraryStripShown => _libraryPanel!.StripShown;

    /// <summary>칸 머리의 접기(‹) · 접힌 띠를 누른 것과 같다(시험 손잡이).</summary>
    internal void ClickLibraryFold(bool strip) => _libraryPanel!.Click(strip);

    /// <summary>줄 목록 칸이 펴져 있는가.</summary>
    internal bool LibraryOpen => _libraryPanel!.IsOpen;

    /// <summary>줄 목록 칸의 폭 — 접어 두었으면 편 때의 폭.</summary>
    internal double LibraryWidth => _libraryPanel!.Width;

    /// <summary>줄 목록 칸을 펴거나 접는다(§2.17 L3 — F3 · 칸 머리의 ‹ · 접힌 띠). 접으면 좁은 띠가 남는다. 접어도 고른 줄과 Space · R은 그대로다.</summary>
    internal void SetLibraryOpen(bool open)
    {
        _libraryPanel!.SetOpen(open);
        ApplyCompact();
    }

    // F3 — 좁은 창이면 겹친 칸을 여닫고, 아니면 칸을 펴고 접는다.
    private bool ToggleLibrary()
    {
        if (_libraryPanel!.Compact)
        {
            if (_drawerKind == DrawerKind.Library)
            {
                CloseDrawer();
            }
            else
            {
                OpenLibraryDrawer();
            }

            return true;
        }

        SetLibraryOpen(!LibraryOpen);
        return true;
    }

    // Ctrl+F — 접혀 있으면 펴고 찾기 칸에 들어간다. 적어 둔 말은 모두 골라 바로 새로 적을 수 있게.
    private bool FocusSearch()
    {
        // 좁은 창이면 겹친 칸으로 — 칸을 펴 두기로 바꾸지 않는다.
        if (!OpenLibraryDrawer())
        {
            SetLibraryOpen(true);
        }

        _search.SelectAll();
        return _search.Focus();
    }

    private static Control[] AddPicker(Grid grid, int row, string label, Control picker)
    {
        TextBlock caption = new()
        {
            Text = label,
            FontSize = 12,
            Foreground = Palette.Dim,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
        picker.Margin = new Thickness(0, 0, 0, 4);

        Grid.SetRow(caption, row);
        Grid.SetRow(picker, row);
        Grid.SetColumn(picker, 1);
        grid.Children.Add(caption);
        grid.Children.Add(picker);
        return [caption, picker];
    }

    private void RefreshPickerRows()
    {
        _chapterRow.ForEach(c => c.IsVisible = _scope != SearchScope.All);
        _sceneRows.ForEach(c => c.IsVisible = _scope == SearchScope.Scene);
    }

    /// <summary>
    /// 찾는 범위를 바꾼다 — 설정에 남는다. 고른 줄이 있으면 그 줄은 그대로 고른 채다(새 범위의 고르는 칸을 그 줄의 자리로 옮긴다).
    /// 범위 단추를 누른 것과 같다.
    /// </summary>
    internal void SetScope(SearchScope scope)
    {
        StoryPlace? place = CurrentPlace;
        _scope = scope;

        foreach ((SearchScope each, ToggleButton button) in _scopeButtons)
        {
            button.IsChecked = each == scope;
        }

        RefreshPickerRows();

        if (_settings.ListScope != scope)
        {
            _settings.ListScope = scope;
            _settings.Save(_settingsPath);
        }

        if (place is not null && scope != SearchScope.All && Chapter?.Id != place.Chapter.Id)
        {
            SelectChapter(place.Chapter.Id);
        }

        if (place is not null && scope == SearchScope.Scene)
        {
            if (Scene?.Id != place.Scene.Id)
            {
                SelectScene(place.Scene.Id);
            }

            if (Episode is not null && Episode.Id != place.Episode.Id)
            {
                SelectEpisode(null);
            }
        }

        RefreshLibrary();

        if (place is not null)
        {
            Reveal(place.Line);
        }
    }

    /// <summary>대본을 새로 열었다 — 챕터의 목록을 채우고 첫 챕터 · 첫 장면을 고른다.</summary>
    private void ResetPickers()
    {
        _refreshing = true;

        try
        {
            _chapters.ItemsSource = Library?.Chapters.Select(c => $"{c.Name}  ·  장면 {c.Scenes.Count}").ToList() ?? [];
            _chapters.SelectedIndex = Library is { Chapters.Count: > 0 } ? 0 : -1;
            FillScenes();
        }
        finally
        {
            _refreshing = false;
        }

        RefreshLibrary();
    }

    private void OnChapterPicked()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;

        try
        {
            FillScenes();
        }
        finally
        {
            _refreshing = false;
        }

        RefreshLibrary();
    }

    private void OnScenePicked()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;

        try
        {
            FillEpisodes();
        }
        finally
        {
            _refreshing = false;
        }

        RefreshLibrary();
    }

    private void FillScenes(string? keepScene = null, string? keepEpisode = null)
    {
        _scenes.ItemsSource = Chapter?.Scenes.Select(s => $"{s.Name}  ·  에피소드 {s.Episodes.Count} · {s.LineCount}줄").ToList() ?? [];

        int kept = keepScene is null ? -1 : Chapter?.Scenes.ToList().FindIndex(s => s.Id == keepScene) ?? -1;
        _scenes.SelectedIndex = kept >= 0 ? kept : Chapter is { Scenes.Count: > 0 } ? 0 : -1;
        FillEpisodes(kept >= 0 ? keepEpisode : null);
    }

    private void FillEpisodes(string? keepEpisode = null)
    {
        List<string> names = ["전체"];
        names.AddRange(Scene?.Episodes.Select(e => $"{e.Title}  ·  {(e.Missing ? "대본에 없다" : $"{e.Lines.Count}줄")}") ?? []);
        _episodes.ItemsSource = names;

        int kept = keepEpisode is null ? -1 : Scene?.Episodes.ToList().FindIndex(e => e.Id == keepEpisode) ?? -1;
        _episodes.SelectedIndex = kept + 1;
    }

    /// <summary>
    /// 대본을 새로 읽었다(고쳤거나 · 되돌렸거나 · 바깥에서 바뀌었다) — 고르고 있던 챕터 · 장면 · 에피소드 · 줄을 그대로 다시 고른다.
    /// </summary>
    private void ReloadKeepingSelection()
    {
        _reloading = true;

        try
        {
            ReloadKeepingSelectionCore();
        }
        finally
        {
            _reloading = false;
        }
    }

    private void ReloadKeepingSelectionCore()
    {
        string? chapter = Chapter?.Id;
        string? scene = Scene?.Id;
        string? episode = Episode?.Id;
        string? line = (_lines.SelectedItem as LibraryLine)?.Id;

        // 목록을 갈아 끼우는 동안 고른 줄이 잠깐 비고, 그때 가운데가 고른 커맨드를 놓는다 — 쥐고 있다가 돌려준다.
        (List<CommandAddress> commands, string? anchor, string? shown) = (_picked.ToList(), PickedAnchor, _shownLine);

        _refreshing = true;

        try
        {
            _chapters.ItemsSource = Library?.Chapters.Select(c => $"{c.Name}  ·  장면 {c.Scenes.Count}").ToList() ?? [];

            int kept = chapter is null ? -1 : Library?.Chapters.ToList().FindIndex(c => c.Id == chapter) ?? -1;
            _chapters.SelectedIndex = kept >= 0 ? kept : Library is { Chapters.Count: > 0 } ? 0 : -1;
            FillScenes(kept >= 0 ? scene : null, episode);
        }
        finally
        {
            _refreshing = false;
        }

        RefreshLibrary();

        if (line is not null)
        {
            _picked.Clear();
            _picked.AddRange(commands);
            (PickedAnchor, _shownLine) = (anchor, shown);
            SelectLine(line);
        }
    }

    /// <summary>고른 장면을 찾기와 필터로 걸러 목록을 다시 채운다. 고른 줄이 남아 있으면 그대로 고른 채다.</summary>
    private void RefreshLibrary()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;

        try
        {
            LibraryLine? selected = _lines.SelectedItem as LibraryLine ?? _currentLine;
            IReadOnlySet<CommandKind>? kinds = _onlyWithKind.IsChecked == true ? Kinds : null;
            bool narrowed = ListNarrowed;

            ListedScenes = [.. FindHits(kinds)
                .Select(h => h with { Episodes = FilterChecks(FilterTodo(h.Episodes, selected), selected) })
                .Where(h => h.Episodes.Count > 0 || !narrowed)];

            List<LibraryLine> range = RangeLines();
            RefreshTodo(range);
            RefreshChecks(range);

            List<object> items = [];

            foreach (IGrouping<string, SceneHits> chapter in ListedScenes.GroupBy(h => h.Chapter.Id))
            {
                StoryChapter story = chapter.First().Chapter;

                if (_scope == SearchScope.All)
                {
                    bool folded = _collapsed.Contains(ChapterKey(story));
                    items.Add(new ChapterHeader(story, chapter.Sum(h => h.Episodes.Sum(e => e.Lines.Count)), folded));

                    if (folded)
                    {
                        continue;
                    }
                }

                foreach (SceneHits hit in chapter)
                {
                    if (_scope != SearchScope.Scene)
                    {
                        bool folded = _collapsed.Contains(SceneKey(hit.Chapter, hit.Scene));
                        items.Add(new SceneHeader(hit, folded));

                        if (folded)
                        {
                            continue;
                        }
                    }

                    foreach (StoryEpisode episode in hit.Episodes)
                    {
                        bool collapsed = _collapsed.Contains(episode.Id);
                        items.Add(new EpisodeHeader(episode, hit.Scene.Episodes.First(e => e.Id == episode.Id).Lines.Count, collapsed));

                        if (!collapsed)
                        {
                            items.AddRange(episode.Lines);
                        }
                    }
                }
            }

            _lines.ItemsSource = items;
            _lines.SelectedItem = _currentLine = selected is not null && items.Contains(selected) ? selected : null;

            int shown = ListedScenes.Sum(h => h.Episodes.Sum(e => e.Lines.Count));
            _listCount.Text = _scope switch
            {
                SearchScope.Scene when Scene is { } scene => $"{shown}줄 / 이 장면 {scene.LineCount}줄 · 에피소드 {ListedEpisodes.Count}/{scene.Episodes.Count}",
                SearchScope.Chapter when Chapter is { } chapter => $"{shown}줄 / 이 챕터 {chapter.LineCount}줄 · 장면 {ListedScenes.Count}/{chapter.Scenes.Count}",
                SearchScope.All when Library is { } library => $"{shown}줄 / 전체 {library.StoryLines.Count}줄 · 장면 {ListedScenes.Count}/{library.Chapters.Sum(c => c.Scenes.Count)}",
                _ => string.Empty,
            };
            _status.Text = Library switch
            {
                null => "대본 폴더를 연다 — 챕터와 장면을 고르면 그 장면의 에피소드가 한 번에 선다",
                { Problems.Count: > 0 } => $"문제 {Library.Problems.Count}개 — {Library.Problems[0]}",
                _ => $"{Library.Root} — 챕터 {Library.Chapters.Count}개 · 대사 줄 {Library.LineCount}개",
            };
            RefreshUndoButtons();
        }
        finally
        {
            _refreshing = false;
        }

        ShowSelectedLine();
    }

    // 범위의 찾은 것 — 장면은 고른 에피소드 하나만 볼 수 있다.
    private IReadOnlyList<SceneHits> FindHits(IReadOnlySet<CommandKind>? kinds) => _scope switch
    {
        SearchScope.Scene => Chapter is { } chapter && Scene is { } scene ? [new SceneHits(chapter, scene, scene.Search(_search.Text, kinds, Episode?.Id))] : [],
        SearchScope.Chapter => Chapter?.Search(_search.Text, kinds) ?? [],
        _ => Library?.Search(_search.Text, kinds) ?? [],
    };

    // 범위의 모든 줄 — 점검 · 할 일의 수를 센다.
    private List<LibraryLine> RangeLines() => _scope switch
    {
        SearchScope.Scene => [.. Scene?.Episodes.SelectMany(e => e.Lines) ?? []],
        SearchScope.Chapter => [.. Chapter?.Scenes.SelectMany(s => s.Episodes).SelectMany(e => e.Lines) ?? []],
        _ => [.. Library?.StoryLines.Select(p => p.Line) ?? []],
    };

    private static Control BuildChapterRow(ChapterHeader header)
        => new Border
        {
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 10, 0, 4),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = header.Collapsed ? "▸" : "▾", FontSize = 12, Foreground = Palette.Dim, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = header.Chapter.Name, FontWeight = FontWeight.Bold, FontSize = 14 },
                    new TextBlock { Text = $"{header.Shown}줄", FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };

    private static Control BuildSceneRow(SceneHeader header)
    {
        SceneHits hits = header.Hits;
        int shown = hits.Episodes.Sum(e => e.Lines.Count);
        string count = shown == hits.Scene.LineCount ? $"{shown}줄" : $"{shown} / {hits.Scene.LineCount}줄";

        return new Border
        {
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 8, 0, 4),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = header.Collapsed ? "▸" : "▾", FontSize = 12, Foreground = Palette.Dim, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = hits.Scene.Name, FontWeight = FontWeight.SemiBold, FontSize = 13 },
                    new TextBlock { Text = $"에피소드 {hits.Scene.Episodes.Count} · {count}", FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
    }

    private static Control BuildEpisodeRow(EpisodeHeader header)
    {
        StoryEpisode episode = header.Episode;
        string count = episode.Missing ? "대본에 이 노드가 없다"
            : episode.Lines.Count == header.Total ? $"{header.Total}줄"
            : $"{episode.Lines.Count} / {header.Total}줄";

        return new Border
        {
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 6, 0, 4),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = header.Collapsed ? "▸" : "▾", FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = episode.Title, FontWeight = FontWeight.SemiBold, FontSize = 12, Foreground = Palette.Dim },
                    new TextBlock { Text = episode.NodeName, FontFamily = Palette.Mono, FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = count, FontSize = 11, Foreground = episode.Missing ? Palette.Warning : Palette.Faint, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
    }

    private Control BuildLineRow(LibraryLine line, bool edited)
    {
        string body = line.Read.Body.Length <= ExcerptLength ? line.Read.Body : string.Concat(line.Read.Body.AsSpan(0, ExcerptLength), "…");

        StackPanel first = new() { Orientation = Orientation.Horizontal, Spacing = 6 };

        if (_settings.ShowSpeaker && line.Read.Speaker.Length > 0)
        {
            first.Children.Add(new TextBlock { Text = line.Read.Speaker, FontWeight = FontWeight.SemiBold, FontSize = 13 });
        }

        first.Children.Add(new TextBlock { Text = body, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });

        StackPanel second = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        second.Children.Add(new TextBlock
        {
            Text = line.Id ?? "LineId 없음",
            FontFamily = Palette.Mono,
            FontSize = 11,
            Foreground = line.Id is null ? Palette.Warning : Palette.Faint,
            VerticalAlignment = VerticalAlignment.Center,
        });

        foreach (CommandKind kind in DirectorKinds)
        {
            int count = line.Count(kind);

            if (count == 0)
            {
                continue;
            }

            second.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 3,
                Children = { Palette.Dot(kind, 7), new TextBlock { Text = count.ToString(), FontSize = 11, Foreground = Palette.Dim } },
            });
        }

        if (BoxLabel(line) is { } box)
        {
            TextBlock badge = new() { Text = box, FontSize = 11, Foreground = Palette.Dim, VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(badge, BoxTip(line));
            second.Children.Add(badge);
        }

        AddTodoBadges(second, line);
        AddCheckBadge(second, line);

        if (!line.Editable)
        {
            second.Children.Add(new TextBlock { Text = "읽기만", FontSize = 11, Foreground = Palette.Warning });
        }

        if (edited)
        {
            second.Children.Add(new TextBlock { Text = "● 고침", FontSize = 11, Foreground = Palette.Edited });
        }

        return new StackPanel { Spacing = 2, Margin = new Thickness(0, 2), Children = { first, second } };
    }

    // ── 테스트 손잡이 ───────────────────────────────────────────────────────

    /// <summary>챕터를 Id로 고른다. 없으면 false.</summary>
    internal bool SelectChapter(string chapterId)
    {
        int index = Library?.Chapters.ToList().FindIndex(c => c.Id == chapterId) ?? -1;
        _chapters.SelectedIndex = index;
        return index >= 0;
    }

    /// <summary>고른 챕터의 장면을 Id로 고른다. 없으면 false.</summary>
    internal bool SelectScene(string sceneId)
    {
        int index = Chapter?.Scenes.ToList().FindIndex(s => s.Id == sceneId) ?? -1;
        _scenes.SelectedIndex = index;
        return index >= 0;
    }

    /// <summary>에피소드 하나만 본다. null이면 장면의 에피소드 전체.</summary>
    internal bool SelectEpisode(string? episodeId)
    {
        int index = episodeId is null ? 0 : (Scene?.Episodes.ToList().FindIndex(e => e.Id == episodeId) ?? -1) + 1;
        _episodes.SelectedIndex = index;
        return index > 0 || episodeId is null;
    }

    // TextChanged는 디스패처를 한 번 돈 뒤에 온다 — 테스트가 바로 읽을 수 있게 여기서 채운다.
    internal void SearchFor(string text)
    {
        _search.Text = text;
        RefreshLibrary();
    }

    internal void SetKinds(params CommandKind[] kinds)
    {
        foreach ((CommandKind kind, ToggleButton button) in _kindButtons)
        {
            button.IsChecked = kinds.Contains(kind);
        }
    }

    internal void SetOnlyWithKind(bool on) => _onlyWithKind.IsChecked = on;

    /// <summary>고르는 칸이 서 있는가 — 챕터 칸 · 장면과 에피소드 칸(범위에 따라 준다).</summary>
    internal (bool Chapter, bool Scene) PickersShown => (_chapterRow[0].IsVisible, _sceneRows[0].IsVisible);

    /// <summary>목록 머리의 셈 글(「n줄 / 이 챕터 m줄 · …」).</summary>
    internal string ListCountText => _listCount.Text ?? string.Empty;

    /// <summary>종류 단추 — 시험이 포커스를 주고 키를 누른다.</summary>
    internal ToggleButton KindButton(CommandKind kind) => _kindButtons[kind];

    /// <summary>찾기 칸 — 시험이 포커스를 주고 키를 누른다.</summary>
    internal TextBox SearchBox => _search;

    /// <summary>LineId로 목록의 줄을 고른다. 목록에 없으면 false.</summary>
    internal bool SelectLine(string lineId)
    {
        LibraryLine? line = VisibleLines.FirstOrDefault(l => l.Id == lineId);
        _lines.SelectedItem = line;
        return line is not null;
    }

    /// <summary>목록에 실제로 선 줄 — 접은 에피소드의 줄은 빠진다.</summary>
    internal IReadOnlyList<LibraryLine> VisibleLines => (_lines.ItemsSource as IEnumerable<object>)?.OfType<LibraryLine>().ToList() ?? [];

    /// <summary>에피소드를 접거나 편다 — 접으면 머리만 남는다. 고른 줄이 그 안에 있었으면 놓는다.</summary>
    internal void ToggleEpisode(string episodeId) => ToggleHeader(episodeId);

    /// <summary>장면의 머리를 접거나 편다(범위가 챕터 · 전체일 때).</summary>
    internal void ToggleScene(string chapterId, string sceneId) => ToggleHeader($"scene:{chapterId}/{sceneId}");

    /// <summary>챕터의 머리를 접거나 편다(범위가 전체일 때).</summary>
    internal void ToggleChapter(string chapterId) => ToggleHeader($"chapter:{chapterId}");

    private void ToggleHeader(string key)
    {
        if (!_collapsed.Remove(key))
        {
            _collapsed.Add(key);
        }

        RefreshLibrary();
    }

    /// <summary>접어 둔 에피소드인가.</summary>
    internal bool IsCollapsed(string episodeId) => _collapsed.Contains(episodeId);

    /// <summary>접어 둔 장면인가.</summary>
    internal bool IsSceneCollapsed(string chapterId, string sceneId) => _collapsed.Contains($"scene:{chapterId}/{sceneId}");

    /// <summary>목록에 선 머리의 글 — 차례대로(챕터 · 장면 · 에피소드). 시험이 본다.</summary>
    internal IReadOnlyList<string> ListedHeaders
        => [.. ((_lines.ItemsSource as IEnumerable<object>) ?? []).Select(item => item switch
        {
            ChapterHeader h => $"챕터:{h.Chapter.Name}",
            SceneHeader h => $"장면:{h.Hits.Scene.Name}",
            EpisodeHeader h => $"에피소드:{h.Episode.Title}",
            _ => null,
        }).OfType<string>()];

    /// <summary>목록을 좁혀 두었는가 — 찾는 말 · 고른 종류가 있는 줄만 · 점검 · 할 일(§2.17 L1).</summary>
    internal bool ListNarrowed
        => !string.IsNullOrWhiteSpace(_search.Text) || _onlyWithKind.IsChecked == true || CheckFilterOn || (_session?.Layers is not null && Todos.Count > 0);

    /// <summary>
    /// 다음(+1) · 앞(-1) 줄로 — Space · R · Alt+↓/↑(§2.17 L1). 목록을 좁혀 두었으면 목록에 선 줄 사이를, 아니면 이야기 차례로 가며
    /// 범위의 끝에서 다음 장면 · 챕터로 넘어간다(고르는 칸을 그쪽으로 옮긴다). 접어 둔 에피소드는 편다.
    /// 고른 줄이 없으면 목록의 첫 줄(앞이면 끝 줄). 더 갈 데가 없으면 false.
    /// </summary>
    internal bool StepLine(int direction)
    {
        if (Library is null)
        {
            return false;
        }

        LibraryLine? now = _lines.SelectedItem as LibraryLine;
        IReadOnlyList<LibraryLine> listed = ListedLines;

        if (now is null)
        {
            LibraryLine? first = direction > 0 ? listed.FirstOrDefault() : listed.LastOrDefault();
            return first is not null && Reveal(first);
        }

        if (ListNarrowed)
        {
            int at = listed.ToList().IndexOf(now) + direction;
            return at >= 0 && at < listed.Count && Reveal(listed[at]);
        }

        IReadOnlyList<StoryPlace> places = Library.StoryLines;
        int index = PlaceIndex(now);
        int next = index + direction;
        return index >= 0 && next >= 0 && next < places.Count && GoTo(places[next]);
    }

    /// <summary>지금 고른 줄의 이야기 속 자리. 고른 줄이 없으면 null.</summary>
    internal StoryPlace? CurrentPlace
        => Library is not null && _lines.SelectedItem is LibraryLine now && PlaceIndex(now) is >= 0 and var index ? Library.StoryLines[index] : null;

    // 같은 줄이 둘 이상의 자리에 들면(같은 노드를 두 에피소드가 부른다) 지금의 장면의 것을 고른다.
    private int PlaceIndex(LibraryLine line)
    {
        IReadOnlyList<StoryPlace> places = Library!.StoryLines;
        int any = -1;

        for (int i = 0; i < places.Count; i++)
        {
            if (places[i].Line == line)
            {
                StoryPlace place = places[i];

                if (ListedScenes.Any(h => h.Scene.Id == place.Scene.Id && h.Chapter.Id == place.Chapter.Id))
                {
                    return i;
                }

                any = any < 0 ? i : any;
            }
        }

        return any;
    }

    // 이야기 속 자리로 간다 — 범위 밖이면 고르는 칸을 옮기고(장면 범위에서 에피소드 하나만 보고 있었으면 그 에피소드로), 접힌 머리는 편다.
    private bool GoTo(StoryPlace place)
    {
        if (_scope != SearchScope.All && Chapter?.Id != place.Chapter.Id)
        {
            SelectChapter(place.Chapter.Id);
        }

        if (_scope == SearchScope.Scene && Scene?.Id != place.Scene.Id)
        {
            SelectScene(place.Scene.Id);
        }

        if (_scope == SearchScope.Scene && Episode is not null && Episode.Id != place.Episode.Id)
        {
            SelectEpisode(place.Episode.Id);
        }

        return Reveal(place.Line);
    }

    // 목록의 줄을 고르고 보이게 한다 — 접어 둔 챕터 · 장면 · 에피소드에 들었으면 편다.
    private bool Reveal(LibraryLine line)
    {
        if (ListedScenes.FirstOrDefault(h => h.Episodes.Any(e => e.Lines.Contains(line))) is { } hit)
        {
            StoryEpisode episode = hit.Episodes.First(e => e.Lines.Contains(line));
            bool opened = _collapsed.Remove(ChapterKey(hit.Chapter)) | _collapsed.Remove(SceneKey(hit.Chapter, hit.Scene)) | _collapsed.Remove(episode.Id);

            if (opened)
            {
                RefreshLibrary();
            }
        }

        if (!VisibleLines.Contains(line))
        {
            return false;
        }

        _lines.SelectedItem = line;
        _lines.ScrollIntoView(line);
        return true;
    }

    /// <summary>목록에서 고른 줄의 앞(-1)이나 뒤(+1)의, 켜 둔 종류의 커맨드가 있는 줄로 옮긴다(Alt+Shift+↑/↓). 더 갈 데가 없으면 false.</summary>
    internal bool MoveToKindLine(int direction)
    {
        IReadOnlyList<LibraryLine> lines = VisibleLines;
        IReadOnlySet<CommandKind> kinds = Kinds;
        int index = _lines.SelectedItem is LibraryLine now ? lines.ToList().IndexOf(now) : direction > 0 ? -1 : lines.Count;

        for (int i = index + direction; i >= 0 && i < lines.Count; i += direction)
        {
            if (kinds.Any(k => lines[i].Count(k) > 0))
            {
                _lines.SelectedItem = lines[i];
                _lines.ScrollIntoView(lines[i]);
                return true;
            }
        }

        return false;
    }
}
