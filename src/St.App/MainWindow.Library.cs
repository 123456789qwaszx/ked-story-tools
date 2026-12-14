using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 위쪽의 자리 막대(docs/PLAN.md §2.23 — 왼쪽의 줄 목록 칸을 걷었다). 왼쪽에서부터 <b>챕터 ▾ / 장면 ▾ / 에피소드 ▾</b> · 「n/m줄 ▾」(그 에피소드의 줄 목록) · ↑ ↓,
/// 오른쪽에 「거르기 ▾」(고른 종류가 있는 줄만 · 점검 · 할 일)와 찾기 칸(쳐 넣으면 밑에 찾은 줄이 뜬다 — 범위는 에피소드 · 장면 · 챕터 · 전체).
/// 고른 줄은 하나다(<see cref="SelectedLine"/>) — 고르는 칸은 그 줄의 자리를 따른다. 챕터 · 장면 · 에피소드를 고르면 그 첫 줄로 간다.
/// Space · R은 이야기 차례로 간다 — 거르기를 켜면 걸린 줄만 밟는다.
/// </summary>
public partial class MainWindow
{
    private const int ExcerptLength = 34;

    // 찾은 줄은 이만큼까지만 늘어놓는다 — 넘치면 범위를 좁히거나 더 적게 알린다.
    private const int MaxResults = 200;

    private readonly ComboBox _chapters = Picker("챕터");
    private readonly ComboBox _scenes = Picker("장면");
    private readonly ComboBox _episodes = Picker("에피소드");

