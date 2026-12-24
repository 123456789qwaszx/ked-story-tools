using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Input;
using Ked.Presentation.Core;
using St.Authoring.Reading;

namespace St.App.Tests;

/// <summary>
/// 위쪽의 자리 막대(docs/PLAN.md §2.23) — 챕터 / 장면 / 에피소드를 고르고, 「n/m줄」로 줄을 고르고, 찾고, 거른다.
/// Space · R은 이야기 차례로 에피소드 · 장면 · 챕터를 넘어간다(§2.17 L1).
/// </summary>
public class NavigationTests
{
    // 지어낸 대본 — 챕터 둘, 첫 챕터에 장면 둘(첫 장면에 에피소드 둘).
    private const string Stage =
        "// 장면: 무대 (stage)\n\n// 에피소드: 막이 오른다\ntitle: ch01_stage_01\n---\n" +
        "<<at start shot_zoom 1.2 0.4s>>\n가: 하나 #line:a1\n나: 둘 #line:a2\n===\n\n" +
        "// 에피소드: 갈래\ntitle: ch01_stage_01a\n---\n<<at start face s1 3>>\n다: 셋 #line:a3\n===\n";

    private const string Lobby = "// 장면: 로비 (lobby)\n\ntitle: ch01_lobby_01\n---\n라: 넷 #line:b1\n===\n";

    private const string Hall = "// 장면: 대전당 (hall)\n\ntitle: ch02_hall_01\n---\n<<at start face s1 3>>\n마: 다섯 하나 #line:c1\n===\n";

    private const string First = """
        {
          "ChapterId": "ch01", "DisplayName": "1편",
          "Nodes": [
            { "EpisodeId": "ch01_stage_01", "Title": "막이 오른다", "DialogueEntryId": "ch01_stage_01", "SceneId": "stage" },
            { "EpisodeId": "ch01_stage_01a", "Title": "갈래", "DialogueEntryId": "ch01_stage_01a", "SceneId": "stage" },
            { "EpisodeId": "ch01_lobby_01", "Title": "로비에서", "DialogueEntryId": "ch01_lobby_01", "SceneId": "lobby" }
          ]
        }
        """;

    private const string Second = """
        {
          "ChapterId": "ch02", "DisplayName": "2편",
          "Nodes": [ { "EpisodeId": "ch02_hall_01", "Title": "대전당", "DialogueEntryId": "ch02_hall_01", "SceneId": "hall" } ]
        }
        """;

    private static MainWindow Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-nav-").FullName;
        Directory.CreateDirectory(Path.Combine(dir, "yarn"));
        File.WriteAllText(Path.Combine(dir, "ch01.progression.json"), First);
        File.WriteAllText(Path.Combine(dir, "ch02.progression.json"), Second);
        File.WriteAllText(Path.Combine(dir, "yarn", "ch01_stage.yarn"), Stage);
        File.WriteAllText(Path.Combine(dir, "yarn", "ch01_lobby.yarn"), Lobby);
        File.WriteAllText(Path.Combine(dir, "yarn", "ch02_hall.yarn"), Hall);

