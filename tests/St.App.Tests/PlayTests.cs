using System.Text.Json;
using Avalonia.Input;
using St.Authoring.Composing;
using St.Authoring.Playing;

namespace St.App.Tests;

/// <summary>
/// 「재생」(docs/PLAN.md §2.12 P-3) — 위의 「▶ 재생」과 F6이 고른 줄을 플레이어에서 튼다. 진짜 플레이어와 진짜 프로젝트는 쓰지 않는다 —
/// 프로젝트는 지어낸 폴더, 바깥(잠금 · 자리 · 프로세스)은 가짜다. 대본은 지어낸 것이다.
/// </summary>
public partial class PlayTests
{
    private const string Scene = "ch01_s01.yarn";

    private const string Head = "// 장면: 작업실 (s01)\n\n// 에피소드: 첫 출근\ntitle: ch01_s01_ep01\n---\n";

    private const string Dialogue = Head +
        "가람: 오늘부터 여기서 일하게 됐어요. #line:ln_a1\n" +
        "가람: 잘 부탁드립니다. #line:ln_a2\n" +
        "===\n";

    /// <summary>가짜 바깥 — 켜져 있는가 · 자리를 손으로 정하고, 켠 것을 적어 둔다.</summary>
    private sealed class FakeOutside : IPlayerOutside
    {
        public bool Running { get; set; }

        public string? Player { get; set; } = Path.Combine("C:", "지어낸 자리", "KedPlayer.exe");

        public List<IReadOnlyList<string>> Started { get; } = [];

        public bool IsRunning(string project) => Running;

        public string? FindPlayer(out string why)
        {
            why = Player is null ? "player.txt가 없다" : string.Empty;
            return Player;
        }

        public IStartedPlayer Start(string executable, IReadOnlyList<string> arguments)
        {
            Started.Add(arguments);
            return new FakeProcess();
        }
    }

    private sealed class FakeProcess : IStartedPlayer
    {
        public bool HasExited => false;
    }

    private sealed record Story(string Root, string DialogueFile, string Staging)
    {
        public string GameFile => Path.Combine(Root, "game", "story", "eunseol", Scene);

        public string RequestFile => Path.Combine(Root, PlayerLink.RequestFileName);

