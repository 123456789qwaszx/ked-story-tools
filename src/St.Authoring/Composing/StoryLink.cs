using static St.Authoring.Composing.ProjectFolder;

namespace St.Authoring.Composing;

/// <summary>CLI, 편집기와 Workbench가 공유하는 단일 제작 경로.</summary>
public sealed record ComposeSettings
{
    public string Project { get; }
    public string Staging => Safe(Project, "story", "staging");
    public string Dialogue => Safe(Project, "story", "exported", "yarn");
    public string Game => Safe(Project, "game", "script");

    private readonly string _manifestHash;

    private ComposeSettings(string root)
    {
        Project = Require(root);
        _manifestHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Safe(Project, FileName))));
    }

    public static ComposeSettings FromRoot(string root) => new(root);

    public static ComposeSettings? Load(string staging)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(staging));
        if (Find(full) is not { } root) return null;
        var paths = new ComposeSettings(root);
        if (!string.Equals(paths.Staging, full, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"작품 안에서는 {paths.Staging}만 편집할 수 있습니다.");
        if (Directory.Exists(Safe(root, ".ked", "tools-compose")))
            throw new InvalidDataException("이전 합성의 복구를 먼저 완료하세요.");
        _ = paths.Dialogue;
        _ = paths.Game;
        return paths;
    }

    public IEnumerable<string> Sources() => Playback.ActiveFiles(Staging);
    public IEnumerable<string> DialogueSources() => Playback.ActiveFiles(Dialogue);
    public bool HasComposedOutputs() => ComposeFolder.ReadRecord(Safe(Staging, ComposeFolder.RecordFileName)).Count > 0;

    public void BeginStaging()
    {
        if (Sources().Any() || HasComposedOutputs())
            throw new InvalidDataException("기존 연출 또는 합성 기록을 먼저 확인하세요.");
        var files = DialogueSources().ToArray();
        if (files.Length == 0) throw new InvalidDataException("먼저 Director에서 대사를 내보내세요.");
        Playback.Inspect(Playback.ReadScripts(files));
        Directory.CreateDirectory(Staging);
        List<string> created = [];
        try
        {
            foreach (string file in files)
            {
                string path = Safe(Staging, Path.GetFileName(file));
                File.Copy(file, path);
                created.Add(path);
            }
        }
        catch
        {
            foreach (string path in created) File.Delete(path);
            throw;
        }
    }
}
