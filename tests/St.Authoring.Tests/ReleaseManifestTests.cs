using System.Text.Json;
using System.Text.RegularExpressions;

namespace St.Authoring.Tests;

/// <summary>
/// 저장소 뿌리의 <c>release.json</c> — 릴리스마다 붙는 설명 파일의 바탕이다(런처 ked-launcher가 읽는다 — 그쪽 docs/SPEC.md §1).
/// 판 번호 · zip의 지문은 릴리스 워크플로가 채우고, 짝(pins)은 코어 사본을 들일 때 사람이 고친다 —
/// 그래서 사본의 기록(vendoring.md)과 어긋나지 않는지를 여기서 본다. 정본은 vendoring.md다.
/// </summary>
public class ReleaseManifestTests
{
    [Fact]
    public void 짝의_커밋은_코어_사본의_기록과_같다()
    {
        string pinned = Pin("ked-presentation-runtime", "presentation-core");

        string vendoring = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Ked.Presentation.Core", "vendoring.md"));
        Match origin = Regex.Match(vendoring, @"^\| 원본 \|[^@\n]*@ `([0-9a-f]{7,40})`", RegexOptions.Multiline);
        Assert.True(origin.Success, "vendoring.md의 「원본」 줄에서 커밋을 읽지 못했다.");

        Assert.Equal(origin.Groups[1].Value, pinned);
    }

    [Fact]
    public void 바탕의_판과_zip_이름은_워크플로가_채울_자리다()
    {
        JsonElement root = Manifest();

        Assert.Equal("ked-release/1", root.GetProperty("format").GetString());
        Assert.Equal("ked-story-tools", root.GetProperty("tool").GetString());
        Assert.Equal("0.0.0", root.GetProperty("version").GetString());

        JsonElement package = root.GetProperty("packages").GetProperty("win-x64");
        Assert.Equal("ked-story-tools-v{version}-win-x64.zip", package.GetProperty("asset").GetString());
        Assert.Equal("St.App.exe", package.GetProperty("run").GetString());
        Assert.False(package.TryGetProperty("sha256", out _), "지문은 워크플로가 zip을 만든 뒤에 채운다.");
    }

    private static string Pin(string repo, string part)
    {
        foreach (JsonElement pin in Manifest().GetProperty("pins").EnumerateArray())
        {
            if (pin.GetProperty("repo").GetString() == repo && pin.GetProperty("part").GetString() == part)
            {
                return pin.GetProperty("commit").GetString()!;
            }
        }

        throw new InvalidOperationException($"release.json에 {repo} · {part}의 짝이 없다.");
    }

    private static JsonElement Manifest()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "release.json")));
        return document.RootElement.Clone();
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "KedStoryTools.sln")))
            {
                return d.FullName;
            }
        }

        throw new InvalidOperationException("저장소 루트를 찾지 못했다.");
    }
}
