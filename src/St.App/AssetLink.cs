using System.Diagnostics;
using St.Authoring.Playing;

namespace St.App;

internal static class AssetLink
{
    internal static ProcessStartInfo StartInfo(string exe, string project, string file) => new(exe)
    {
        UseShellExecute = false,
        WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
        ArgumentList = { project, "--asset", file }
    };

    internal static string Open(string project, string file)
    {
        try
        {
            string location = Path.Combine(PlayerOutside.DefaultProgramsFolder(), "assets.txt");
            string exe = File.Exists(location) ? File.ReadAllText(location).Trim() : "";
            if (!Path.IsPathFullyQualified(exe) || !File.Exists(exe) ||
                Path.GetFileName(exe) is not ("KedStoryAssets.exe" or "KedStoryAssets"))
                return "런처에서 Story Assets를 한 번 실행한 뒤 다시 시도하세요.";
            using var process = Process.Start(StartInfo(exe, project, file));
            return process == null ? "Story Assets를 열 수 없습니다." : $"Story Assets로 전송 · {Path.GetFileName(file)}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or ArgumentException)
        {
            return $"Story Assets를 열 수 없습니다. {e.Message}";
        }
    }
}