        public string? RequestedLine()
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(RequestFile));
            return document.RootElement.GetProperty("line").GetString();
        }
    }

    /// <summary>이야기 하나를 열어 둔 창 — 프로젝트 안이면 연출 층으로 열리고(합쳐 game/에 쓴다), 밖이면 그냥 대본 폴더다.</summary>
    private static MainWindow Open(out Story story, out FakeOutside outside, bool project = true, string script = Dialogue)
    {
        string root = Directory.CreateTempSubdirectory("st-play-ui-").FullName;
        string dialogue = Path.Combine(root, "stories", "eunseol", "exported", "yarn");
        story = new Story(root, Path.Combine(dialogue, Scene), Path.Combine(root, "stories", "eunseol", "staging"));
        Directory.CreateDirectory(dialogue);
        Directory.CreateDirectory(story.Staging);
        File.WriteAllText(story.DialogueFile, script);
        File.WriteAllText(Path.Combine(story.Staging, Scene), script);

        if (project)
        {
            File.WriteAllText(Path.Combine(root, ProjectFolder.FileName), "{ \"format\": \"ked-project/1\", \"name\": \"지어낸 작품\" }\n");
        }

        outside = new FakeOutside();
        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-play-ui-set-").FullName, "settings.json"));
        window.UsePlayer(outside);
        window.Show();
        window.OpenPath(story.Staging);
        return window;
    }

    [Fact]
    public void 꺼져_있으면_켜고_켜져_있으면_고른_줄로_보낸다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open(out Story story, out FakeOutside outside);

            Assert.True(window.PlayEnabled);
            Assert.StartsWith("F6", window.PlayTip);

            // 고른 줄이 없다 — 지금 에피소드의 첫 줄에서 켠다.
            PlayResult? started = window.Play();
            Assert.Equal(PlayOutcome.Started, started!.Outcome);
            Assert.Equal(new[] { "--project", story.Root, "--line", "line:ln_a1" }, Assert.Single(outside.Started));
            Assert.Equal("플레이어를 켰다 — line:ln_a1에서 시작한다", window.StatusLine);

            // 켜졌다 — 줄을 고르고 F6을 누르면 그 줄로 보낸다(글 칸에 적는 중에도 듣는다).
            outside.Running = true;
            Assert.True(window.SelectLine("ln_a2"));
            Assert.True(window.PressKey(Key.F6, inText: true));
            Assert.Equal("line:ln_a2", story.RequestedLine());
            Assert.Equal("플레이어에 보냈다 — line:ln_a2", window.StatusLine);
            Assert.Single(outside.Started);
            RenderShots.Save(window, "play");
        });
    }

    [Fact]
    public void 자리를_모르면_상태_줄에_알린다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open(out Story story, out FakeOutside outside);
            outside.Player = null;

            Assert.Equal(PlayOutcome.NoPlayer, window.Play()!.Outcome);
            Assert.StartsWith("플레이어를 찾지 못했다 — 플레이어(KedPlayer.exe)를 한 번 켜면 자리를 안다", window.StatusLine);
            Assert.Empty(outside.Started);
            Assert.False(File.Exists(story.RequestFile));
        });
    }

    [Fact]
    public void 프로젝트_밖의_대본에서는_단추가_꺼져_있고_까닭을_말한다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open(out Story story, out FakeOutside outside, project: false);
            outside.Running = true;

            Assert.False(window.PlayEnabled);
            Assert.StartsWith("프로젝트(ked-project.json이 있는 폴더) 안의 대본을 열면 켜진다", window.PlayTip);

            // F6을 눌러도 보내지 않는다 — 상태 줄이 까닭을 말한다.
            Assert.True(window.PressKey(Key.F6));
            Assert.Equal(PlayerLink.NotInProjectMessage, window.StatusLine);
            Assert.False(File.Exists(story.RequestFile));
            Assert.Empty(outside.Started);
        });
    }

    [Fact]
    public void 누르면_바깥에서_바뀐_대사를_먼저_들이고_합치지_못한_것이_있으면_알린다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open(out Story story, out FakeOutside outside);
            outside.Running = true;

            // 작가가 방금 줄을 더해 저장했다 — 창으로 돌아오지 않고 「재생」만 눌러도 game/에 들어가 있다.
            File.WriteAllText(story.DialogueFile, Dialogue.Replace("===\n", "가람: 새로 온 줄이에요. #line:ln_a3\n===\n"));
            Assert.True(window.Play()!.Ok);
            Assert.Contains("#line:ln_a3", File.ReadAllText(story.GameFile));
            Assert.Equal("플레이어에 보냈다 — line:ln_a1", window.StatusLine);

            // 누가 게임 yarn을 손으로 고쳤고 대사가 또 바뀌었다 — 그 장면은 game/에 들어가지 못한다. 보내되 알린다.
            File.WriteAllText(story.GameFile, File.ReadAllText(story.GameFile) + "// 손으로 고친 줄\n");
            File.WriteAllText(story.DialogueFile, Dialogue.Replace("===\n", "가람: 또 고친 줄이에요, 조금 더 길게. #line:ln_a3\n===\n"));
            Assert.True(window.Play()!.Ok);
            Assert.EndsWith("합치지 못한 것이 있다 — 플레이어는 옛 것을 튼다", window.StatusLine);
            Assert.StartsWith("플레이어에 보냈다 — line:ln_a1", window.StatusLine);
        });
    }

    [Fact]
    public void 목록에_줄이_없으면_이야기의_처음부터_튼다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open(out Story story, out FakeOutside outside, script: Head + "===\n");
            Assert.Null(window.SelectedLine);
            Assert.Empty(window.StepLines);

            Assert.Equal(PlayOutcome.Started, window.Play()!.Outcome);
            Assert.Equal(new[] { "--project", story.Root, "--story", "eunseol" }, Assert.Single(outside.Started));
            Assert.Equal("플레이어를 켰다 — 이야기 eunseol의 처음부터 튼다", window.StatusLine);
        });
    }
    [Fact]
    public void Workflow_두_줄_앞과_지정점_재생은_편집_줄을_유지한다()
    {
        HeadlessUi.Run(() =>
        {
            string four = Dialogue.Replace("===", "가람: 셋 #line:ln_a3\n가람: 넷 #line:ln_a4\n===");
            MainWindow window = Open(out Story story, out FakeOutside outside, script: four);
            outside.Running = true;
            Assert.Equal(PlayOutcome.NoTarget, window.Play(MainWindow.PlaybackStart.Marker)!.Outcome);
            Assert.False(File.Exists(story.RequestFile));
            window.SetMarker(window.SelectedLine);
            Assert.True(window.SelectLine("ln_a4"));
            Assert.True(window.PressKey(Key.F6, KeyModifiers.Shift));
            Assert.Equal("line:ln_a2", story.RequestedLine());
            Assert.True(window.PressKey(Key.F6, KeyModifiers.Control));
            Assert.Equal("line:ln_a1", story.RequestedLine());
            Assert.Equal("ln_a4", window.SelectedLine!.Id);
            Assert.True(window.PressKey(Key.F6));
            Assert.Equal("line:ln_a4", story.RequestedLine());
            window.Close();
        });
    }
}
