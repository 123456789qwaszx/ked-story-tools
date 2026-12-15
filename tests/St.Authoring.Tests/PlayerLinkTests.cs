using System.Text.Json;
using St.Authoring.Composing;
using St.Authoring.Playing;
using St.Authoring.Scripts;
using St.Cli;

namespace St.Authoring.Tests;

/// <summary>
/// 「재생」의 차례(docs/PLAN.md §2.12 P-3 · 런타임 docs/PLAN_player.md §5.5) — 켜져 있으면 요청 파일을, 꺼져 있으면 자리를 읽어 켠다.
/// 진짜 플레이어와 진짜 프로젝트는 쓰지 않는다 — 프로젝트는 지어낸 폴더, 바깥(잠금 · 자리 · 프로세스)은 가짜다.
/// 진짜 바깥(<see cref="PlayerOutside"/>)은 지어낸 폴더의 파일로 잠금과 자리만 본다 — 프로세스는 켜지 않는다.
/// </summary>
public class PlayerLinkTests
{
    private const string Line = "line:mm01_012";

    /// <summary>가짜 바깥 — 켜져 있는가 · 자리를 손으로 정하고, 켠 것을 적어 둔다.</summary>
    private sealed class FakeOutside : IPlayerOutside
    {
        public bool Running { get; set; }

        public string? Player { get; set; } = Path.Combine("C:", "지어낸 자리", "KedPlayer.exe");

        public Exception? StartFails { get; set; }

        public List<(string Executable, IReadOnlyList<string> Arguments, FakeProcess Process)> Started { get; } = [];

        public bool IsRunning(string project) => Running;

        public string? FindPlayer(out string why)
        {
            why = Player is null ? "player.txt가 없다" : string.Empty;
            return Player;
        }

        public IStartedPlayer Start(string executable, IReadOnlyList<string> arguments)
        {
            if (StartFails is not null)
            {
                throw StartFails;
            }

            FakeProcess process = new();
            Started.Add((executable, arguments, process));
            return process;
        }
    }

    private sealed class FakeProcess : IStartedPlayer
    {
        public bool HasExited { get; set; }
    }

    /// <summary>지어낸 프로젝트 — 프로젝트 파일과 이야기 하나의 연출 층 폴더.</summary>
    private sealed class Project
    {
        public Project(bool projectFile = true)
        {
            Root = Directory.CreateTempSubdirectory("st-play-").FullName;

            if (projectFile)
            {
                File.WriteAllText(Path.Combine(Root, ProjectFolder.FileName), "{ \"format\": \"ked-project/1\", \"name\": \"지어낸 작품\" }\n");
            }

            Directory.CreateDirectory(Staging = Path.Combine(Root, "stories", "moon_market", "staging"));
        }

        public string Root { get; }

        public string Staging { get; }

        public string RequestFile => Path.Combine(Root, PlayerLink.RequestFileName);

        public string LockFile => Path.Combine(Root, PlayerLink.LockFileName);

