using System.Text;
using St.Authoring.Playing;

namespace St.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        // 받아 읽는 프로그램이 청하면 UTF-8로 낸다 — 무엇을 쓰기 전에 정한다(StCli.Utf8Option).
        if (args.Contains(StCli.Utf8Option))
        {
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }

        NoteLocation();
        return StCli.Run(args, Console.Out, Console.Error);
    }

    // 돌 때마다 제 자리를 PC의 한 곳에 적는다(StLocation) — ked-story-director가 읽어 합치기를 부른다.
    // 못 적어도 하던 일은 한다 — 표준 오류에 한 줄만 남긴다(표준 출력은 결과뿐이다).
    // 시험이 부르는 StCli.Run에는 두지 않는다 — 시험이 이 PC의 진짜 자리를 고치면 안 된다.
    private static void NoteLocation()
    {
        if (StLocation.Own(Environment.ProcessPath, AppContext.BaseDirectory) is { } executable
            && StLocation.Write(PlayerOutside.DefaultProgramsFolder(), executable) is { } problem)
        {
            Console.Error.WriteLine($"경고: {problem}");
        }
    }
}
