using System.Diagnostics;
using System.Text.Json;
using LivePreviewCheck;
using St.Authoring.Playing;

try
{
    if (args is ["--help"] or ["-h"])
    {
        Console.WriteLine("""
            dotnet run --project tests/LivePreviewCheck -c Release -- [런타임 폴더] [--unity Unity.exe]
            dotnet run --project tests/LivePreviewCheck -c Release -- --player 검증용_KedPlayer.exe
            dotnet run --project tests/LivePreviewCheck -c Release -- --transport 실행중인_프로젝트_폴더 줄ID [비교할_줄ID ...]
            """);
        return 0;
    }

    if (args is ["--transport", string project, _, ..])
    {
        string[] lines = args[2..];
        if (lines.Any(line => string.IsNullOrWhiteSpace(line) || line.StartsWith("--", StringComparison.Ordinal)))
            throw new ArgumentException("검사할 줄 ID를 확인하세요.");

        Console.WriteLine("줄별로 통신만 측정합니다. 화면 표시와 캐시 사용 여부는 검사하지 않습니다.");
        foreach (string line in lines)
        {
            Console.WriteLine($"대상 줄 · {line}");
            using CancellationTokenSource limit = new(TimeSpan.FromMinutes(2));
            var samples = await SeekWorkload.RunAsync(Path.GetFullPath(project), line, limit.Token);
            PrintTiming(samples);
        }
        return 0;
    }

    if (!OperatingSystem.IsWindows())
    {
        throw new PlatformNotSupportedException("Unity 화면 검사는 Windows에서 실행하세요. 실행 중인 견본에는 --transport로 연결할 수 있습니다.");
    }

    string player = args switch
    {
        ["--player", string path] => Path.GetFullPath(path),
        [] => await Build("../ked-presentation-runtime", null),
        [string root] when !root.StartsWith('-') => await Build(root, null),
        [string root, "--unity", string unity] => await Build(root, unity),
        _ => throw new ArgumentException("--help로 사용법을 확인하세요.")
    };
    return await Check(player);
}
catch (Exception error)
{
    Console.Error.WriteLine($"검사 실패 · {error.GetBaseException().Message}");
    return 1;
}

static Process Launch(string exe, params string[] args)
{
    ProcessStartInfo start = new(exe) { UseShellExecute = false };
    foreach (string argument in args)
    {
        start.ArgumentList.Add(argument);
    }
    return Process.Start(start) ?? throw new IOException($"{exe} 실행 실패");
}

static async Task<string> Build(string path, string? unity)
{
    string root = Path.GetFullPath(path);
    string versionFile = Path.Combine(root, "ProjectSettings", "ProjectVersion.txt");
    string version = File.ReadLines(versionFile).First(s => s.StartsWith("m_EditorVersion:")).Split(':')[1].Trim();
    string editor = unity ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "Unity", "Hub", "Editor", version, "Editor", "Unity.exe");
    if (!File.Exists(editor))
    {
        throw new FileNotFoundException($"Unity {version} 경로를 --unity로 지정하세요. {editor}");
    }

    string id = Guid.NewGuid().ToString("N");
    string folder = Path.Combine(root, "Builds", "PreviewCheck");
    Directory.CreateDirectory(folder);
    string log = Path.Combine(folder, id + ".log");
    Console.WriteLine($"Unity {version} 검증용 빌드 · {log}");
    using Process build = Launch(editor, "-batchmode", "-quit", "-projectPath", root, "-buildTarget", "Win64",
        "-executeMethod", "PlayerPackager.BuildPreviewCheck", "-kedCheckId", id, "-logFile", log);
    await build.WaitForExitAsync();
    if (build.ExitCode != 0)
    {
        throw new IOException($"Unity 빌드 실패 ({build.ExitCode}). {log}");
    }
    return Path.Combine(folder, id, "KedPlayer.exe");
}

static Latency PrintTiming(List<Sample> samples)
{
    Latency latency = SeekWorkload.RepeatLatency(samples);
    Console.WriteLine($"최초 요청 {samples[0].AckMs:F2} ms · 판 번호 변경 후 {samples[1].AckMs:F2} / {samples[2].AckMs:F2} ms");
    Console.WriteLine($"같은 줄과 판에서 상태 적용 응답까지 {SeekWorkload.Measured}회 · 중앙값 {latency.MedianMs:F2} ms · 95백분위 {latency.P95Ms:F2} ms");
    Console.WriteLine($"연속 {SeekWorkload.Burst}회 · 마지막 시각 {samples[^1].AtUs} µs · 마지막 요청 응답 {samples[^1].AckMs:F2} ms");
    return latency;
}