        /// <summary>요청 파일의 그 칸 — 파일이 없거나 칸이 없으면 null.</summary>
        public string? Request(string key)
        {
            if (!File.Exists(RequestFile))
            {
                return null;
            }

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(RequestFile));
            return document.RootElement.TryGetProperty(key, out JsonElement value) ? value.GetString() : null;
        }
    }

    [Fact]
    public void 실시간_미리_보기는_프로젝트만_열고_일반_재생_요청을_쓰지_않는다()
    {
        Project project = new();
        FakeOutside outside = new();
        PlayerLink player = new(outside);
        Assert.Equal(PlayOutcome.Started, player.PreparePreview(project.Staging).Outcome);
        Assert.Equal(new[] { "--project", project.Root }, Assert.Single(outside.Started).Arguments);
        Assert.Equal(PlayOutcome.Starting, player.PreparePreview(project.Staging).Outcome);
        outside.Running = true;
        Assert.Equal(PlayOutcome.Requested, player.PreparePreview(project.Staging).Outcome);
        Assert.False(File.Exists(project.RequestFile));
        Assert.Single(outside.Started);
    }

    [Fact]
    public async Task 구버전_Player에_연결되지_않아도_재생_요청은_쓰지_않는다()
    {
        Project project = new();
        using LivePreviewClient client = new();
        client.Seek(Line, 0, 0);
        await Assert.ThrowsAsync<TimeoutException>(() => client.RunAsync(project.Root, TimeSpan.FromMilliseconds(200)));
        Assert.False(File.Exists(project.RequestFile));
    }

    [Fact]
    public void 켜져_있으면_요청_파일을_쓰고_켜지_않는다()
    {
        Project project = new();
        FakeOutside outside = new() { Running = true };
        PlayerLink player = new(outside);

        PlayResult result = player.PlayLine(project.Staging, Line);

        Assert.Equal(PlayOutcome.Requested, result.Outcome);
        Assert.True(result.Ok);
        Assert.Equal("플레이어에 보냈다 — line:mm01_012", result.Message);
        Assert.Equal(Line, project.Request("line"));
        Assert.Empty(outside.Started);

        // 요청 파일은 프로젝트 폴더 바로 아래에, 한 번에 바꿔 쓴다 — 임시 파일이 남지 않고, BOM이 없다.
        Assert.False(File.Exists(AtomicFile.TempOf(project.RequestFile)));
        Assert.Equal((byte)'{', File.ReadAllBytes(project.RequestFile)[0]);

        // 같은 줄을 다시 보려면 다시 쓴다 — 플레이어는 고친 시각으로 알아챈다.
        File.Delete(project.RequestFile);
        Assert.Equal(PlayOutcome.Requested, player.PlayLine(project.Staging, Line).Outcome);
        Assert.Equal(Line, project.Request("line"));
    }

    [Fact]
    public void 꺼져_있으면_자리를_읽어_그_줄에서_켠다()
    {
        Project project = new();
        FakeOutside outside = new();
        PlayerLink player = new(outside);

        PlayResult result = player.PlayLine(project.Staging, Line);

        Assert.Equal(PlayOutcome.Started, result.Outcome);
        Assert.Equal("플레이어를 켰다 — line:mm01_012에서 시작한다", result.Message);

        // 프로젝트는 절대 경로로 넘긴다 — 연 폴더가 아니라 프로젝트 폴더다.
        (string executable, IReadOnlyList<string> arguments, _) = Assert.Single(outside.Started);
        Assert.Equal(outside.Player, executable);
        Assert.Equal(new[] { "--project", project.Root, "--line", Line }, arguments);
        Assert.True(Path.IsPathFullyQualified(arguments[1]));

        // 켤 때는 요청 파일을 쓰지 않는다 — 시작은 명령줄이 정한다.
        Assert.False(File.Exists(project.RequestFile));
    }

    [Fact]
    public void 켜지는_중에_또_누르면_둘째를_켜지_않고_알린다()
    {
        Project project = new();
        FakeOutside outside = new();
        PlayerLink player = new(outside);
        Assert.Equal(PlayOutcome.Started, player.PlayLine(project.Staging, Line).Outcome);

        // 방금 켠 것이 살아 있는데 잠금은 아직이다 — 켜지 않고, 요청도 쓰지 않는다(켤 때 있던 요청은 플레이어가 따르지 않는다).
        PlayResult again = player.PlayLine(project.Staging, Line);
        Assert.Equal(PlayOutcome.Starting, again.Outcome);
        Assert.False(again.Ok);
        Assert.StartsWith("플레이어가 켜지는 중이다", again.Message);
        Assert.Single(outside.Started);
        Assert.False(File.Exists(project.RequestFile));

        // 잠금을 쥐면 그때부터는 요청이다.
        outside.Running = true;
        Assert.Equal(PlayOutcome.Requested, player.PlayLine(project.Staging, Line).Outcome);
        Assert.Single(outside.Started);

        // 닫았으면 다시 켠다.
        outside.Running = false;
        outside.Started[0].Process.HasExited = true;
        Assert.Equal(PlayOutcome.Started, player.PlayLine(project.Staging, Line).Outcome);
        Assert.Equal(2, outside.Started.Count);
    }

    [Fact]
    public void 자리를_모르면_알린다()
    {
        Project project = new();
        FakeOutside outside = new() { Player = null };

        PlayResult result = new PlayerLink(outside).PlayLine(project.Staging, Line);

        Assert.Equal(PlayOutcome.NoPlayer, result.Outcome);
        Assert.False(result.Ok);
        Assert.StartsWith("플레이어를 찾지 못했다 — 플레이어(KedPlayer.exe)를 한 번 켜면 자리를 안다", result.Message);
        Assert.Contains("player.txt가 없다", result.Message);
        Assert.Empty(outside.Started);
    }

    [Fact]
    public void 켜지_못하면_까닭을_알린다()
    {
        Project project = new();
        FakeOutside outside = new() { StartFails = new System.ComponentModel.Win32Exception("액세스가 거부되었습니다") };
        PlayerLink player = new(outside);

        PlayResult result = player.PlayLine(project.Staging, Line);

        Assert.Equal(PlayOutcome.Failed, result.Outcome);
        Assert.StartsWith("플레이어를 켜지 못했다 — ", result.Message);
        Assert.Contains("액세스가 거부되었습니다", result.Message);

        // 켜지 못한 것은 켜지는 중이 아니다 — 다시 누르면 다시 해 본다.
        outside.StartFails = null;
        Assert.Equal(PlayOutcome.Started, player.PlayLine(project.Staging, Line).Outcome);
    }

    [Fact]
    public void 프로젝트_밖의_대본은_재생하지_않는다()
    {
        Project outsideProject = new(projectFile: false);
        FakeOutside outside = new() { Running = true };

        PlayResult result = new PlayerLink(outside).PlayLine(outsideProject.Staging, Line);

        Assert.Equal(PlayOutcome.NotInProject, result.Outcome);
        Assert.Equal(PlayerLink.NotInProjectMessage, result.Message);
        Assert.False(File.Exists(outsideProject.RequestFile));
        Assert.Empty(outside.Started);
    }

    [Fact]
    public void 틀_줄이_없으면_이야기의_처음부터다()
    {
        Project project = new();
        FakeOutside outside = new();
        PlayerLink player = new(outside);

        Assert.Equal("플레이어를 켰다 — 이야기 moon_market의 처음부터 튼다", player.PlayStory(project.Staging, "moon_market").Message);
        Assert.Equal(new[] { "--project", project.Root, "--story", "moon_market" }, outside.Started[0].Arguments);

        outside.Running = true;
        Assert.Equal("플레이어에 보냈다 — 이야기 moon_market의 처음", player.PlayStory(project.Staging, "moon_market").Message);
        Assert.Equal("moon_market", project.Request("story"));
        Assert.Null(project.Request("line"));
    }

    [Fact]
    public void 진짜_바깥은_잠금_파일을_누가_쥐고_있는지로_켜져_있음을_안다()
    {
        Project project = new();
        PlayerOutside outside = new(Directory.CreateTempSubdirectory("st-play-programs-").FullName);

        // 파일이 없으면 꺼진 것이다 — 보는 쪽은 파일을 만들지 않는다.
        Assert.False(outside.IsRunning(project.Root));
        Assert.False(File.Exists(project.LockFile));

        // 플레이어가 도는 모습 — 쓰기로 열어 쥔다(남은 읽기로도 쓰기로도 열지 못한다).
        using (new FileStream(project.LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(outside.IsRunning(project.Root));
        }

        // 끝나면 놓는다 — 파일은 남지만, 남아 있는 것만으로는 켜져 있는 것이 아니다. 보고 난 뒤에도 파일은 그대로 비어 있다.
        Assert.True(File.Exists(project.LockFile));
        Assert.False(outside.IsRunning(project.Root));
        Assert.Equal(0L, new FileInfo(project.LockFile).Length);
    }

    [Fact]
    public void 진짜_바깥은_적힌_자리를_읽고_없으면_까닭을_말한다()
    {
        string programs = Directory.CreateTempSubdirectory("st-play-programs-").FullName;
        string location = Path.Combine(programs, PlayerOutside.LocationFileName);
        PlayerOutside outside = new(programs);

        // 플레이어를 한 번도 켠 적이 없는 PC.
        Assert.Null(outside.FindPlayer(out string why));
        Assert.EndsWith("player.txt이 없다", why);

        File.WriteAllText(location, "  \n");
        Assert.Null(outside.FindPlayer(out why));
        Assert.EndsWith("이 비어 있다", why);

        // 적힌 자리에 실행 파일이 없다 — 옮겼거나 지웠다.
        string executable = Path.Combine(programs, "KedPlayer.exe");
        File.WriteAllText(location, executable + "\n");
        Assert.Null(outside.FindPlayer(out why));
        Assert.StartsWith("적힌 자리에 실행 파일이 없다", why);

        // 앞뒤 공백을 걷는다.
        File.WriteAllText(executable, "지어낸 실행 파일");
        File.WriteAllText(location, "  " + executable + "\r\n");
        Assert.Equal(executable, outside.FindPlayer(out why));
        Assert.Equal(string.Empty, why);

        // 자리는 PC의 한 곳이다 — %LOCALAPPDATA%\Ked\programs.
        Assert.EndsWith(Path.Combine("Ked", "programs"), PlayerOutside.DefaultProgramsFolder());
    }

    private static (int Code, string Out, string Err) Run(IPlayerOutside outside, params string[] args)
    {
        StringWriter stdout = new();
        StringWriter stderr = new();
        int code = StCli.Run(args, stdout, stderr, outside);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void 명령줄도_같은_차례로_튼다()
    {
        Project project = new();
        FakeOutside outside = new() { Running = true };

        // 짧게 적은 줄 ID에는 line:을 붙여 보낸다 — 대본의 #line: 값 그대로.
        (int code, string output, string error) = Run(outside, "play", project.Staging, "--line", "mm01_012");
        Assert.True(code == 0, error);
        Assert.Contains("플레이어에 보냈다 — line:mm01_012", output);
        Assert.Equal(Line, project.Request("line"));

        // 줄을 주지 않으면 이야기의 처음부터 — 연출 층 폴더의 이야기다.
        outside.Running = false;
        (code, output, _) = Run(outside, "play", project.Staging, "--json");
        Assert.Equal(0, code);
        using JsonDocument json = JsonDocument.Parse(output);
        Assert.Equal("started", json.RootElement.GetProperty("outcome").GetString());
        Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(project.Root, json.RootElement.GetProperty("project").GetString());
        Assert.Equal(new[] { "--project", project.Root, "--story", "moon_market" }, outside.Started[0].Arguments);

        // 자리를 모르면 실패로 끝난다 — 조용히 넘기지 않는다.
        FakeOutside nowhere = new() { Player = null };
        (code, _, error) = Run(nowhere, "play", project.Staging, "--line", Line);
        Assert.Equal(1, code);
        Assert.Contains("거절: 플레이어를 찾지 못했다", error);

        // 프로젝트 밖 · 틀 것을 모를 때.
        Project outsideProject = new(projectFile: false);
        (code, _, error) = Run(outside, "play", outsideProject.Staging, "--line", Line);
        Assert.Equal(1, code);
        Assert.Contains(PlayerLink.NotInProjectMessage, error);

        (code, _, error) = Run(outside, "play", project.Root);
        Assert.Equal(2, code);
        Assert.Contains("--line", error);
    }
}