        string settings = Path.Combine(Directory.CreateTempSubdirectory("st-nav-set-").FullName, "settings.json");
        MainWindow window = new(settings);
        Settings.Add(window, settings);
        window.Show();
        window.OpenPath(dir);
        return window;
    }

    private static string? Shown(MainWindow window) => window.ShownOutline?.Line.LineId;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MainWindow, string> Settings = [];

    private static string SettingsOf(MainWindow window) => Settings.TryGetValue(window, out string? path) ? path : throw new InvalidOperationException();

    [Fact]
    public void Space는_이야기_차례로_에피소드_장면_챕터를_넘어가고_R은_거꾸로_가며_고르는_칸이_따라온다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();

            // 열자마자 첫 줄이다. Space는 다음 줄부터 밟는다.
            Assert.False(window.PressKey(Key.R));
            Assert.Equal("line:a1", Shown(window));
            Assert.Equal("1/2줄 ▾", window.LineCountText);

            Assert.True(window.PressKey(Key.Space));
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:a3", Shown(window));
            Assert.Equal("갈래", window.Episode!.Title);
            Assert.Equal("1/1줄 ▾", window.LineCountText);

            // 장면을 넘는다 — 고르는 칸이 따라온다.
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:b1", Shown(window));
            Assert.Equal("lobby", window.Scene!.Id);
            RenderShots.Save(window, "l1-next-scene");

            // 챕터를 넘는다.
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:c1", Shown(window));
            Assert.Equal("ch02", window.Chapter!.Id);
            Assert.False(window.PressKey(Key.Space));

            // R은 거꾸로 — 챕터 · 장면을 되짚는다.
            Assert.True(window.PressKey(Key.R));
            Assert.Equal("line:b1", Shown(window));
            Assert.Equal("ch01", window.Chapter!.Id);
            Assert.True(window.PressKey(Key.Up, KeyModifiers.Alt));
            Assert.Equal("line:a3", Shown(window));
            Assert.Equal("stage", window.Scene!.Id);
            window.Close();
        });
    }

    [Fact]
    public void 챕터_장면_에피소드를_고르면_그_첫_줄로_가고_n_m줄의_목록에서_줄을_고른다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();

            Assert.True(window.SelectChapter("ch02"));
            Assert.Equal("line:c1", Shown(window));
            Assert.Equal("hall", window.Scene!.Id);

            Assert.True(window.SelectChapter("ch01"));
            Assert.Equal("line:a1", Shown(window));
            Assert.True(window.SelectScene("lobby"));
            Assert.Equal("line:b1", Shown(window));
            Assert.True(window.SelectScene("stage"));
            Assert.True(window.SelectEpisode("ch01_stage_01a"));
            Assert.Equal("line:a3", Shown(window));

            // 「n/m줄 ▾」 — 그 에피소드의 줄만.
            Assert.True(window.SelectEpisode("ch01_stage_01"));
            Assert.Equal(new[] { "a1", "a2" }, window.EpisodeLines.Select(l => l.Id));
            Assert.True(window.PickEpisodeLine("a2"));
            Assert.Equal("line:a2", Shown(window));
            Assert.Equal("2/2줄 ▾", window.LineCountText);
            Assert.False(window.PickEpisodeLine("b1"));
            RenderShots.Save(window, "p1-location-bar");
            window.Close();
        });
    }

    [Fact]
    public void 거르기를_켜면_Space와_R이_걸린_줄만_밟고_단추에_켠_수가_선다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            Assert.Equal("거르기 ▾", window.FilterText);

            // 표정이 있는 줄만 — a3 · c1.
            window.SetKinds(CommandKind.Expression);
            window.SetOnlyWithKind(true);
            Assert.True(window.FilterOn);
            Assert.Equal("거르기 1 ▾", window.FilterText);
            // 거르기에 들지 않는 현재 줄도 이동의 기준으로 남는다.
            Assert.Equal(new[] { "a1", "a3", "c1" }, window.StepLines.Select(l => l.Id));

            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:a3", Shown(window));
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:c1", Shown(window));
            Assert.False(window.PressKey(Key.Space));
            Assert.True(window.PressKey(Key.R));
            Assert.Equal("line:a3", Shown(window));

            // 걸리지 않는 줄을 골라도 그 줄은 남는다 — 그 앞뒤로 걸린 줄을 밟는다.
            window.SetOnlyWithKind(false);
            Assert.True(window.SelectLine("b1"));
            window.SetOnlyWithKind(true);
            Assert.Equal(new[] { "a3", "b1", "c1" }, window.StepLines.Select(l => l.Id));
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:c1", Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 찾기의_범위는_에피소드_장면_챕터_전체이고_설정에_남는다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            string settings = SettingsOf(window);
            Assert.True(window.SelectLine("a1"));

            // 「하나」 — a1(1편)과 c1(2편). 처음 범위는 챕터.
            window.SearchFor("하나");
            Assert.Equal(new[] { "a1" }, window.SearchResults.Select(p => p.Line.Id));
            window.SetScope(SearchScope.All);
            Assert.Equal(new[] { "a1", "c1" }, window.SearchResults.Select(p => p.Line.Id));
            RenderShots.Save(window, "p1-search");

            // 다른 챕터의 줄로 — 고르는 칸이 따라간다.
            Assert.True(window.PickSearchResult("c1"));
            Assert.Equal("ch02", window.Chapter!.Id);

            window.SearchFor("넷");
            window.SetScope(SearchScope.Episode);
            Assert.Empty(window.SearchResults);
            window.SetScope(SearchScope.Scene);
            Assert.Empty(window.SearchResults);
            window.SetScope(SearchScope.All);
            Assert.Equal(new[] { "b1" }, window.SearchResults.Select(p => p.Line.Id));
            window.Close();

            Assert.Equal(SearchScope.All, St.Authoring.Settings.ToolSettings.Load(settings).ListScope);
        });
    }

    [Fact]
    public void 찾기_칸에서_Enter는_첫_줄로_가고_Esc는_창을_닫으며_Space는_줄을_넘기지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            Assert.True(window.SelectLine("a1"));
            Assert.True(window.PressKey(Key.F, KeyModifiers.Control));
            Assert.True(window.SearchBox.IsFocused);

            window.SearchFor("넷");
            window.SetScope(SearchScope.All);
            Assert.True(window.SearchOpen);

            // 글 칸에서는 Space가 줄을 넘기지 않는다.
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Assert.Equal("line:a1", Shown(window));

            window.SearchFor("넷");
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.Equal("line:b1", Shown(window));
            Assert.False(window.SearchOpen);

            window.SearchFor("다섯");
            Assert.True(window.SearchOpen);
            window.SearchBox.Focus();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(window.SearchOpen);
            Assert.Equal("line:b1", Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 버튼에_포커스가_있어도_Space는_줄을_넘기고_위아래_단추도_넘긴다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            Assert.True(window.SelectLine("a1"));

            var camera = window.KindButton(CommandKind.Camera);
            window.NextLineButton.Focus();
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");

            Assert.Equal("line:a2", Shown(window));
            Assert.True(camera.IsChecked);

            window.KeyPress(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
            window.KeyRelease(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
            Assert.Equal("line:a1", Shown(window));

            window.NextLineButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Assert.Equal("line:a2", Shown(window));
            window.PrevLineButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Assert.Equal("line:a1", Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 표시_메뉴에서_종류로_줄_보기를_바꾼다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            Assert.True(window.SelectLine("a1"));

            var display = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content is string t && t.StartsWith("표시 "));
            display.Flyout!.ShowAt(display);
            NarrowTests.Settle(window);
            Avalonia.Controls.Primitives.ToggleButton camera = window.KindButton(CommandKind.Camera);
            Assert.True(camera.IsEffectivelyVisible);

            camera.IsChecked = false;
            Assert.Equal(0, window.ShownOutline!.ShownCommands);
            camera.IsChecked = true;
            Assert.Equal(1, window.ShownOutline!.ShownCommands);
            RenderShots.Save(window, "l4-kinds-center");
            window.Close();
        });
    }

    [Fact]
    public void 상단_경로_설정은_선택한_줄과_무관하게_창을_다시_열어도_유지된다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            Assert.True(window.SelectLine("a2"));
            string path = SettingsOf(window);
            Assert.True(window.CompactNavigation);
            var settings = window.ShowSettings(SettingsTab.Other);
            NarrowTests.Settle(window);
            var style = settings.GetVisualDescendants().OfType<ComboBox>().Single();
            style.SelectedIndex = 1;
            foreach (int width in new[] { 420, 1600 })
            {
                window.Width = width;
                NarrowTests.Settle(window);
                Assert.False(window.CompactNavigation);
                var pickers = window.GetVisualDescendants().OfType<ComboBox>()
                    .Where(c => c.IsEffectivelyVisible)
                    .Select(c => Avalonia.Automation.AutomationProperties.GetName(c));
                Assert.Subset(pickers.ToHashSet(), new HashSet<string?> { "챕터", "장면", "에피소드" });
                Assert.Equal("line:a2", Shown(window));
                Assert.False(window.SearchBox.IsVisible);
            }
            settings.Close();
            window.Close();
            MainWindow again = new(path) { Width = 420 };
            again.Show();
            NarrowTests.Settle(again);
            Assert.False(again.CompactNavigation);
            var reopened = again.ShowSettings(SettingsTab.Other);
            NarrowTests.Settle(again);
            reopened.GetVisualDescendants().OfType<ComboBox>().Single().SelectedIndex = 0;
            Assert.True(again.CompactNavigation);
            again.Close();
        });
    }

    [Fact]
    public void 좁은_창에서_경로로_챕터를_넘고_표시를_바꿔도_넓은_창에_같은_선택이_남는다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            window.Width = 420;
            NarrowTests.Settle(window);
            Assert.True(window.SelectLine("a1"));
            NarrowTests.Settle(window);
            Button location = window.GetVisualDescendants().OfType<Button>().First(b =>
                b.IsEffectivelyVisible && b.Content is TextBlock t && t.Text?.Contains("막이 오른다") == true);
            var flyout = Assert.IsType<Flyout>(location.Flyout);
            flyout.ShowAt(location);
            NarrowTests.Settle(window);
            var scroll = Assert.IsType<ScrollViewer>(flyout.Content);
            var chapters = Assert.IsType<StackPanel>(scroll.Content);
            var chapter = Assert.IsType<Expander>(chapters.Children[1]);
            chapter.IsExpanded = true;
            var scenes = Assert.IsType<StackPanel>(chapter.Content);
            var scene = Assert.IsType<Expander>(scenes.Children[0]);
            scene.IsExpanded = true;
            NarrowTests.Settle(window);
            var episodes = Assert.IsType<StackPanel>(scene.Content);
            var episode = Assert.IsType<Button>(episodes.Children[0]);
            episode.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            NarrowTests.Settle(window);
            Assert.Equal("line:c1", Shown(window));

            Button display = window.GetVisualDescendants().OfType<Button>().First(b =>
                b.IsEffectivelyVisible && b.Content is string title && title.StartsWith("표시 "));
            display.Flyout!.ShowAt(display);
            NarrowTests.Settle(window);
            var camera = window.KindButton(CommandKind.Camera);
            Assert.True(camera.IsEffectivelyVisible);
            camera.IsChecked = false;
            display.Flyout.Hide();
            NarrowTests.Settle(window);
            window.Width = 1080;
            NarrowTests.Settle(window);
            Assert.True(window.CompactNavigation);
            display.Flyout.ShowAt(display);
            NarrowTests.Settle(window);
            Assert.True(camera.IsEffectivelyVisible);
            Assert.False(camera.IsChecked);
            Assert.Equal("line:c1", Shown(window));
            window.Close();
        });
    }

    [Theory]
    [InlineData(420)]
    [InlineData(1100)]
    public void 대사_표시는_양쪽_폭에서_종류와_독립이며_번호는_에피소드의_순번이다(int width)
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            window.Width = width;
            window.Height = 760;
            window.SetContinuousView(true);
            NarrowTests.Settle(window);
            IEnumerable<string?> Texts() => window.LineScroll.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);
            Assert.Equal("line:a1", Shown(window));
            Assert.Contains("001", Texts());
            Assert.Contains("002", Texts());
            Assert.Contains("가", Texts());
            Assert.NotEmpty(window.BodyAddLinkText);
            Assert.Contains(Texts(), t => t?.Contains("카메라") == true);
            var button = window.GetVisualDescendants().OfType<Button>().Single(b =>
                b.IsEffectivelyVisible && b.Content is string label && (label.StartsWith("표시 ") || label.StartsWith("대사 표시")));
            var flyout = Assert.IsType<Flyout>(button.Flyout);
            flyout.ShowAt(button);
            NarrowTests.Settle(window);
            var panel = Assert.IsType<StackPanel>(flyout.Content);
            var options = panel.GetVisualDescendants().OfType<CheckBox>().ToList();
            foreach (string name in new[] { "화자", "연출 요약", "연출 추가 링크", "줄 번호", "원본 정보" })
            {
                var option = options.Single(c => Equals(c.Content, name));
                option.IsChecked = name == "원본 정보";
            }
            flyout.Hide();
            NarrowTests.Settle(window);
            Assert.DoesNotContain("001", Texts());
            Assert.DoesNotContain("가", Texts());
            Assert.DoesNotContain(Texts(), t => t?.Contains("카메라") == true);
            Assert.Contains(Texts(), t => t?.Contains(".yarn") == true);
            Assert.Empty(window.BodyAddLinkText);
            Assert.True(window.AddLinkEnabled);
            Assert.Contains(CommandKind.Camera, window.TimelineTracks);
            string settings = SettingsOf(window);
            window.Close();
            MainWindow again = new(settings);
            again.Show();
            NarrowTests.Settle(again);
            Assert.Empty(again.BodyAddLinkText);
            Assert.True(again.AddLinkEnabled);
            again.Close();
        });
    }
}
