using System.Collections.Generic;

namespace Ked.Presentation.Core
{
    public sealed partial class StageCommandSpecTable
    {
        // ── 포크의 어휘 ──────────────────────────────────────────────────────────
        // 공개 런타임에는 없고 작업공간 포크(ked-vn-workspace runtime/FORK.md)에만 있는 커맨드. 2026-11-29에 이 저장소가 넘겨받아 적는다.
        // 적는 법은 StageCommandSpecTable.Core.cs와 같다. 바로 실행하는 명령은 immediate: true.
        //   cutin_panel       포크의 커맨드 표에 있다(CommandBridge.Table.cs · CommandBridge.CutIn.cs) — 열린 컷인의 판 그림만 바꾼다. 컷인은 화면
        //   messenger_open    포크의 브리지가 쌓지 않고 바로 실행한다(CommandBridge.Control.cs) — 기록의 상태만 바꾸고 화면은 다음 줄이 고른다.
        //   messenger_close   종류는 세우기(docs/PLAN.md C3 — surface_layout과 같다)
        // 공개 런타임의 대본에는 나오지 않는다 — 표에 있어도 해가 없다. 공개 몫만 보려면 StageCommandSpecTable.Core.
        private static IEnumerable<StageCommandSpec> BuildForkSpecs()
        {
            yield return new("cutin_panel", CommandKind.Screen, "열린 컷인의 판 그림만 바꾼다(창 · 자리 · 배율은 그대로)",
                new[] { Stage("stage01"), Name("panel", "판", "cutin_panel") });

            // 인자 다섯은 모두 적지 않아도 된다 — 빈 칸은 "-".
            yield return new("messenger_open", CommandKind.Setup, "메신저 구간을 연다",
                new[]
                {
                    new CommandArgSpec("me", "나", ArgKind.Name, optional: true, catalog: "speaker", note: "오른쪽에 서는 화자 이름"),
                    new CommandArgSpec("title", "방 이름", ArgKind.Name, optional: true, catalog: "messenger_title", note: "머리글의 글 — 목록이 아니라 적는 글이다"),
                    new CommandArgSpec("status", "상태 글", ArgKind.Name, optional: true, catalog: "messenger_status", note: "머리글의 글 — 목록이 아니라 적는 글이다"),
                    new CommandArgSpec("avatar", "머리글 초상", ArgKind.Name, optional: true, catalog: "messenger_avatar"),
                    new CommandArgSpec("backdrop", "바탕", ArgKind.Name, optional: true, catalog: "messenger_backdrop",
                        note: "dim · dim:<밝기 비> · black · keep. 적지 않으면 dim"),
                }, immediate: true);
            yield return new("messenger_close", CommandKind.Setup, "메신저 구간을 닫는다", immediate: true);
        }
    }
}
