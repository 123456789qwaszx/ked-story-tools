using System.Text.Json;
using System.Text.RegularExpressions;
using Ked.Presentation.Core;
using St.Authoring.Scripts;
using static St.Authoring.Composing.ProjectFolder;

namespace St.Authoring.Composing;

internal static class Playback
{
    internal static IEnumerable<string> ActiveFiles(string folder) =>
        Files(folder, ".yarn").Where(f => !LayerComposer.IsRetiredName(Path.GetFileName(f)));

    // Player는 game/script 바로 아래의 모든 Yarn을 읽는다. 보관소를 조용히 건너뛰면 사용처를 놓친다.
    internal static IEnumerable<string> PublishedFiles(string folder)
    {
        foreach (string file in Files(folder, ".yarn"))
        {
            if (LayerComposer.IsRetiredName(file))
                throw new InvalidDataException($"재생 폴더에 연출 보관소가 있습니다 — {file}");
            yield return file;
        }
    }

    internal static Dictionary<string, string> ReadLayer(string folder) =>
        ReadScripts(ActiveFiles(folder));

    internal static Dictionary<string, string> ReadScripts(IEnumerable<string> files) =>
        files.ToDictionary(f => Path.GetFileName(f), f => ScriptFile.Load(f).Text, StringComparer.Ordinal);

    internal sealed record Branch(string Command, string Target);
    internal sealed record YarnNode(string File, List<Branch> Branches);
    internal sealed record YarnGraph(Dictionary<string, YarnNode> Nodes, Dictionary<string, string> Lines);

    // 연출 층은 일부 장면만 가질 수 있다. 분기 대상은 항상 전체 대사 층에서 찾는다.
    internal static YarnGraph Inspect(Dictionary<string, string> scripts, YarnGraph? dialogue = null)
    {
        Dictionary<string, string> lines = new(StringComparer.Ordinal);
        Dictionary<string, YarnNode> nodes = new(StringComparer.Ordinal);
        foreach (var (file, text) in scripts)
        {
            var script = LayerScript.Parse(text);
            if (script.Nodes.Count == 0 || script.Trailer.Split('\n').Any(s => s.Trim().Length > 0 && !s.TrimStart().StartsWith("//", StringComparison.Ordinal)))
                throw new InvalidDataException($"잘못된 Yarn — {file}");
            foreach (var node in script.Nodes)
            {
                if (node.End.Length == 0 || node.Title.Length == 0 ||
                    node.Header.Split('\n').Count(s => s.TrimStart().TrimStart('\uFEFF').StartsWith("title:", StringComparison.Ordinal)) != 1)
                    throw new InvalidDataException($"Yarn 노드 오류 — {file} / {node.Title}");
                YarnNode current = new(file, []);
                if (!nodes.TryAdd(node.Title, current))
                    throw new InvalidDataException($"중복 Yarn 노드 — {node.Title} ({nodes[node.Title].File}, {file})");
                foreach (var item in node.Items)
                {
                    if (Regex.IsMatch(item.Key, @"^<<\s*(jump|detour)(?=\s|>|$)"))
                    {
                        if (!YarnCommandTextExtractor.TryParseCommand(item.Key, file, out var command) ||
                            command.Args.Count != 1 || string.IsNullOrWhiteSpace(command.Args[0]))
                            throw new InvalidDataException($"Yarn 분기 형식 오류 — {file} / {node.Title} / {item.Key}");
                        current.Branches.Add(new(command.Name, command.Args[0]));
                    }
                    if (item.LineId == null && !item.Key.StartsWith("<<", StringComparison.Ordinal) &&
                        !item.Key.StartsWith("->", StringComparison.Ordinal))
                        throw new InvalidDataException($"줄 ID 누락 — {file} / {node.Title}");
                    if (item.LineId is { } id && !lines.TryAdd(id, item.Raw))
                        throw new InvalidDataException($"중복 줄 ID — {file} / {id}");
                }
            }
        }
        var targets = dialogue?.Nodes ?? nodes;
        foreach (var (title, node) in nodes)
            foreach (var branch in node.Branches)
                if (!targets.ContainsKey(branch.Target))
                    throw new InvalidDataException($"Yarn 분기 대상 누락 — {node.File} / {title} / <<{branch.Command} {branch.Target}>>");
        return new(nodes, lines);
    }

