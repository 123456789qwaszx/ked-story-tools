# 런타임에서 바뀐 것 — 글이 서는 방식 · 화면의 띠 (2026-12-03)

**상태(2026-12-03): 명세 표(`screen_bars` · `screen_bars_clear`, 메신저 둘 걷기)는 지었다 — `../PLAN.md` §2.10. 줄 태그의 딱지는 보일 자리가 없어 소유자가 정한다(§2.10 남은 것 ②).**

공개 런타임(`ked-presentation-runtime`)과 작업공간 포크에서 2026-12-03에 바뀐 것 가운데 이 저장소가 따라가야 할 것을 적는다.
이 세션에는 .NET이 없어 여기 코드는 고치지 않았다 — 고칠 곳만 적는다. 앞의 것은 `runtime-bigcard.md`(큰 카드 · `cutin_panel`)다.

근거: 공개 런타임 `docs/PLAN_line-surfaces.md`(§3 줄 태그 · §7 대사창의 틀) · `docs/PLAN_screen-cover.md` §8, 프로젝트 문서 `claude/설계-글이-서는-방식-진행.md`.

## 1. 걷힌 것

| 무엇 | 대신 |
|---|---|
| 명령 `messenger_open` · `messenger_close` | 없다 — 메신저 줄은 `#msg`로 시작하는 줄 태그가 고르고, 이어지는 동안이 한 대화다. 방의 설정은 대화 첫 줄의 태그(`#msg_me=` · `#msg_room=` · `#msg_status=` · `#msg_avatar=` · `#msg_back=`) |
| 줄 태그 `#letterbox`(종류 `LetterBox`) | 띠는 명령 `screen_bars`, 글의 모양은 `#caption`(종류 `Caption` — 번호 2 그대로) |

## 2. 새로 생긴 것

**명령** — 런타임의 커맨드 표(`Playback/CommandBridge/CommandBridge.Table.cs`)에 있다. 여기 명세 표(`src/St.Spec/Spec/StageCommandSpecTable.Core.cs`)에 적는다.

| 명령 | 인자 (생략값) | 종류 |
|---|---|---|
| `screen_bars` | 시간(`0s`) · 위 높이(`0.124`) · 아래 높이(`0.124`) · 이징(Linear) — 높이는 화면 높이에 대한 비 0~1 | 화면 연출 — `screen_cover`와 같은 묶음. 기다리지 않는다 |
| `screen_bars_clear` | 시간(`0s`) · 이징(Linear) | 위와 같다 |

세우면 걷을 때까지 여러 줄에 남는다(덮개 `screen_cover` … `screen_cover_clear`와 같은 짝). 장면이 끝나면 걷힌다.

**줄 태그(대사창 종류)** — 명령이 아니라 줄 끝의 꼬리표다.

| 태그 | 뜻 |
|---|---|
| `#stack` | 쌓이는 글 — 대사창 없이 한 줄씩 쌓인다(공개 종류 `Stack = 8`) |
| `#msg` … | 메신저 말풍선(공개 종류 `Messenger = 7`). `#msg=system` · `#msg=sticker:<키>` · `#msg=photo:<키>` · `#msg_now` · `#msg_typing=<초>` |
| `#caption` | 가운데 자막 「화자 : 글」 — 한 번에 선다 |
| `#bare` | 판 없는 대사 — 대사창 그림 없이 이름 · 가는 선 · 글(공개 종류 `Bare = 9`) |

꼬리표는 `#`에서만 끊긴다 — 값에 빈칸이 들어갈 수 있다(`#msg_room=늦은 밤의 방`).

## 3. 여기서 볼 곳

- `St.Spec`의 명세 표 — `screen_bars` · `screen_bars_clear`를 더하고, 포크 표에 남아 있다면 `messenger_open` · `messenger_close`를 걷는다.
- `StagingChecks` — 띠는 짝이 있는 상태 명령이다(세우고 걷지 않은 채 장면이 끝나는 것은 오류가 아니다 — 장면 끝에 걷힌다).
- 줄 읽기 — 줄의 종류 딱지를 보인다면 `#caption` · `#bare` · `#stack` · `#msg`를 알고, `#letterbox`는 옛 이름으로 알린다.
- 작업공간의 연출 층은 이미 고쳤다(`#letterbox` 19줄 → `screen_bars` + `#caption` / `#bare`, 작업공간 `e040a00`). 합치기(`st compose`)는 이 꼬리표 · 명령을 글 그대로 옮기므로 고칠 것이 없다.
- 디렉터(`ked-story-director`)의 노드 유형(메신저 · 쌓이는 글 · 자막 · 판 없는 대사)은 내보낼 때 위의 줄 태그를 붙이면 된다 — 그 저장소의 일이다.