static async Task<int> Check(string player)
{
    string root = Path.GetDirectoryName(player)!;
    string project = Path.Combine(root, "sample-project");
    if (!File.Exists(player) || !File.Exists(Path.Combine(root, "preview-check.txt")) ||
        !File.Exists(Path.Combine(project, "ked-project.json")) || new PlayerOutside().IsRunning(project))
    {
        throw new IOException("검증용 Player와 함께 만든 견본을 확인하고 이미 실행 중이면 종료하세요.");
    }

    string run = Guid.NewGuid().ToString("N");
    string output = Directory.CreateDirectory(Path.Combine(root, "checks", run)).FullName;
    Console.WriteLine($"검사 결과 · {output}");
    void Write(string name, object value) =>
        File.WriteAllText(Path.Combine(output, name), JsonSerializer.Serialize(value, CheckReport.Json));

    Write("captures.json", SeekWorkload.CaptureIds);
    using Process process = Launch(player, "--project", project, "-kedCheckRun", run,
        "-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720",
        "-logFile", Path.Combine(output, "player.log"));
    List<Sample> samples;
    using CancellationTokenSource timeout = new(TimeSpan.FromMinutes(2));
    try
    {
        Task exited = process.WaitForExitAsync(timeout.Token);
        Task<List<Sample>> work = SeekWorkload.RunAsync(project, SeekWorkload.DemoLine, timeout.Token);
        if (await Task.WhenAny(work, exited) == exited && !work.IsCompleted)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
        }
        samples = await work;
        Write("requests.json", samples);
        await exited;
        if (process.ExitCode != 0)
        {
            throw new IOException($"검증용 Player가 비정상 종료했습니다. {process.ExitCode}");
        }
    }
    finally
    {
        await timeout.CancelAsync();
        if (!process.HasExited)
        {
            process.CloseMainWindow();
            if (!process.WaitForExit(3000))
            {
                process.Kill();
            }
        }
    }

    Latency ack = PrintTiming(samples);
    PlayerReport report = JsonSerializer.Deserialize<PlayerReport>(File.ReadAllText(Path.Combine(output, "frames.json")),
        CheckReport.Json) ?? throw new InvalidDataException("Player의 화면 기록이 없습니다.");
    List<string> errors = CheckReport.Inspect(report, samples);
    foreach (int id in SeekWorkload.CaptureIds)
    {
        if (new FileInfo(Path.Combine(output, $"{id}.png")) is not { Exists: true, Length: > 0 })
        {
            errors.Add($"#{id} 화면 캡처가 없습니다.");
        }
    }
    string saves = Path.Combine(output, "saves");
    if (Directory.Exists(saves) && Directory.EnumerateFiles(saves, "*", SearchOption.AllDirectories).Any())
    {
        errors.Add("검사 중 진행 저장 파일이 생겼습니다.");
    }

    var timed = report.Frames.Where(f => f.Id > SeekWorkload.BeforeMeasurement &&
        f.Id <= SeekWorkload.BeforeMeasurement + SeekWorkload.Measured).ToArray();
    Latency? frame = timed.Length == SeekWorkload.Measured ? Latency.Measure(timed.Select(f => f.FrameMs)) : null;
    Write("summary.json", new { passed = errors.Count == 0, errors, report.Unity, report.Graphics, ack,
        frame, dragEnd = samples[^1], rendered = report.Frames.Length });
    if (frame != null)
    {
        Console.WriteLine($"Unity 처리 시작부터 프레임 끝까지 · 중앙값 {frame.MedianMs:F2} ms · 95백분위 {frame.P95Ms:F2} ms");
    }
    foreach (string error in errors)
    {
        Console.Error.WriteLine(error);
    }
    Console.WriteLine(errors.Count == 0 ? "검증 통과" : "검증 실패 · PNG와 frames.json을 확인하세요.");
    return errors.Count == 0 ? 0 : 1;
}