    private readonly TextBox _search = new() { PlaceholderText = "줄 찾기 (Ctrl+F)", Width = 200, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Popup _searchPopup = new() { Placement = PlacementMode.BottomEdgeAlignedRight, IsLightDismissEnabled = true };
    private readonly ListBox _results = new();
    private readonly TextBlock _resultCount = new() { FontSize = 11, Foreground = Palette.Faint, Margin = new Thickness(2, 4) };
    private readonly Dictionary<SearchScope, ToggleButton> _scopeButtons = [];
    private SearchScope _scope;

    private readonly Button _lineCount = SmallButton("—");
    private readonly ListBox _episodeList = new();
    private readonly Flyout _episodeFlyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
    private readonly Button _prevLine = SmallButton("↑");
    private readonly Button _nextLine = SmallButton("↓");

    private readonly Button _filterButton = SmallButton("거르기 ▾");

    private readonly Dictionary<CommandKind, ToggleButton> _kindButtons = [];
    private readonly CheckBox _onlyWithKind = new() { Content = "고른 종류가 있는 줄만", FontSize = 12 };

    // 종류 단추(여섯)의 자리 — 가운데 머리. 좁으면 다음 줄로 넘긴다.
    private readonly WrapPanel _kindBar = new() { Orientation = Orientation.Horizontal, ItemSpacing = 4, LineSpacing = 4 };

    private readonly Button _locationPicker = SmallButton("에피소드 ▾");
    private readonly Button _kindPicker = SmallButton("표시 ▾");
    private readonly Button _findButton = SmallButton("찾기");
    private readonly StackPanel _lineSteps = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    internal bool CompactNavigation => _locationPicker.IsVisible;
    private bool _refreshing;

    // 고른 줄 — 하나다. 고르는 칸(챕터 · 장면 · 에피소드)은 이 줄의 자리를 따른다. 에피소드에 줄이 없으면 null.
    private LibraryLine? _currentLine;

    private static readonly (SearchScope Scope, string Label)[] ScopeLabels =
    [
        (SearchScope.Episode, "에피소드"),
        (SearchScope.Scene, "장면"),
        (SearchScope.Chapter, "챕터"),
        (SearchScope.All, "전체"),
    ];

    /// <summary>찾는 범위 — 에피소드 · 장면 · 챕터 · 전체(§2.23). 설정에 남는다.</summary>
    internal SearchScope Scope => _scope;

    /// <summary>종류 필터에서 켜진 종류. 처음에는 모두 켜져 있다.</summary>
    internal IReadOnlySet<CommandKind> Kinds
        => _kindButtons.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToHashSet();

    /// <summary>고른 챕터. 대본을 열지 않았으면 null.</summary>
    internal StoryChapter? Chapter
        => Library is not null && _chapters.SelectedIndex >= 0 && _chapters.SelectedIndex < Library.Chapters.Count
            ? Library.Chapters[_chapters.SelectedIndex]
            : null;

    /// <summary>고른 장면.</summary>
    internal StoryScene? Scene
        => Chapter is { } chapter && _scenes.SelectedIndex >= 0 && _scenes.SelectedIndex < chapter.Scenes.Count
            ? chapter.Scenes[_scenes.SelectedIndex]
            : null;

    /// <summary>고른 에피소드.</summary>
    internal StoryEpisode? Episode
        => Scene is { } scene && _episodes.SelectedIndex >= 0 && _episodes.SelectedIndex < scene.Episodes.Count
            ? scene.Episodes[_episodes.SelectedIndex]
            : null;

    /// <summary>고른 줄 — 가운데에 편 줄. 없으면 null.</summary>
    internal LibraryLine? SelectedLine => _currentLine;

    /// <summary>고른 에피소드의 줄 — 「n/m줄 ▾」의 목록.</summary>
    internal IReadOnlyList<LibraryLine> EpisodeLines => Episode?.Lines ?? [];

    /// <summary>Space · R이 밟는 줄 — 이야기 차례, 거르기를 켰으면 걸린 줄만(고른 줄은 남긴다).</summary>
    internal IReadOnlyList<LibraryLine> StepLines => [.. StepOrder().Select(p => p.Line)];

    /// <summary>찾기 칸 밑에 뜬 찾은 줄 — 이야기 차례.</summary>
    internal IReadOnlyList<StoryPlace> SearchResults { get; private set; } = [];

    /// <summary>찾은 줄의 창이 떠 있는가.</summary>
    internal bool SearchOpen => _searchPopup.IsOpen;

    /// <summary>「n/m줄」의 글.</summary>
    internal string LineCountText => _lineCount.Content as string ?? string.Empty;

    /// <summary>「거르기 ▾」의 글 — 켠 것이 있으면 그 수.</summary>
    internal string FilterText => _filterButton.Content as string ?? string.Empty;

    /// <summary>↑ · ↓ 단추 — 시험이 누른다.</summary>
    internal Button PrevLineButton => _prevLine;

    internal Button NextLineButton => _nextLine;

    /// <summary>찾기 칸 — 시험이 포커스를 주고 키를 누른다.</summary>
    internal TextBox SearchBox => _search;

    /// <summary>종류 단추 — 시험이 포커스를 주고 키를 누른다.</summary>
    internal ToggleButton KindButton(CommandKind kind) => _kindButtons[kind];

    /// <summary>거르기가 켜져 있는가 — 고른 종류가 있는 줄만 · 점검 · 할 일. 켜면 Space · R · 찾기가 걸린 줄만 밟는다.</summary>
    internal bool FilterOn => _onlyWithKind.IsChecked == true || CheckFilterOn || TodoFilterOn || MarkFilterCount > 0;

    // 거르기에 걸리는 줄인가 — 켠 것 모두에.
    private bool Passes(LibraryLine line)
        => (_onlyWithKind.IsChecked != true || Kinds.Any(k => line.Count(k) > 0)) && PassesChecks(line) && PassesTodo(line) && PassesMark(line);

    private static ComboBox Picker(string what)
    {
        ComboBox picker = new() { MinWidth = 70, MaxWidth = 220, FontSize = 12, Padding = new Thickness(6, 2), MinHeight = 26, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(picker, $"{what}를 고르면 그 첫 줄로 간다");
        return picker;
    }

    private static Button SmallButton(string text)
        => new() { Content = text, Classes = { "compact" }, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>위쪽의 자리 막대 — 왼쪽에 고르는 칸들, 오른쪽에 거르기와 찾기. 그 밑에 덮어쓰기의 경고 띠(있을 때만).</summary>
    private Control BuildLocationBar()
    {
        _chapters.SelectionChanged += (_, _) => OnChapterPicked();
        _scenes.SelectionChanged += (_, _) => OnScenePicked();
        _episodes.SelectionChanged += (_, _) => OnEpisodePicked();
        _onlyWithKind.IsCheckedChanged += (_, _) => RefreshLibrary();

        // 종류 단추는 가운데 머리에 선다(§2.17 L4).
        foreach (CommandKind kind in DirectorKinds)
        {
            ToggleButton button = new()
            {
                IsChecked = true,
                Classes = { "compact" },
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 5,
                    Children = { Palette.Dot(kind), new TextBlock { Text = CommandKinds.Label(kind), FontSize = 12 } },
                },
            };

            button.IsCheckedChanged += (_, _) => RefreshLibrary();
            _kindButtons.Add(kind, button);
            _kindBar.Children.Add(button);
        }

        // 「n/m줄 ▾」 — 그 에피소드의 줄을 늘어놓는다. 누르면 그 줄로.
        _episodeList.ItemTemplate = new FuncDataTemplate<StoryPlace>((place, _) => place is null ? new Control() : BuildLineRow(place.Line, _session?.IsEdited(place.Line) == true), supportsRecycling: false);
        _episodeList.Tapped += (_, _) => PickFrom(_episodeList, () => _episodeFlyout.Hide());
        _episodeList.KeyDown += (_, e) => PickOnEnter(_episodeList, e, () => _episodeFlyout.Hide());
        _episodeFlyout.Content = new Border { Width = 400, MaxHeight = 440, Child = new ScrollViewer { Content = _episodeList } };
        _episodeFlyout.Opening += (_, _) => FillEpisodeList();
        _lineCount.Flyout = _episodeFlyout;
        ToolTip.SetTip(_lineCount, "이 에피소드의 몇째 줄인가 — 누르면 줄을 늘어놓는다");

        _prevLine.Click += (_, _) => StepLine(-1);
        _nextLine.Click += (_, _) => StepLine(+1);
        Avalonia.Automation.AutomationProperties.SetName(_prevLine, "앞 줄");
        Avalonia.Automation.AutomationProperties.SetName(_nextLine, "다음 줄");
        ToolTip.SetTip(_prevLine, "앞 줄 (R)");
        ToolTip.SetTip(_nextLine, "다음 줄 (Space)");

        // 「거르기 ▾」 — 고른 종류가 있는 줄만 · 점검 · 할 일(연출 층을 열었을 때만).
        _filterButton.Flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = new StackPanel
            {
                Spacing = 8,
                Width = 300,
                Children =
                {
                    new TextBlock { Text = "켜면 Space · R · 찾기가 걸린 줄만 밟는다", FontSize = 11, Foreground = Palette.Faint, TextWrapping = TextWrapping.Wrap },
                    _onlyWithKind,
                    BuildMarkFilter(),
                    BuildCheckFilter(),
                    BuildTodoControls(),
                },
            },
        };
        ToolTip.SetTip(_filterButton, "거르기 — 북마크 · 작업 상태 · 고른 종류가 있는 줄만 · 점검에 걸린 줄 · 할 일. 수는 이 챕터의 것");

        BuildSearch();

        WrapPanel left = new() { Orientation = Orientation.Horizontal, ItemSpacing = 4, LineSpacing = 4 };
        left.Children.Add(_chapters);
        left.Children.Add(Slash());
        left.Children.Add(_scenes);
        left.Children.Add(Slash());
        left.Children.Add(_episodes);
        _lineSteps.Children.Add(_lineCount);
        _lineSteps.Children.Add(_prevLine);
        _lineSteps.Children.Add(_nextLine);
        left.Children.Add(_lineSteps);

        Flyout locations = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        locations.Opening += (_, _) => locations.Content = BuildLocationTree(locations);
        _locationPicker.Flyout = locations;
        _locationPicker.HorizontalAlignment = HorizontalAlignment.Stretch;
        _locationPicker.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _locationPicker.IsVisible = false;
        StackPanel display = BuildDisplayOptions();
        TextBlock trackLabel = new() { Text = "연출 종류", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 2) };
        Flyout kinds = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        _kindPicker.Flyout = kinds;
        kinds.Content = display;
        _findButton.IsVisible = false;
        _findButton.Click += (_, _) => FocusSearch();
        _search.LostFocus += (_, _) =>
        {
            if (CompactNavigation && !_searchPopup.IsOpen)
            {
                SetFindVisible(false);
            }
        };

        StackPanel right = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top, Children = { _filterButton, _findButton, _search, _searchPopup } };
        Grid navigation = new() { Children = { left, _locationPicker } };
        DockPanel.SetDock(right, Dock.Right);
        DockPanel row = new() { LastChildFill = true, Children = { right, navigation } };
        row.SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 780;
            _search.Width = compact ? 136 : 220;
            if (compact == CompactNavigation)
            {
                return;
            }

