using St.Authoring.Scripts;

namespace St.Authoring.Tests;

/// <summary>
/// 한 번에 바꿔 쓰기(런타임 docs/PLAN_player.md §5.2) — 임시 파일(<c>.tmp</c>)에 쓰고 이름을 바꾼다. 읽는 쪽이 쓰다 만 파일을 보지 않게 하는 길이다.
/// 진짜 플레이어는 쓰지 않는다 — 읽는 쪽은 파일을 잠깐 쥔 손으로 본뜬다.
/// </summary>
public class AtomicFileTests
{
    private static string NewFolder() => Directory.CreateTempSubdirectory("st-atomic-").FullName;

    /// <summary>
    /// 플레이어가 그 파일을 읽는 모습 — 읽기로 열고(남에게는 읽기만 허락한다) 잠깐 뒤에 놓는다. 놓을 때 끝나는 일을 돌려준다.
    /// 바로 덮어쓰는 쓰기는 이 손에 걸려 그 자리에서 실패한다 — 한 번에 바꿔 쓰기는 놓을 때까지 다시 해 본다.
    /// </summary>
    internal static Task HoldBriefly(string path)
    {
        FileStream reader = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // 놓는 일은 제 스레드에서 한다 — 스레드 풀에 맡기면, 시험이 여럿 함께 도는 좁은 CI에서 풀이 밀려 놓기가
        // 쓰는 쪽의 다시 해 보기(1초쯤)보다 늦어진다(2026-12-11 — GitHub의 windows 러너에서 그렇게 떨어졌다).
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread releaser = new(() =>
        {
            Thread.Sleep(120);
            reader.Dispose();
            released.SetResult();
        })
        {
            IsBackground = true,
        };
        releaser.Start();
        return released.Task;
    }

    [Fact]
    public void 새_파일을_쓰고_있던_파일을_바꾸며_임시_파일은_남지_않는다()
    {
        string path = Path.Combine(NewFolder(), "scene.yarn");

        AtomicFile.WriteAllText(path, "첫 글\n");
        Assert.Equal("첫 글\n", File.ReadAllText(path));

        AtomicFile.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, (byte)'a']);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a' }, File.ReadAllBytes(path));

        // 글은 BOM 없이 쓴다.
        AtomicFile.WriteAllText(path, "가");
        Assert.Equal(3, File.ReadAllBytes(path).Length);

        Assert.Equal(new[] { path }, Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public void 임시_파일의_이름은_tmp로_끝난다()
    {
        // .yarn · .json으로 끝나면 플레이어가 그것까지 읽는다.
        Assert.Equal("scene.yarn.tmp", Path.GetFileName(AtomicFile.TempOf(Path.Combine("game", "scene.yarn"))));
        Assert.EndsWith(".tmp", AtomicFile.TempOf("player-request.json"));
    }

    [Fact]
    public void 앞선_쓰기가_남긴_임시_파일이_있어도_쓴다()
    {
        string path = Path.Combine(NewFolder(), "scene.yarn");
        File.WriteAllText(path, "옛 글");
        File.WriteAllText(AtomicFile.TempOf(path), "쓰다 만 글");

        AtomicFile.WriteAllText(path, "새 글");

        Assert.Equal("새 글", File.ReadAllText(path));
        Assert.False(File.Exists(AtomicFile.TempOf(path)));
    }

    [Fact]
    public async Task 읽는_쪽이_잠깐_쥐고_있으면_놓을_때까지_다시_해_본다()
    {
        // 파일을 쥐면 이름 바꾸기가 거절되는 것은 Windows의 규칙이다 — 플레이어가 도는 곳이다.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string path = Path.Combine(NewFolder(), "scene.yarn");
        File.WriteAllText(path, "옛 글");

        Task release = HoldBriefly(path);

        AtomicFile.WriteAllText(path, "새 글");
        await release;

        Assert.Equal("새 글", File.ReadAllText(path));
        Assert.False(File.Exists(AtomicFile.TempOf(path)));
    }

    [Fact]
    public void 끝내_쥐고_있으면_알리고_제자리의_파일은_그대로다()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string path = Path.Combine(NewFolder(), "scene.yarn");
        File.WriteAllText(path, "옛 글");

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            IOException failure = Assert.Throws<IOException>(() => AtomicFile.WriteAllText(path, "새 글"));
            Assert.Contains("바꿔 쓰지 못했다", failure.Message);
        }

        // 옛 글이 통째로 남았고, 임시 파일은 걷었다.
        Assert.Equal("옛 글", File.ReadAllText(path));
        Assert.False(File.Exists(AtomicFile.TempOf(path)));
    }
}