    internal static void Validate(string root, Dictionary<string, string> scripts)
    {
        string game = Safe(root, "game", "script");
        var index = ReadJson(Safe(game, "index.json"));
        Fields(index, "format", "chapters", "startChapterId");
        if (Text(index, "format") != "ked-script/1") throw new InvalidDataException("index.json 형식 오류");
        HashSet<string> chapters = new(StringComparer.Ordinal);
        HashSet<string> allEpisodes = new(StringComparer.Ordinal);
        HashSet<string> entries = new(StringComparer.Ordinal);
        foreach (var item in ArrayOf(index.GetProperty("chapters")))
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } name ||
                !Regex.IsMatch(name, @"\A[a-zA-Z0-9_-]+\.progression\.json\z"))
                throw new InvalidDataException("index.json 챕터 경로 오류");
            var graph = ReadJson(Safe(game, name));
            string chapter = Text(graph, "ChapterId");
            if (chapter + ".progression.json" != name || !chapters.Add(chapter))
                throw new InvalidDataException($"ChapterId 오류 — {name}");
            HashSet<string> episodes = new(StringComparer.Ordinal);
            List<string> targets = [Text(graph, "StartEpisodeId")];
            if (!graph.TryGetProperty("Nodes", out var nodes)) throw new InvalidDataException($"Nodes 누락 — {name}");
            foreach (var node in ArrayOf(nodes))
            {
                string episode = Text(node, "EpisodeId");
                string entry = Text(node, "DialogueEntryId");
                if (string.IsNullOrWhiteSpace(episode) || !allEpisodes.Add(episode))
                    throw new InvalidDataException($"에피소드 오류 — {name} / {episode}");
                episodes.Add(episode);
                if (string.IsNullOrWhiteSpace(entry) || !entries.Add(entry))
                    throw new InvalidDataException($"DialogueEntryId 오류 — {name} / {entry}");
                if (node.TryGetProperty("NextOptions", out var options))
                    targets.AddRange(ArrayOf(options).Select(o => Text(o, "TargetEpisodeId")));
            }
            if (targets.FirstOrDefault(t => !episodes.Contains(t)) is { } missing)
                throw new InvalidDataException($"에피소드 누락 — {name} / {missing}");
        }
        if (!chapters.Contains(Text(index, "startChapterId")) || Files(game, ".progression.json").Count() != chapters.Count)
            throw new InvalidDataException("index.json 시작점 또는 진행 파일 목록 오류");
        string schedule = Safe(root, "game", "cycle", "schedule.json");
        if (!File.Exists(schedule) && Text(ReadJson(Safe(root, FileName)).GetProperty("template"), "id") == "ked-template-cycle")
            throw new InvalidDataException("Cycle 일정이 없습니다.");
        if (File.Exists(schedule))
            foreach (var row in ArrayOf(ReadJson(schedule)))
                if (!chapters.Contains(Text(row, "ChapterId"))) throw new InvalidDataException("schedule.json ChapterId 오류");

        ValidateBranches(Inspect(scripts), entries);
    }

    private static void ValidateBranches(YarnGraph yarn, HashSet<string> entries)
    {
        // 진행 그래프가 소유하는 것은 에피소드 진입점이다. 내부 노드는 분기로 도달해야 한다.
        foreach (var entry in entries)
            if (!yarn.Nodes.ContainsKey(entry))
                throw new InvalidDataException($"DialogueEntryId 대상 누락 — {entry}");

        HashSet<string> reached = new(entries, StringComparer.Ordinal);
        Queue<string> pending = new(entries);
        while (pending.TryDequeue(out var title))
            foreach (var branch in yarn.Nodes[title].Branches)
                if (reached.Add(branch.Target)) pending.Enqueue(branch.Target);

        foreach (var (title, node) in yarn.Nodes)
            if (!reached.Contains(title))
                throw new InvalidDataException($"진입점에서 도달할 수 없는 Yarn 노드 — {node.File} / {title}");
    }
}
