using St.Authoring.Playing;
using St.Authoring.Scripts;

namespace St.Authoring.Tests;

/// <summary>
/// 명령줄 <c>st</c>의 자리 적기(P-5) — 진짜 PC의 자리(<c>%LOCALAPPDATA%</c>)를 쓰지 않는다. 폴더도 실행 파일도 지어낸 것이다.
/// </summary>
public sealed class StLocationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "st-location-" + Guid.NewGuid().ToString("N"));

    public StLocationTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Programs => Path.Combine(_root, "programs");

    private string Fake(string folder, string name)
    {
        string path = Path.Combine(_root, folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "지어낸 실행 파일");
        return path;
    }

    [Fact]
    public void 자리는_절대_경로_한_줄이고_폴더가_없으면_만든다()
    {
        string st = Fake("tools", "st.exe");

        Assert.Null(StLocation.Write(Programs, st));

        string file = Path.Combine(Programs, StLocation.FileName);
        Assert.Equal(st + "\n", File.ReadAllText(file));
        Assert.NotEqual(0xEF, File.ReadAllBytes(file)[0]);   // BOM 없이
        Assert.False(File.Exists(AtomicFile.TempOf(file)));
    }

    [Fact]
    public void 같은_자리면_다시_쓰지_않고_다른_자리면_바꿔_쓴다()
    {
        string first = Fake("a", "st.exe");
        string second = Fake("b", "st.exe");
        string file = Path.Combine(Programs, StLocation.FileName);
        StLocation.Write(Programs, first);
        DateTime written = File.GetLastWriteTimeUtc(file);
        File.SetLastWriteTimeUtc(file, written.AddHours(-1));

        Assert.Null(StLocation.Write(Programs, first));
        Assert.Equal(written.AddHours(-1), File.GetLastWriteTimeUtc(file));   // 건드리지 않았다

        Assert.Null(StLocation.Write(Programs, second));
        Assert.Equal(second + "\n", File.ReadAllText(file));   // 마지막에 돈 것이 적힌다
    }

    [Fact]
    public void 못_적으면_던지지_않고_까닭을_돌려준다()
    {
        // 자리 폴더의 이름으로 파일이 놓여 있다 — 폴더를 만들 수 없다.
        File.WriteAllText(Programs, "폴더가 아니다");

        string? problem = StLocation.Write(Programs, Fake("tools", "st.exe"));

        Assert.NotNull(problem);
        Assert.Contains("st의 자리를 적지 못했다", problem);
    }

    [Fact]
    public void 제_자리는_프로세스가_st면_그것이고_dotnet으로_돌았으면_곁의_st다()
    {
        string st = Fake("tools", "st.exe");
        string dotnet = Fake("dotnet", "dotnet.exe");
        string folder = Path.GetDirectoryName(st)!;

        Assert.Equal(st, StLocation.Own(st, Path.Combine(_root, "elsewhere")));   // 단일 파일 · 실행 파일로 켰다
        Assert.Equal(st, StLocation.Own(dotnet, folder));                         // dotnet st.dll — dll 곁의 st
        Assert.Equal(st, StLocation.Own(null, folder));
        Assert.Null(StLocation.Own(dotnet, Path.GetDirectoryName(dotnet)!));      // 곁에 st가 없다 — 적지 않는다
    }

    [Fact]
    public void 화면은_곁에_놓인_st를_찾는다()
    {
        string folder = Path.Combine(_root, "release");
        Fake("release", "St.App.exe");
        Assert.Null(StLocation.Beside(folder));   // 소스에서 지은 화면 — 곁에 st가 없다

        string st = Fake("release", "st.exe");
        Assert.Equal(st, StLocation.Beside(folder + Path.DirectorySeparatorChar));
    }
}
