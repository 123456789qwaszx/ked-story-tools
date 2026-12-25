using System.Diagnostics;

namespace St.Authoring.Playing;

/// <summary>
/// 실행 중인 프로젝트별 Player를 확인한다. 독립 실행에서는 Launcher가 먼저 실행해야 한다.
/// </summary>
public sealed class PlayerOutside : IPlayerOutside
{
    /// <summary>프로그램마다 제 자리를 적는 곳 — <c>%LOCALAPPDATA%\Ked\programs</c>.</summary>
    public static string DefaultProgramsFolder()
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ked", "programs");

    /// <summary>
    /// 있는 잠금 파일을 쓰기로 열어 보고 곧바로 닫는다 — 열리지 않으면 켜져 있는 것이고, 열리거나 파일이 없으면 꺼진 것이다.
    /// 파일이 남아 있는 것만으로는 켜져 있는 것이 아니다. 파일을 만들지 않고, 쥐고 있지도 않는다.
    /// </summary>
    public bool IsRunning(string project)
    {
        ArgumentNullException.ThrowIfNull(project);
        string path = Path.Combine(project, PlayerLink.LockFileName);

        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using FileStream probe = new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    // 독립 실행에서는 고정 템플릿과 실행 파일의 일치 여부를 검증할 수 없다.
    public string? FindPlayer(out string why)
    {
        why = "Launcher에서 이 프로젝트의 Player를 먼저 실행하세요.";
        return null;
    }

    public IStartedPlayer Start(string executable, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(executable);
        ArgumentNullException.ThrowIfNull(arguments);

        ProcessStartInfo info = new(executable)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(executable) ?? string.Empty,
        };

        // 인자는 하나씩 넘긴다 — 빈칸이 든 경로를 따옴표로 싸는 일은 운영체제에 맞게 해 준다.
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        Process process = Process.Start(info) ?? throw new InvalidOperationException("프로세스가 시작되지 않았다");
        return new Started(process);
    }

    private sealed class Started(Process process) : IStartedPlayer
    {
        public bool HasExited
        {
            get
            {
                try
                {
                    return process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            }
        }
    }
}
