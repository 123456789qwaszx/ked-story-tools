namespace St.Authoring.Reading;

/// <summary>장면 경계로 들어오는 모든 경로와 현재 에피소드까지의 유일한 선행 경로.</summary>
public sealed class SceneEntry
{
    public IReadOnlyList<StoryEpisode> Entries { get; }
    public string? Problem { get; }
    private readonly StoryScene _scene;

    public SceneEntry(StoryChapter chapter, StoryScene scene)
    {
        _scene = scene;
        var nodes = chapter.Scenes.SelectMany(s => s.Episodes).ToArray();
        var roots = nodes.Except(scene.Episodes).SelectMany(e => e.Next).Append(chapter.StartEpisodeId).ToHashSet();
        Entries = scene.Episodes.Where(e => roots.Contains(e.Id)).ToArray();
        var ids = nodes.Select(e => e.Id).ToHashSet();
        if (ids.Count != nodes.Length || ids.Contains("") || !ids.Contains(chapter.StartEpisodeId ?? "")
            || nodes.SelectMany(e => e.Next).Any(id => !ids.Contains(id)))
            Problem = "진행 파일의 시작점 또는 연결을 확인하세요.";
        else if (Entries.Count != 1) Problem = "장면 진입점이 없거나 여러 곳입니다.";
        else if (scene.Episodes.Any(e => e.Missing || e.Next.Contains(Entries[0].Id)))
            Problem = "대본 누락 또는 장면 첫 에피소드로 돌아오는 경로가 있습니다.";
        else
        {
            var byId = nodes.ToDictionary(e => e.Id);
            var reachable = new HashSet<string>();
            var pending = new Stack<string>();
            pending.Push(chapter.StartEpisodeId!);
            while (pending.TryPop(out var id))
                if (reachable.Add(id))
                    foreach (var next in byId[id].Next) pending.Push(next);
            if (!reachable.Contains(Entries[0].Id))
            {
                Problem = "챕터 시작점에서 장면에 도달할 수 없습니다.";
                return;
            }
            var visited = new HashSet<string>();
            var queue = new Queue<StoryEpisode>(Entries);
            while (queue.TryDequeue(out var current))
                if (visited.Add(current.Id))
                    foreach (var next in scene.Episodes.Where(e => current.Next.Contains(e.Id))) queue.Enqueue(next);
            if (visited.Count != scene.Episodes.Count) Problem = "진입 경로를 알 수 없는 에피소드가 있습니다.";
        }
    }

    public IReadOnlyList<StoryEpisode>? PathTo(StoryEpisode target)
    {
        if (Problem != null) return null;
        List<StoryEpisode> path = [];
        while (!path.Contains(target))
        {
            path.Add(target);
            if (target == Entries[0])
            {
                path.Reverse();
                return path;
            }
            var previous = _scene.Episodes.Where(e => e.Next.Contains(target.Id)).ToArray();
            if (previous.Length != 1) break;
            target = previous[0];
        }
        return null;
    }
}
