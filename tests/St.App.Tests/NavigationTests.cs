using Avalonia.Headless;
using Avalonia;
using Avalonia.Input;
using Ked.Presentation.Core;
using St.Authoring.Reading;

namespace St.App.Tests;

/// <summary>Space · R로 줄을 넘긴다(docs/PLAN.md §2.17 L1) — 이야기 차례로 에피소드 · 장면 · 챕터를 넘어간다.</summary>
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
    public void Space는_이야기_차례로_에피소드_장면_챕터를_넘어가고_R은_거꾸로_간다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            window.SetScope(SearchScope.Scene);

            // 고른 줄이 없으면 목록의 첫 줄.
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:a1", Shown(window));
            Assert.Equal("1편  ›  무대  ›  막이 오른다  ·  1/2줄", window.PlaceText);

            Assert.True(window.PressKey(Key.Space));
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:a3", Shown(window));
            Assert.Equal("1편  ›  무대  ›  갈래  ·  1/1줄", window.PlaceText);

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
    public void 접어_둔_에피소드에_들어가면_편다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            window.ToggleEpisode("ch01_stage_01a");
            Assert.True(window.SelectLine("a2"));

            Assert.True(window.PressKey(Key.Space));

            Assert.Equal("line:a3", Shown(window));
            Assert.False(window.IsCollapsed("ch01_stage_01a"));
            window.Close();
        });
    }

    [Fact]
    public void 에피소드_하나만_보고_있으면_다음_에피소드로_옮겨_본다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            window.SetScope(SearchScope.Scene);
            Assert.True(window.SelectEpisode("ch01_stage_01"));
            Assert.True(window.SelectLine("a2"));

            Assert.True(window.PressKey(Key.Space));

            Assert.Equal("line:a3", Shown(window));
            Assert.Equal("ch01_stage_01a", window.Episode!.Id);
            window.Close();
        });
    }

    [Fact]
    public void 목록을_좁혀_두었으면_목록에_선_줄_사이만_오간다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            window.SetOnlyWithKind(true);
            Assert.True(window.ListNarrowed);
            Assert.True(window.SelectLine("a1"));

            // a2 · b1(커맨드가 없다)를 건너 a3, 그다음은 이 챕터의 목록 끝이다 — 다음 챕터(c1)로 넘어가지 않는다.
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:a3", Shown(window));
            Assert.False(window.PressKey(Key.Space));
            Assert.Equal("ch01", window.Chapter!.Id);
            window.Close();
        });
    }

    [Fact]
    public void 버튼에_포커스가_있어도_Space는_줄을_넘기고_글_칸에서는_넘기지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            Assert.True(window.SelectLine("a1"));

            var camera = window.KindButton(CommandKind.Camera);
            camera.Focus();
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");

            Assert.Equal("line:a2", Shown(window));
            Assert.True(camera.IsChecked);

            window.KeyPress(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
            window.KeyRelease(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
            Assert.Equal("line:a1", Shown(window));

            window.SearchBox.Focus();
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Assert.Equal("line:a1", Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 챕터_범위에서는_장면_머리를_달아_모두_펼치고_다음_챕터로_넘어가면_챕터_칸이_따라온다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();

            Assert.Equal(SearchScope.Chapter, window.Scope);
            Assert.Equal((true, false), window.PickersShown);
            Assert.Equal(
                new[] { "장면:무대", "에피소드:막이 오른다", "에피소드:갈래", "장면:로비", "에피소드:로비에서" },
                window.ListedHeaders);
            Assert.Equal("4줄 / 이 챕터 4줄 · 장면 2/2", window.ListCountText);
            RenderShots.Save(window, "l2-chapter");

            // 찾는 말은 챕터의 모든 장면에서 — 맞는 줄이 없는 장면은 빠진다.
            window.SearchFor("넷");
            Assert.Equal(new[] { "b1" }, window.ListedLines.Select(l => l.Id));
            Assert.Equal(new[] { "장면:로비", "에피소드:로비에서" }, window.ListedHeaders);
            window.SearchFor(string.Empty);

            // 장면의 머리를 접는다 — Space로 들어가면 편다.
            window.ToggleScene("ch01", "lobby");
            Assert.True(window.IsSceneCollapsed("ch01", "lobby"));
            Assert.DoesNotContain(window.VisibleLines, l => l.Id == "b1");
            Assert.True(window.SelectLine("a3"));
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:b1", Shown(window));
            Assert.False(window.IsSceneCollapsed("ch01", "lobby"));

            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:c1", Shown(window));
            Assert.Equal("ch02", window.Chapter!.Id);
            Assert.Equal(new[] { "장면:대전당", "에피소드:대전당" }, window.ListedHeaders);
            window.Close();
        });
    }

    [Fact]
    public void 전체_범위에서는_챕터_머리까지_달고_모든_챕터에서_찾는다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            window.SetScope(SearchScope.All);

            Assert.Equal((false, false), window.PickersShown);
            Assert.Equal(new[] { "a1", "a2", "a3", "b1", "c1" }, window.ListedLines.Select(l => l.Id));
            Assert.Equal("챕터:1편", window.ListedHeaders[0]);
            Assert.Contains("챕터:2편", window.ListedHeaders);
            Assert.Equal("5줄 / 전체 5줄 · 장면 3/3", window.ListCountText);

            window.SearchFor("하나");
            Assert.Equal(new[] { "a1", "c1" }, window.ListedLines.Select(l => l.Id));
            Assert.Equal(new[] { "챕터:1편", "장면:무대", "에피소드:막이 오른다", "챕터:2편", "장면:대전당", "에피소드:대전당" }, window.ListedHeaders);
            RenderShots.Save(window, "l2-all-search");

            // 좁힌 목록에서는 찾은 것 사이를 넘긴다 — 챕터를 건너서도.
            Assert.True(window.SelectLine("a1"));
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:c1", Shown(window));

            window.ToggleChapter("ch01");
            Assert.Equal(new[] { "c1" }, window.VisibleLines.Select(l => l.Id));
            window.Close();
        });
    }

    [Fact]
    public void 범위를_바꿔도_고른_줄은_그대로이고_범위는_설정에_남는다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            Assert.True(window.SelectLine("b1"));

            // 장면 범위로 — 고르는 칸이 그 줄의 장면으로 옮겨 간다.
            window.SetScope(SearchScope.Scene);
            Assert.Equal((true, true), window.PickersShown);
            Assert.Equal("lobby", window.Scene!.Id);
            Assert.Equal("line:b1", Shown(window));

            window.SetScope(SearchScope.All);
            Assert.Equal("line:b1", Shown(window));
            window.Close();

            Assert.Equal(SearchScope.All, St.Authoring.Settings.ToolSettings.Load(SettingsOf(window)).ListScope);
        });
    }

    [Fact]
    public void 목록_칸은_F3으로_접히고_Ctrl_F로_펴지며_접어도_Space로_넘기고_접힘과_폭을_기억한다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            string settings = SettingsOf(window);
            window.SetSideWidths(300, 0);
            Assert.True(window.SelectLine("a1"));

            Assert.True(window.PressKey(Key.F3));
            Assert.False(window.LibraryOpen);
            Assert.Equal(300, window.LibraryWidth);

            // 접어도 왼쪽에 좁은 띠가 남는다.
            window.UpdateLayout();
            Assert.True(window.LibraryStripShown);
            Assert.Equal(St.App.Views.SidePanel.StripWidth, window.ActualWidths.Library);

            // 접어도 고른 줄은 그대로이고 Space로 넘긴다 — 가운데 머리가 자리를 보인다.
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:a2", Shown(window));
            Assert.Equal("1편  ›  무대  ›  막이 오른다  ·  2/2줄", window.PlaceText);
            RenderShots.Save(window, "l3-folded");
            window.Close();

            St.Authoring.Settings.WindowLayout layout = St.Authoring.Settings.ToolSettings.Load(settings).Window!;
            Assert.True(layout.LibraryClosed);
            Assert.Equal(300, layout.Left);

            MainWindow again = new(settings);
            again.Show();
            Assert.False(again.LibraryOpen);

            // Ctrl+F는 펴며 찾기 칸에 들어간다.
            Assert.True(again.PressKey(Key.F, KeyModifiers.Control));
            Assert.True(again.LibraryOpen);
            Assert.Equal(300, again.LibraryWidth);
            Assert.True(again.SearchBox.IsFocused);

            Assert.True(again.PressKey(Key.F3, inText: true));
            Assert.False(again.LibraryOpen);

            // 띠를 누르면 펴고, 칸 머리의 ‹로 접는다.
            again.ClickLibraryFold(strip: true);
            Assert.True(again.LibraryOpen);
            Assert.False(again.LibraryStripShown);
            again.ClickLibraryFold(strip: false);
            Assert.False(again.LibraryOpen);
            again.Close();
        });
    }

    [Fact]
    public void 종류_단추는_가운데_머리에_서서_목록을_접어도_줄_보기를_바꾼다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            Assert.True(window.SelectLine("a1"));
            window.SetLibraryOpen(false);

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
    public void 커맨드_칸도_F4와_머리의_접기로_접히고_오른쪽에_띠가_남으며_기억한다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            string settings = SettingsOf(window);

            // 속성을 오른쪽 칸에 둔다(처음 자리는 아래 칸 — §2.20).
            window.SetInspectorAtBottom(false);
            Assert.True(window.SelectLine("a1"));
            window.SetSideWidths(0, 360);

            Assert.True(window.PressKey(Key.F4));
            Assert.False(window.InspectorOpen);
            window.UpdateLayout();
            Assert.True(window.InspectorStripShown);
            Assert.Equal(St.App.Views.SidePanel.StripWidth, window.ActualWidths.Inspector);
            Assert.Equal(360, window.SideWidths.Right);

            window.SetLibraryOpen(false);
            RenderShots.Save(window, "l3-both-folded");
            window.Close();

            St.Authoring.Settings.WindowLayout layout = St.Authoring.Settings.ToolSettings.Load(settings).Window!;
            Assert.True(layout.InspectorClosed);
            Assert.Equal(360, layout.Right);

            MainWindow again = new(settings);
            again.Show();
            Assert.False(again.InspectorOpen);
            again.ClickInspectorFold(strip: true);
            Assert.True(again.InspectorOpen);
            Assert.Equal(360, again.SideWidths.Right);
            again.ClickInspectorFold(strip: false);
            Assert.False(again.InspectorOpen);
            again.Close();
        });
    }

    [Fact]
    public void 칸마다_최소_폭이_있어_가름대를_끌어도_그보다_좁아지지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();
            window.SetInspectorAtBottom(false);
            window.Width = 1600;
            window.Height = 900;
            window.UpdateLayout();

            Assert.Equal((240d, 320d, 240d, 200d), window.MinWidths);

            // 최소보다 좁은 폭은 받지 않는다.
            window.SetSideWidths(300, 300);
            window.SetSideWidths(100, 200);
            Assert.Equal((300d, 300d), window.SideWidths);

            // 목록 곁의 가름대를 왼쪽 끝까지 끈다 — 목록은 최소 폭에서 멈춘다.
            Drag(window, window.Splitter(0), -400);
            Assert.Equal(240, window.ActualWidths.Library, 0);

            // 커맨드 칸 곁의 가름대(커맨드 칸의 왼쪽)를 오른쪽 끝까지 — 커맨드 칸이 최소 폭에서 멈춘다.
            Drag(window, window.Splitter(1), +600);
            Assert.Equal(240, window.ActualWidths.Inspector, 0);

            // 접으면 최소 폭이 풀려 띠만 남고, 펴면 돌아온다.
            window.SetLibraryOpen(false);
            Assert.Equal(0, window.MinWidths.Library);
            window.SetLibraryOpen(true);
            Assert.Equal(240, window.MinWidths.Library);
            window.Close();
        });
    }

    private static void Drag(MainWindow window, Avalonia.Controls.GridSplitter splitter, double dx)
    {
        // 헤드리스는 한 장을 그려야 눌린 자리를 찾는다(hit test).
        window.UpdateLayout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Avalonia.Point start = new Avalonia.Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2).Transform(splitter.TransformToVisual(window)!.Value);
        window.MouseDown(start, MouseButton.Left);

        for (int i = 1; i <= 10; i++)
        {
            window.MouseMove(new Avalonia.Point(start.X + dx * i / 10, start.Y));
        }

        window.MouseUp(new Avalonia.Point(start.X + dx, start.Y), MouseButton.Left);
        window.UpdateLayout();
    }
}
