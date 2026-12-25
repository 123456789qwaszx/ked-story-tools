using St.Authoring.Composing;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Ked.Workspace;

namespace St.App.Tests;

/// <summary>
/// 켤 때 받은 경로(2026-12-11 — docs/PLAN.md §2.13) — 런처가 이야기를 골라 이 툴을 연다. 받은 것이 연 채로 뜬다.
/// 대본은 지어낸 것이다.
/// </summary>
public class StartPathTests
{
    [Fact]
    public void 에셋에서_받은_줄로_이동한다()
    {
        HeadlessUi.Run(() =>
        {
            string story = MakeStory(true);
            string[] args = [story, "--line", "ln_a2"];
            string settings = Path.Combine(Path.GetDirectoryName(story)!, "settings.json");
            var window = new MainWindow(settings, App.StartPath(args), App.StartLine(args));
            window.Show();
            try { Assert.Equal("ln_a2", window.SelectedLine?.Id); }
            finally { window.Close(); }
            var missing = new MainWindow(settings, story, "gone");
            missing.Show();
            try { Assert.Contains("gone", missing.StatusLine); }
            finally { missing.Close(); }
        });
    }

    [Fact]
    public void 그림_파일과_프로젝트_경로를_각각_전달한다()
    {
        string path = Path.Combine(Path.GetTempPath(), "공백 포함");
        string image = Path.Combine(path, "assets", "portraits", "mina", "a", "01.png");
        var info = AssetLink.StartInfo("KedStoryAssets.exe", path, image);
        Assert.False(info.UseShellExecute);
        Assert.Equal(new[] { path, "--asset", image }, info.ArgumentList);
    }

    private const string Scene = "ch01_s01.yarn";

    private const string Dialogue = "// 장면: 작업실 (s01)\n\n// 에피소드: 첫 출근\ntitle: ch01_s01_ep01\n---\n" +
        "가람: 오늘부터 여기서 일하게 됐어요. #line:ln_a1\n" +
        "가람: 잘 부탁드립니다. #line:ln_a2\n" +
        "===\n";

    /// <summary>프로젝트 안의 이야기 하나 — 대사 층만 있다. 이야기 폴더를 돌려준다.</summary>
    private static string MakeStory(bool withStaging)
    {
        string root = Directory.CreateTempSubdirectory("st-start-ui-").FullName;
        L08Project.Create(root);

        string story = Path.Combine(root, "story");
        string dialogue = Path.Combine(story, "exported", "yarn");
        Directory.CreateDirectory(dialogue);
        File.WriteAllText(Path.Combine(dialogue, Scene), Dialogue);

        if (withStaging)
        {
            ComposeSettings.FromRoot(root).BeginStaging();
        }

        return Path.Combine(story, "staging");
    }

    private static MainWindow NewWindow(string? startPath, string? lastPath = null)
    {
        string settingsPath = Path.Combine(Directory.CreateTempSubdirectory("st-start-ui-set-").FullName, "settings.json");

        if (lastPath is not null)
        {
            // 마지막에 연 것을 남겨 둔다 — 여는 순간 설정에 적힌다.
            MainWindow before = new(settingsPath);
            before.OpenPath(lastPath);
        }

        MainWindow window = new(settingsPath, startPath);
        window.Show();
        return window;
    }

    [Fact]
    public void 명령줄의_이름_없는_첫_인자가_열_것이다()
    {
        Assert.Null(App.StartPath(null));
        Assert.Null(App.StartPath([]));
        Assert.Null(App.StartPath(["", "  "]));
        Assert.Equal(@"C:\작품\story\staging", App.StartPath([@"C:\작품\story\staging"]));
        Assert.Throws<ArgumentException>(() => App.StartPath(["--story", "이야기"]));
        Assert.Throws<ArgumentException>(() => App.StartPath(["--line", "demo_001"]));
    }

