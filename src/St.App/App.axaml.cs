using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using St.Authoring.Settings;

namespace St.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // 데스크톱 수명주기일 때만 주 창을 만든다 — 헤드리스 테스트에서는 주 창이 뜨지 않고,
        // 테스트가 직접 MainWindow를 만든다.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            // 켤 때 받은 경로가 있으면 그것을 연 채 뜬다(런처가 이야기를 골라 열 때 — docs/PLAN.md §2.13). 없으면 마지막에 연 것.
            var session = Ked.Workspace.WorkspaceWire.Take();
            string? path;
            try { path = StartPath(desktop.Args); }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine(ex.Message);
                desktop.Shutdown(2);
                return;
            }
            var window = new MainWindow(ToolSettings.DefaultPath(), path, StartLine(desktop.Args), session != null);
            window.ConnectWorkspace(session, path);
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>명령줄에서 열 것을 고른다 — 이름 없는 첫 인자(<c>St.App.exe &lt;경로&gt;</c>). 없으면 null.</summary>
    internal static string? StartPath(IReadOnlyList<string>? arguments)
    {
        string? path = null;
        bool hasLine = false;
        for (int i = 0; i < arguments?.Count; i++)
        {
            string arg = arguments[i];
            if (string.IsNullOrWhiteSpace(arg)) continue;
            if (arg == "--line" && !hasLine && ++i < arguments.Count &&
                !string.IsNullOrWhiteSpace(arguments[i]) && !arguments[i].StartsWith("--", StringComparison.Ordinal))
            {
                hasLine = true;
                continue;
            }
            if (path != null || arg.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("St.App.exe <프로젝트 또는 연출 경로> [--line <줄 ID>]");
            path = arg;
        }
        if (hasLine && path == null) throw new ArgumentException("줄을 열 프로젝트 경로가 필요합니다.");
        return path;
    }

    internal static string? StartLine(IReadOnlyList<string>? args)
    {
        for (int i = 1; i < args?.Count; i++)
            if (args[i - 1] == "--line") return args[i];
        return null;
    }
}
