using St.Authoring.Composing;

namespace St.Authoring.Reading;

/// <summary>
/// 프로젝트의 그림 이름(플레이어 계획 P4 G6 — 런타임 docs/PLAN_player.md §5.2). 플레이어가 그림을 읽는 <c>&lt;프로젝트&gt;/assets/</c>를 훑어,
/// 이름을 고르는 칸의 후보(<see cref="ValueCandidates"/>)에 더한다. 후보 목록이 이미 있던 칸만이다 — 배경 · 컷인 판 · 팝업의 그림, 캐스팅의 인물.
/// 손으로 적는 칸에 목록을 새로 짓지는 않는다.
///
///   키는 플레이어의 것과 같다 — 종류 폴더 아래의 경로(확장자 없음 · 하위 폴더도 키의 일부 · 구분자 <c>/</c>). 인물은 <c>portraits/</c> 바로 아래의 폴더 이름.
///   프로젝트 밖의 대본이거나 폴더가 없으면 비어 있다. 읽지 못한 폴더는 건너뛴다 — 후보일 뿐이다.
/// </summary>
public static class ProjectPictures
{
    /// <summary>사람이 넣는 그림이 든 곳 — 프로젝트의 뿌리 아래.</summary>
    public const string AssetsFolderName = "assets";

    /// <summary>초상이 든 곳 — 그 아래의 폴더 하나가 인물 하나다.</summary>
    public const string PortraitsFolderName = "portraits";

    /// <summary>그림의 확장자 — 플레이어는 PNG만 읽는다.</summary>
    public const string PictureExtension = ".png";

    // 명세 표의 목록(catalog) → assets/ 아래의 종류 폴더.
    private static readonly (string Catalog, string Folder)[] PictureFolders =
    [
        ("background", "backgrounds"),
        ("cutin_panel", "cutin-panels"),
        ("popup", "popups"),
    ];

    // 캐스팅의 인물 칸의 목록.
    private const string CharacterCatalog = "character";

    /// <summary>그 대본이 든 프로젝트의 그림 이름 — 목록(catalog)마다, 이름 차례. 프로젝트 밖이면 빈 표.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> NamesFor(string scriptPath)
    {
        ArgumentNullException.ThrowIfNull(scriptPath);

        Dictionary<string, IReadOnlyList<string>> names = new(StringComparer.Ordinal);

        if (Path.GetDirectoryName(Path.GetFullPath(scriptPath)) is not { Length: > 0 } folder || ProjectFolder.Find(folder) is not { } project)
        {
            return names;
        }

        string assets = Path.Combine(project, AssetsFolderName);

        foreach ((string catalog, string kind) in PictureFolders)
        {
            if (PictureKeys(Path.Combine(assets, kind)) is { Count: > 0 } keys)
            {
                names[catalog] = keys;
            }
        }

        if (FolderNames(Path.Combine(assets, PortraitsFolderName)) is { Count: > 0 } characters)
        {
            names[CharacterCatalog] = characters;
        }

        return names;
    }

    private static List<string> PictureKeys(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateFiles(folder, "*" + PictureExtension, SearchOption.AllDirectories)
                .Where(f => f.EndsWith(PictureExtension, StringComparison.OrdinalIgnoreCase))   // 운영체제의 패턴이 느슨할 때가 있다
                .Select(f => Path.GetRelativePath(folder, f)[..^PictureExtension.Length].Replace('\\', '/'))
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static List<string> FolderNames(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(folder)
                .Select(Path.GetFileName)
                .OfType<string>()
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