    [Fact]
    public void 연결된_연출만_플레이어의_줄을_받고_다른_작품은_거절한다()
    {
        HeadlessUi.Run(() =>
        {
            string story = MakeStory(false);
            string session = WorkspaceWire.NewId();
            var window = NewWindow(story);
            window.ConnectWorkspace(session, story);
            var wire = new WorkspaceWire(session, "stager", story);
            string? Send(string command, string? id = null, long revision = 0)
            {
                var task = wire.Send(wire.Create(command, id, revision));
                HeadlessUi.Pump(task);
                return task.GetAwaiter().GetResult()?.Result;
            }
            try
            {
                Assert.Equal("preparing", Send("hello"));
                window.BeginStaging(ComposeSettings.Load(story)!, null);
                Assert.Equal("completed", Send("hello"));
                Assert.Equal("completed", Send("locate", "ln_a2", 1));
                Assert.Equal("ln_a2", window.SelectedLine?.Id);
                Assert.Equal("rejected", Send("locate", "missing", 2));
                Assert.Equal("rejected", Send("follow", "ln_a1", 0));
                Assert.Equal("busy", Send("follow", "ln_a1", 2));
                Assert.Equal("ln_a2", window.SelectedLine?.Id);
                window.OpenStartPath(MakeStory(true));
                Assert.Equal("rejected", Send("follow", "ln_a2", 3));
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void 현재_줄을_따라가도_창을_활성화하거나_단독_실행의_마지막_작품을_바꾸지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            string story = MakeStory(true);
            string first = MakeStory(true);
            string settings = Path.Combine(Path.GetDirectoryName(story)!, "settings.json");
            var before = new MainWindow(settings, first);
            before.Show();
            before.Close();
            var window = new MainWindow(settings, story, workspace: true) { ShowActivated = false };
            string session = WorkspaceWire.NewId();
            window.ConnectWorkspace(session, story);
            var wire = new WorkspaceWire(session, "stager", story);
            window.Show();
            try
            {
                Assert.False(window.IsActive);
                var task = wire.Send(wire.Create("follow", "ln_a2", 2));
                HeadlessUi.Pump(task);
                Assert.Equal("completed", task.GetAwaiter().GetResult()?.Result);
                Assert.Equal("ln_a2", window.SelectedLine?.Id);
                Assert.False(window.IsActive);
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var port = new WorkspaceWire(session + "-play", "stagePreview", story);
                string? requested = null;
                var server = port.Serve(["preview"], call =>
                {
                    requested = call.Value;
                    return Task.FromResult("sent");
                }, stop.Token);
                try
                {
                    Assert.True(window.Play()!.Ok);
                    HeadlessUi.Pump(window.PreviewRequest!);
                    Assert.Equal("ln_a2", requested);
                    Assert.Contains("ln_a2", window.StatusLine);
                    Assert.False(File.Exists(Path.Combine(ProjectFolder.Find(story)!, ".ked", "player-request.json")));
                }
                finally { stop.Cancel(); HeadlessUi.Pump(server); }
            }
            finally { window.Close(); }
            var again = new MainWindow(settings);
            again.Show();
            try { Assert.StartsWith(first, again.PathLine); }
            finally { again.Close(); }
        });
    }

    [Fact]
    public void 없는_경로를_받으면_알리고_빈_채로_뜬다_마지막에_연_것으로_넘어가지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            string last = MakeStory(withStaging: true);
            string missing = Path.Combine(Path.GetTempPath(), "st-start-ui-없는-폴더-" + Guid.NewGuid().ToString("N"));
            MainWindow window = NewWindow(missing, lastPath: last);

            try
            {
                Assert.Equal(string.Empty, window.PathLine);
                Assert.StartsWith("열지 못했다 — 없는 경로다", window.StatusLine);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void 받은_것이_없으면_마지막에_연_것을_연다()
    {
        HeadlessUi.Run(() =>
        {
            string last = MakeStory(withStaging: true);
            MainWindow window = NewWindow(null, lastPath: last);

            try
            {
                Assert.StartsWith(last, window.PathLine);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