            left.IsVisible = !compact;
            _locationPicker.IsVisible = compact;
            kinds.Hide();
            UpdateDisplayLabel();
            SetFindVisible(!compact || _search.IsFocused || _searchPopup.IsOpen);
            if (compact)
            {
                left.Children.Remove(_lineSteps);
                _lineBar.Children.Remove(_kindBar);
                _lineBar.Children.Insert(0, _lineSteps);
                _kindBar.Width = 256;
                display.Children.Add(trackLabel);
                display.Children.Add(_kindBar);
            }
            else
            {
                locations.Hide();
                display.Children.Remove(trackLabel);
                display.Children.Remove(_kindBar);
                _kindBar.Width = double.NaN;
                _lineBar.Children.Remove(_lineSteps);
                _lineBar.Children.Insert(0, _kindBar);
                left.Children.Add(_lineSteps);
            }
        };

        return new StackPanel { Children = { row, BuildHeldBar() } };

        static TextBlock Slash() => new() { Text = "/", Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center };
    }

    private void UpdateDisplayLabel()
        => _kindPicker.Content = CompactNavigation ? $"표시 {Kinds.Count}종 ▾" : "대사 표시 ▾";

    private StackPanel BuildDisplayOptions()
    {
        StackPanel panel = new() { Width = 256, Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = "대사 표시", FontWeight = FontWeight.SemiBold });
        WrapPanel options = new();
        panel.Children.Add(options);

        Add("줄 번호", _settings.ShowLineNumbers, on => _settings.ShowLineNumbers = on);
        Add("화자", _settings.ShowDialogueSpeaker, on => _settings.ShowDialogueSpeaker = on);
        Add("연출 요약", _settings.ShowDirectionSummary, on => _settings.ShowDirectionSummary = on);
        Add("연출 추가 링크", _settings.ShowDialogueAdd, on => _settings.ShowDialogueAdd = on);
        Add("원본 정보", _settings.ShowLineSource, on => _settings.ShowLineSource = on);
        return panel;

        void Add(string label, bool value, Action<bool> set)
        {
            CheckBox box = new() { Content = label, IsChecked = value, Width = 128 };
            box.IsCheckedChanged += (_, _) =>
            {
                set(box.IsChecked == true);
                _settings.Save(_settingsPath);
                _revealLine = true;
                ShowSelectedLine();
            };
            options.Children.Add(box);
        }
    }

    // 찾기 칸 — 쳐 넣으면 밑에 찾은 줄이 뜬다. ↓로 목록에, Enter로 고른(없으면 첫) 줄에, Esc로 닫는다.
    private void SetFindVisible(bool show)
    {
        _findButton.IsVisible = !show;
        _search.IsVisible = show;
    }

    private Control BuildLocationTree(Flyout flyout)
    {
        StackPanel chapters = new() { Spacing = 3 };
        foreach (StoryChapter chapter in Library?.Chapters ?? [])
        {
            StackPanel scenes = new() { Margin = new Thickness(10, 0, 0, 0) };
            foreach (StoryScene scene in chapter.Scenes)
            {
                StackPanel episodes = new() { Margin = new Thickness(10, 0, 0, 0) };
                foreach (StoryEpisode episode in scene.Episodes)
                {
                    Button button = SmallButton(episode.Missing ? $"{episode.Title} · 대본에 없다" : episode.Title);
                    button.HorizontalAlignment = HorizontalAlignment.Stretch;
                    button.Content = new TextBlock { Text = (episode == Episode ? "✓ " : "") + button.Content, TextWrapping = TextWrapping.Wrap };
                    button.Click += (_, _) =>
                    {
                        flyout.Hide();
                        int index = Library?.Chapters.ToList().FindIndex(c => c.Id == chapter.Id) ?? -1;
                        if (index >= 0)
                        {
                            Picked(() =>
                            {
                                _chapters.SelectedIndex = index;
                                FillScenes(scene.Id, episode.Id);
                            });
                        }
                    };
                    episodes.Children.Add(button);
                }

                scenes.Children.Add(new Expander { Header = scene.Name, Content = episodes, IsExpanded = scene == Scene,
                    HorizontalAlignment = HorizontalAlignment.Stretch });
            }

            chapters.Children.Add(new Expander { Header = chapter.Name, Content = scenes, IsExpanded = chapter == Chapter,
                HorizontalAlignment = HorizontalAlignment.Stretch });
        }

        return new ScrollViewer { Content = chapters, Width = 320, MaxHeight = Math.Min(440, Bounds.Height * 0.7) };
    }

    private void BuildSearch()
    {
        StackPanel scopes = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
        _scope = _settings.ListScope;

        foreach ((SearchScope scope, string label) in ScopeLabels)
        {
            ToggleButton button = new() { IsChecked = scope == _scope, Classes = { "compact" }, Content = label };
            button.Click += (_, _) => SetScope(scope);
            _scopeButtons.Add(scope, button);
            scopes.Children.Add(button);
        }

        ToolTip.SetTip(scopes, "찾는 범위 — 지금의 에피소드 · 장면 · 챕터 · 대본 전체");

        _results.ItemTemplate = new FuncDataTemplate<StoryPlace>((place, _) => place is null ? new Control() : BuildResultRow(place), supportsRecycling: false);
        _results.Tapped += (_, _) => PickFrom(_results, CloseSearch);
        _results.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                CloseSearch();
                _search.Focus();
                e.Handled = true;
                return;
            }

            PickOnEnter(_results, e, CloseSearch);
        };

        _searchPopup.PlacementTarget = _search;
        _searchPopup.Child = new Border
        {
            Background = Palette.Panel,
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6),
            Width = 440,
            MaxHeight = 460,
            Child = new DockPanel
            {
                Children =
                {
                    Docked(scopes, Dock.Top),
                    Docked(_resultCount, Dock.Top),
                    new ScrollViewer { Content = _results },
                },
            },
        };

        _search.TextChanged += (_, _) => RefreshSearch(open: true);
        _search.GotFocus += (_, _) => RefreshSearch(open: true);
        _search.KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Escape when _searchPopup.IsOpen:
                    CloseSearch();
                    e.Handled = true;
                    break;
                case Key.Down when SearchResults.Count > 0:
                    _results.SelectedIndex = 0;
                    _results.ContainerFromIndex(0)?.Focus();
                    e.Handled = true;
                    break;
                case Key.Enter when SearchResults.Count > 0:
                    GoTo(_results.SelectedItem as StoryPlace ?? SearchResults[0]);
                    CloseSearch();
                    e.Handled = true;
                    break;
            }
        };

        static Control Docked(Control control, Dock dock)
        {
            DockPanel.SetDock(control, dock);
            return control;
        }
    }

    // 찾은 줄 하나 — 위에 자리(챕터 · 장면 › 에피소드), 아래에 줄 목록과 같은 줄.
    private Control BuildResultRow(StoryPlace place)
    {
        string where = _scope == SearchScope.All
            ? $"{place.Chapter.Name} › {place.Scene.Name} › {place.Episode.Title}"
            : $"{place.Scene.Name} › {place.Episode.Title}";

        return new StackPanel
        {
            Spacing = 1,
            Children =
            {
                new TextBlock { Text = where, FontSize = 10, Foreground = Palette.Faint, TextTrimming = TextTrimming.CharacterEllipsis },
                BuildLineRow(place.Line, _session?.IsEdited(place.Line) == true),
            },
        };
    }

    // 목록에서 고른 자리로 간다 — 누르기 · Enter.
    private void PickFrom(ListBox list, Action close)
    {
        if (list.SelectedItem is StoryPlace place)
        {
            close();
            GoTo(place);
        }
    }

    private void PickOnEnter(ListBox list, KeyEventArgs e, Action close)
    {
        if (e.Key == Key.Enter)
        {
            PickFrom(list, close);
            e.Handled = true;
        }
    }

    /// <summary>찾기 칸의 말로 찾은 줄을 다시 채운다 — 말이 비면 창을 닫는다. <paramref name="open"/>이면 창을 연다.</summary>
    private void RefreshSearch(bool open)
    {
        string text = _search.Text ?? string.Empty;

        if (Library is null || string.IsNullOrWhiteSpace(text))
        {
            SearchResults = [];
            _results.ItemsSource = null;
            _searchPopup.IsOpen = false;
            return;
        }

        IReadOnlySet<CommandKind>? kinds = _onlyWithKind.IsChecked == true ? Kinds : null;
        SearchResults = [.. Library.Find(text, _scope, Chapter?.Id, Scene?.Id, Episode?.Id, kinds).Where(p => PassesChecks(p.Line) && PassesTodo(p.Line) && PassesMark(p.Line))];
        _results.ItemsSource = SearchResults.Take(MaxResults).ToList();
        _resultCount.Text = SearchResults.Count == 0 ? "찾은 줄이 없다"
            : SearchResults.Count > MaxResults ? $"{SearchResults.Count}줄 — 앞의 {MaxResults}줄만 보인다(범위를 좁히거나 더 적는다)"
            : $"{SearchResults.Count}줄 — 누르거나 Enter로 간다";

        if (open)
        {
            _searchPopup.IsOpen = true;
        }
    }

    private void CloseSearch() => _searchPopup.IsOpen = false;

    // 「n/m줄 ▾」의 목록 — 지금의 에피소드의 줄, 고른 줄에 선다.
    private void FillEpisodeList()
    {
        List<StoryPlace> places = [.. Library?.StoryLines.Where(p => SamePlace(p.Episode, p.Scene, p.Chapter)) ?? []];
        _episodeList.ItemsSource = places;
        _episodeList.SelectedItem = places.FirstOrDefault(p => p.Line == _currentLine);
    }

    // 그 자리가 지금 고른 챕터 · 장면 · 에피소드인가.
    private bool SamePlace(StoryEpisode episode, StoryScene scene, StoryChapter chapter)
        => episode.Id == Episode?.Id && scene.Id == Scene?.Id && chapter.Id == Chapter?.Id;

    /// <summary>찾는 범위를 바꾼다 — 설정에 남는다. 범위 단추를 누른 것과 같다.</summary>
    internal void SetScope(SearchScope scope)
    {
        _scope = scope;

        foreach ((SearchScope each, ToggleButton button) in _scopeButtons)
        {
            button.IsChecked = each == scope;
        }

        if (_settings.ListScope != scope)
        {
            _settings.ListScope = scope;
            _settings.Save(_settingsPath);
        }

        RefreshSearch(open: false);
    }

    // Ctrl+F — 찾기 칸에 들어간다. 적어 둔 말은 모두 골라 바로 새로 적을 수 있게.
    private bool FocusSearch()
    {
        SetFindVisible(true);
        _search.SelectAll();
        return _search.Focus();
    }

    /// <summary>대본을 새로 열었다 — 챕터의 목록을 채우고 첫 챕터 · 첫 장면 · 첫 에피소드를 고른다. 줄이 있으면 그 에피소드의 첫 줄에 선다.</summary>
    private void ResetPickers()
    {
        _refreshing = true;

        try
        {
            FillChapters();
            _chapters.SelectedIndex = Library is { Chapters.Count: > 0 } ? 0 : -1;
            FillScenes();
            // 같은 경로를 명시적으로 다시 열어도 이전 선택과 초안을 물려받지 않는다.
            _shownLine = null;
            _draftLine = null;
            _currentLine = EpisodeLines.FirstOrDefault();
        }
        finally
        {
            _refreshing = false;
        }

        RefreshLibrary();
    }

    private void FillChapters() => _chapters.ItemsSource = Library?.Chapters.Select(c => c.Name).ToList() ?? [];

    private void FillScenes(string? keepScene = null, string? keepEpisode = null)
    {
        _scenes.ItemsSource = Chapter?.Scenes.Select(s => s.Name).ToList() ?? [];

        int kept = keepScene is null ? -1 : Chapter?.Scenes.ToList().FindIndex(s => s.Id == keepScene) ?? -1;
        _scenes.SelectedIndex = kept >= 0 ? kept : Chapter is { Scenes.Count: > 0 } ? 0 : -1;
        FillEpisodes(kept >= 0 ? keepEpisode : null);
    }

    private void FillEpisodes(string? keepEpisode = null)
    {
        _episodes.ItemsSource = Scene?.Episodes.Select(e => e.Missing ? $"{e.Title} · 대본에 없다" : e.Title).ToList() ?? [];

        int kept = keepEpisode is null ? -1 : Scene?.Episodes.ToList().FindIndex(e => e.Id == keepEpisode) ?? -1;
        _episodes.SelectedIndex = kept >= 0 ? kept : Scene is { Episodes.Count: > 0 } ? 0 : -1;
    }

    private void OnChapterPicked() => Picked(() => FillScenes());

    private void OnScenePicked() => Picked(() => FillEpisodes());

    private void OnEpisodePicked() => Picked(() => { });

    // 사람이 고르는 칸을 바꿨다 — 아래 칸을 다시 채우고 그 에피소드의 첫 줄로 간다(줄이 없으면 고른 줄이 없다).
    private void Picked(Action fill)
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;

        try
        {
            fill();
            _currentLine = EpisodeLines.FirstOrDefault();
        }
        finally
        {
            _refreshing = false;
        }

        RefreshLibrary();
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
        (string? chapter, string? scene, string? episode) = (Chapter?.Id, Scene?.Id, Episode?.Id);
        LibraryLine? before = _currentLine;

        _refreshing = true;

        try
        {
            FillChapters();
            int kept = chapter is null ? -1 : Library?.Chapters.ToList().FindIndex(c => c.Id == chapter) ?? -1;
            _chapters.SelectedIndex = kept >= 0 ? kept : Library is { Chapters.Count: > 0 } ? 0 : -1;
            FillScenes(kept >= 0 ? scene : null, episode);

            // 새로 읽은 줄 — 같은 파일의 같은 LineId(지금의 에피소드에서 먼저 찾는다).
            _currentLine = before is null ? null : Library?.StoryLines
                .Where(p => p.Line.Id == before.Id && p.Line.File.Script.Path == before.File.Script.Path)
                .OrderByDescending(p => SamePlace(p.Episode, p.Scene, p.Chapter))
                .Select(p => p.Line)
                .FirstOrDefault();
        }
        finally
        {
            _refreshing = false;
        }

        RefreshLibrary();
    }

    /// <summary>자리 막대를 지금에 맞추고 가운데를 다시 편다 — 「n/m줄」 · ↑↓ · 거르기의 수 · 찾은 줄 · 상태 줄.</summary>
    private void RefreshLibrary()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;

        try
        {
            // 거르기의 수 — 지금의 챕터에서.
            List<LibraryLine> range = [.. Chapter?.Scenes.SelectMany(s => s.Episodes).SelectMany(e => e.Lines) ?? []];
            RefreshTodo(range);
            RefreshChecks(range);

            int on = (_onlyWithKind.IsChecked == true ? 1 : 0) + (CheckFilterOn ? 1 : 0) + (TodoFilterOn ? Todos.Count : 0) + MarkFilterCount;
            _filterButton.Content = on > 0 ? $"거르기 {on} ▾" : "거르기 ▾";

            // 꺼져 있으면 물려받은 색 그대로 — Foreground에 null을 넣으면 글이 보이지 않는다.
            if (on > 0)
            {
                _filterButton.Foreground = Palette.Warning;
            }
            else
            {
                _filterButton.ClearValue(Button.ForegroundProperty);
            }

            StoryPlace? place = CurrentPlace;
            UpdateDisplayLabel();
            _locationPicker.IsEnabled = Library is not null;
            _locationPicker.Content = new TextBlock
            {
                Text = Chapter is null ? "에피소드 ▾" : $"{Chapter.Name} › {Scene?.Name} › {Episode?.Title} ▾",
                TextTrimming = TextTrimming.PrefixCharacterEllipsis,
            };
            ToolTip.SetTip(_locationPicker, $"{Chapter?.Name} › {Scene?.Name} › {Episode?.Title}");
            _lineCount.Content = place is not null ? $"{place.Index + 1}/{place.Episode.Lines.Count}줄 ▾"
                : Episode is { Missing: true } ? "대본에 없다"
                : $"—/{EpisodeLines.Count}줄 ▾";
            _lineCount.IsEnabled = EpisodeLines.Count > 0;
            _prevLine.IsEnabled = _nextLine.IsEnabled = Library is not null;

            _status.Text = Library switch
            {
                null => "대본 폴더를 연다(☰) — 위에서 챕터 · 장면 · 에피소드를 고르고 Space로 줄을 넘긴다",
                { Problems.Count: > 0 } => $"문제 {Library.Problems.Count}개 — {Library.Problems[0]}",
                _ => _session?.ComposeProblem ?? $"챕터 {Library.Chapters.Count}개 · 대사 {Library.LineCount}줄",
            };
            RefreshUndoButtons();
            RefreshSearch(open: false);
        }
        finally
        {
            _refreshing = false;
        }

        ShowSelectedLine();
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

        AddMarkBadge(second, line);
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

    // ── 넘기기 ─────────────────────────────────────────────────────────────

    /// <summary>지금 고른 줄의 이야기 속 자리 — 고른 에피소드의 것을 먼저. 고른 줄이 없으면 null.</summary>
    internal StoryPlace? CurrentPlace
        => Library is null || _currentLine is not { } line ? null
            : Library.StoryLines.FirstOrDefault(p => p.Line == line && SamePlace(p.Episode, p.Scene, p.Chapter))
              ?? Library.StoryLines.FirstOrDefault(p => p.Line == line);

    /// <summary>Space · R이 밟는 차례 — 이야기 차례, 거르기를 켰으면 걸린 줄만(고른 줄은 남긴다).</summary>
    private IReadOnlyList<StoryPlace> StepOrder()
        => Library is null ? []
            : FilterOn ? [.. Library.StoryLines.Where(p => p.Line == _currentLine || Passes(p.Line))]
            : Library.StoryLines;

    /// <summary>고른 줄이 없을 때 Space가 설 줄 — 고른 에피소드의 첫 줄(거르기를 켰으면 걸린 줄). 없으면 null.</summary>
    private LibraryLine? FirstLineHere() => StepOrder().FirstOrDefault(p => SamePlace(p.Episode, p.Scene, p.Chapter))?.Line;

    /// <summary>
    /// 다음(+1) · 앞(-1) 줄로 — Space · R · Alt+↓/↑ · ↑↓ 단추(§2.17 L1). 이야기 차례로 가며 에피소드 · 장면 · 챕터를 넘는다(고르는 칸이 따라간다).
    /// 거르기를 켰으면 걸린 줄만 밟는다. 고른 줄이 없으면 고른 에피소드의 첫 줄(앞이면 끝 줄)부터. 더 갈 데가 없으면 false.
    /// </summary>
    internal bool StepLine(int direction)
    {
        IReadOnlyList<StoryPlace> order = StepOrder();

        if (order.Count == 0)
        {
            return false;
        }

        if (CurrentPlace is { } now)
        {
            int at = IndexOf(order, now) + direction;
            return at >= 0 && at < order.Count && GoTo(order[at]);
        }

        // 고른 줄이 없다 — 고른 에피소드에서 시작한다(없으면 이야기의 처음 · 끝).
        int start = IndexOfFirst(order, p => SamePlace(p.Episode, p.Scene, p.Chapter), direction);

        if (start < 0)
        {
            start = direction > 0 ? 0 : order.Count - 1;
        }

        return GoTo(order[start]);
    }

    private static int IndexOf(IReadOnlyList<StoryPlace> order, StoryPlace place)
    {
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i] == place)
            {
                return i;
            }
        }

        return -1;
    }

    // 맞는 첫 자리(앞으로 가면 처음의 것, 뒤로 가면 마지막의 것).
    private static int IndexOfFirst(IReadOnlyList<StoryPlace> order, Func<StoryPlace, bool> match, int direction)
    {
        int found = -1;

        for (int i = 0; i < order.Count; i++)
        {
            if (match(order[i]))
            {
                found = i;

                if (direction > 0)
                {
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>이야기 속 자리로 간다 — 고르는 칸을 그 자리로 옮기고 그 줄을 고른다.</summary>
    private bool GoTo(StoryPlace place)
    {
        _refreshing = true;

        try
        {
            if (Chapter?.Id != place.Chapter.Id)
            {
                _chapters.SelectedIndex = Library!.Chapters.ToList().FindIndex(c => c.Id == place.Chapter.Id);
                FillScenes(place.Scene.Id, place.Episode.Id);
            }
            else if (Scene?.Id != place.Scene.Id)
            {
                _scenes.SelectedIndex = Chapter.Scenes.ToList().FindIndex(s => s.Id == place.Scene.Id);
                FillEpisodes(place.Episode.Id);
            }
            else if (Episode?.Id != place.Episode.Id)
            {
                _episodes.SelectedIndex = Scene!.Episodes.ToList().FindIndex(e => e.Id == place.Episode.Id);
            }

            _currentLine = place.Line;
        }
        finally
        {
            _refreshing = false;
        }

        RefreshLibrary();
        return true;
    }

    /// <summary>앞(-1)이나 뒤(+1)의, 켜 둔 종류의 커맨드가 있는 줄로 옮긴다(Alt+Shift+↑/↓) — 이야기 차례. 더 갈 데가 없으면 false.</summary>
    internal bool MoveToKindLine(int direction)
    {
        if (Library is null)
        {
            return false;
        }

        IReadOnlyList<StoryPlace> order = Library.StoryLines;
        IReadOnlySet<CommandKind> kinds = Kinds;
        int index = CurrentPlace is { } now ? IndexOf(order, now) : direction > 0 ? -1 : order.Count;

        for (int i = index + direction; i >= 0 && i < order.Count; i += direction)
        {
            if (kinds.Any(k => order[i].Line.Count(k) > 0))
            {
                return GoTo(order[i]);
            }
        }

        return false;
    }

    // ── 테스트 손잡이 ───────────────────────────────────────────────────────

    /// <summary>챕터를 Id로 고른 것과 같다 — 그 첫 줄로 간다. 없으면 false.</summary>
    internal bool SelectChapter(string chapterId)
    {
        int index = Library?.Chapters.ToList().FindIndex(c => c.Id == chapterId) ?? -1;
        _chapters.SelectedIndex = index;
        return index >= 0;
    }

    /// <summary>고른 챕터의 장면을 Id로 고른 것과 같다 — 그 첫 줄로 간다. 없으면 false.</summary>
    internal bool SelectScene(string sceneId)
    {
        int index = Chapter?.Scenes.ToList().FindIndex(s => s.Id == sceneId) ?? -1;
        _scenes.SelectedIndex = index;
        return index >= 0;
    }

    /// <summary>고른 장면의 에피소드를 Id로 고른 것과 같다 — 그 첫 줄로 간다. 없으면 false.</summary>
    internal bool SelectEpisode(string episodeId)
    {
        int index = Scene?.Episodes.ToList().FindIndex(e => e.Id == episodeId) ?? -1;
        _episodes.SelectedIndex = index;
        return index >= 0;
    }

    /// <summary>찾기 칸에 적은 것과 같다 — 찾은 줄이 바로 채워진다.</summary>
    internal void SearchFor(string text)
    {
        _search.Text = text;
        RefreshSearch(open: !string.IsNullOrWhiteSpace(text));
    }

    /// <summary>찾은 줄 가운데 그 LineId로 간 것과 같다(찾은 창이 닫힌다). 없으면 false.</summary>
    internal bool PickSearchResult(string lineId)
    {
        if (SearchResults.FirstOrDefault(p => p.Line.Id == lineId) is not { } place)
        {
            return false;
        }

        CloseSearch();
        return GoTo(place);
    }

    /// <summary>「n/m줄 ▾」의 목록에서 그 LineId를 고른 것과 같다. 지금의 에피소드에 없으면 false.</summary>
    internal bool PickEpisodeLine(string lineId)
    {
        FillEpisodeList();
        StoryPlace? place = (_episodeList.ItemsSource as IEnumerable<StoryPlace>)?.FirstOrDefault(p => p.Line.Id == lineId);
        return place is not null && GoTo(place);
    }

    internal void SetKinds(params CommandKind[] kinds)
    {
        foreach ((CommandKind kind, ToggleButton button) in _kindButtons)
        {
            button.IsChecked = kinds.Contains(kind);
        }
    }

    internal void SetOnlyWithKind(bool on) => _onlyWithKind.IsChecked = on;

    /// <summary>
    /// LineId로 줄을 고른다 — 지금의 에피소드 · 장면 · 챕터에서 먼저 찾고, 없으면 대본 전체에서. 고르는 칸이 그 자리로 간다. 없으면 false.
    /// </summary>
    internal bool SelectLine(string lineId)
    {
        StoryPlace? place = Library?.StoryLines
            .Where(p => p.Line.Id == lineId)
            .OrderByDescending(p => (SamePlace(p.Episode, p.Scene, p.Chapter) ? 4 : 0) + (p.Scene.Id == Scene?.Id ? 2 : 0) + (p.Chapter.Id == Chapter?.Id ? 1 : 0))
            .FirstOrDefault();

        return place is not null && GoTo(place);
    }
}
