using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using St.Authoring.Composing;
using St.Authoring.Scripts;

namespace St.Authoring.Playing;

/// <summary>이 툴이 켠 플레이어 — 아직 도는지 묻는다.</summary>
public interface IStartedPlayer
{
    bool HasExited { get; }
}

/// <summary>
/// 플레이어의 바깥 셋 — 잠금을 보는 것 · 자리를 읽는 것 · 프로세스를 켜는 것. 진짜는 <see cref="PlayerOutside"/>이고,
/// 시험은 가짜로 갈아 끼운다(진짜 플레이어를 켜지 않는다).
/// </summary>
public interface IPlayerOutside
{
    /// <summary>그 프로젝트의 플레이어가 켜져 있는가 — <c>&lt;프로젝트&gt;/.ked/player.lock</c>을 누가 쥐고 있는가.</summary>
    bool IsRunning(string project);

    /// <summary>플레이어 실행 파일의 자리. 모르면 null — <paramref name="why"/>에 까닭.</summary>
    string? FindPlayer(out string why);

    /// <summary>그 실행 파일을 인자와 함께 켠다. 켜지 못하면 던진다.</summary>
    IStartedPlayer Start(string executable, IReadOnlyList<string> arguments);
}

/// <summary>「재생」이 한 일.</summary>
public enum PlayOutcome
{
    /// <summary>이미 켜져 있다. 일반 재생일 때만 요청 파일을 쓴다.</summary>
    Requested,

    /// <summary>꺼져 있어 켰다.</summary>
    Started,

    /// <summary>방금 켠 플레이어가 아직 잠금을 쥐지 않았다 — 아무것도 하지 않았다.</summary>
    Starting,

    /// <summary>플레이어의 자리를 모른다.</summary>
    NoPlayer,

    /// <summary>요청 파일을 쓰지 못했거나 켜지 못했다.</summary>
    Failed,

    /// <summary>프로젝트 밖의 대본이다.</summary>
    NotInProject,

    /// <summary>틀 줄이 없다 — 줄 ID가 없는 줄이거나 대본이 비었다.</summary>
    NoTarget,
}

/// <param name="Message">화면의 상태 줄 · 명령줄에 그대로 보일 글.</param>
public sealed record PlayResult(PlayOutcome Outcome, string Message)
{
    /// <summary>플레이어가 그 자리로 간다 — 보냈거나 켰다.</summary>
    public bool Ok => Outcome is PlayOutcome.Requested or PlayOutcome.Started;
}

public sealed class PlayerLink
{
    /// <summary>켜져 있음의 표시 — 플레이어가 도는 동안 쥔다.</summary>
    public const string LockFileName = ".ked/player.lock";

    /// <summary>플레이어에게 보내는 요청.</summary>
    public const string RequestFileName = ".ked/player-request.json";

    public const string NotInProjectMessage = "프로젝트(ked-project.json이 있는 폴더) 안의 대본에서만 재생한다";

    private const string LineKey = "line";


    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IPlayerOutside _outside;

    // 이 툴이 마지막으로 켠 플레이어와 그 프로젝트 — 켜지는 중인지 안다.
    private IStartedPlayer? _started;
    private string? _startedProject;

    public PlayerLink(IPlayerOutside outside)
    {
        ArgumentNullException.ThrowIfNull(outside);
        _outside = outside;
    }

    /// <summary>프로젝트 루트 또는 연출 층에서 지정한 줄을 튼다.</summary>
    public PlayResult PlayLine(string folder, string lineId)
    {
        ArgumentNullException.ThrowIfNull(lineId);
        return Play(folder, LineKey, lineId, lineId);
    }

    public PlayResult PreviewStart(string folder) => Play(folder, "previewStart", "", "기본 진입점");

    /// <summary>연결할 Player만 준비한다. 구버전에서도 일반 회차를 시작하거나 요청 파일을 쓰지 않는다.</summary>
    public PlayResult PreparePreview(string folder) => Play(folder, null, "", "");

    private PlayResult Play(string folder, string? key, string value, string where)
    {
        ArgumentNullException.ThrowIfNull(folder);

        if (ProjectFolder.Find(folder) is not { } project)
        {
            return new PlayResult(PlayOutcome.NotInProject, NotInProjectMessage);
        }

        try
        {
            if (Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) == project)
                ProjectFolder.Require(project);
            else
                ComposeSettings.Load(folder);
            ProjectFolder.Safe(project, ".ked", "player.lock");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        { return new PlayResult(PlayOutcome.Failed, ex.Message); }

        string intent = key switch { null => "studioHome", LineKey => "previewLine", _ => "previewStart" };
        if (_outside.IsRunning(project))
        {
            if (key is null)
            {
                return new PlayResult(PlayOutcome.Requested, "실행 중인 Player에 연결합니다");
            }

            try
            {
                string local = Directory.CreateDirectory(ProjectFolder.Safe(project, ".ked")).FullName;
                ProjectFolder.Safe(local, "player-request.json");
                ProjectFolder.Safe(local, "player-request.json.tmp");
                string studioRequest = Guid.NewGuid().ToString("N");
                AtomicFile.WriteAllText(
                    Path.Combine(project, RequestFileName),
                    JsonSerializer.Serialize(key == LineKey ? new { studioRequest, kedLaunch = intent, previewLine = value } : (object)new { studioRequest, kedLaunch = intent }, Json) + "\n");
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return new PlayResult(PlayOutcome.Failed, $"플레이어에 보내지 못했다 — {exception.Message}");
            }

            return new PlayResult(PlayOutcome.Requested, $"플레이어에 보냈다 — {where}");
        }

        if (_started is { HasExited: false } && _startedProject == project)
        {
            return new PlayResult(
                PlayOutcome.Starting,
                "플레이어가 켜지는 중이다 — 잠시 뒤에 다시 누른다(계속 이러면 플레이어 창의 알림을 본다)");
        }

        if (_outside.FindPlayer(out string why) is not { } executable)
        {
            return new PlayResult(
                PlayOutcome.NoPlayer,
                $"플레이어를 찾지 못했다 — {why}");
        }

        try
        {
            _started = _outside.Start(executable, key == LineKey
                ? ["--project", project, "--ked-launch", intent, "--preview-line", value]
                : ["--project", project, "--ked-launch", intent]);
            _startedProject = project;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            return new PlayResult(PlayOutcome.Failed, $"플레이어를 켜지 못했다 — {executable}: {exception.Message}");
        }

        if (key is null)
        {
            return new PlayResult(PlayOutcome.Started, "Player를 시작합니다");
        }

        return new PlayResult(PlayOutcome.Started, key == LineKey ? $"플레이어를 켰다 — {value}에서 시작한다" : $"플레이어를 켰다 — {where}부터 튼다");
    }
}
