using Avalonia.Headless;
using Avalonia.Input;
using Ked.Presentation.Core;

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

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-nav-set-").FullName, "settings.json"));
        window.Show();
        window.OpenPath(dir);
        return window;
    }

    private static string? Shown(MainWindow window) => window.ShownOutline?.Line.LineId;

    [Fact]
    public void Space는_이야기_차례로_에피소드_장면_챕터를_넘어가고_R은_거꾸로_간다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open();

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

            // a2(커맨드가 없다)를 건너 a3, 그다음은 이 장면의 목록 끝이다.
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:a3", Shown(window));
            Assert.False(window.PressKey(Key.Space));
            Assert.Equal("stage", window.Scene!.Id);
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
}
