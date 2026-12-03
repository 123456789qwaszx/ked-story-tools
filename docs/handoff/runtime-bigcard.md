# 런타임에 생긴 커맨드 셋을 들인다 — 큰 카드 · cutin_panel (2026-12-03)

**상태(2026-12-03 — 끝): 「할 일」 1 ~ 4를 `runtime-1203-sync.md`의 차례로 지었다 — `../PLAN.md` §2.10.**

2026-12-03 · 쓴 곳: ked-vn-workspace의 버그 세션(컷인 흰빛 · 이모지) · **이 저장소의 코드는 고치지 않았다** — 그 세션에는 .NET이 없어 빌드 · 시험을 돌릴 수 없었고, 작업 트리에 커밋되지 않은 다른 일(`StagingChecks` — 대사창 초상)이 있었다.

## 런타임에서 바뀐 것

공개 런타임 `fix/cutin-flash-emoji`(`refactor/overlay-screens` `8c89b42c` 위 — `dev`에 합치기 전) · 작업공간 포크에는 들어가 있다(`runtime/FORK.md` 1절 12-03).

| 커밋 | 무엇 | 이 저장소에 닿는 것 |
|---|---|---|
| `de58e026` | 이모지가 몸짓을 따라간다(로케이터가 `CharacterPortrait_Shake` 밑에) | 없다 — 코어 · 어휘는 그대로다 |
| `761955bc` | `cutin_panel`이 공개 런타임의 것이 됐다 | 명세 표의 자리 · 코어 사본(폴드에 `cutin_panel` 갈래) |
| `31b95c40` | **큰 카드** — `bigcard_open 이름 바탕 left\|right [x=0u] [y=0u] [배율=1]` · `bigcard_close 이름`(런타임 `docs/PLAN_cutin.md` §5.2) | 명세 표 · 코어 사본 · 연출 층 점검 |

## 할 일

1. **코어 사본 동기화**(`src/Ked.Presentation.Core/vendoring.md`의 절차) — `8c89b42c` → `31b95c40`. 바뀐 파일: `Reduce/StageReducer.cs` · `Reduce/StageReducer.CutIn.cs`(`ApplyCutInPanel` · `ApplyBigCardOpen`, `bigcard_close`는 `ApplyCutInClose`) · `State/CutInState.cs`(`CutInShape` — `Panel` · `BigCardLeft` · `BigCardRight`, 생성자의 끝 인자). 시험 사본: `CutInTests`의 새 시험 다섯 가운데 폴드만 보는 넷(`큰_카드의_오른쪽은_왼쪽의_거울이다`는 `CutInPresetDBSO`를 써서 뺀다).
2. **명세 표**(`src/St.Spec/Spec/StageCommandSpecTable.Core.cs` — 종류는 화면):
   - `bigcard_open` — `Screen()` · 바탕(`Name("background", "바탕", "background")` — `bg_sprite`와 같은 목록) · 쪽(토큰, `left` · `right` — 생략값 없음) · `X("0u")` · `Y("0u")` · `Scale("1")`. x · y는 **정해진 자리에서 옮기는 만큼**, 배율은 정해진 크기에 곱한다 — 보통 적지 않는다. 자리 · 모양은 런타임의 프리셋이 든다.
   - `bigcard_close` — `Screen()` 하나. 흐려져 닫힌다(모양을 고르지 않는다). 안의 슬롯이 함께 사라진다.
   - `cutin_panel`을 `StageCommandSpecTable.Fork.cs`에서 `Core.cs`로 옮긴다(이제 포크만의 어휘가 아니다 — 포크에 남는 것은 메신저 둘).
3. **연출 층 점검**(`src/St.Authoring/Reading/StagingChecks.cs`) — `bigcard_open`은 `cutin_open`처럼 화면을 열고, `bigcard_close`는 `cutin_close`처럼 닫는다: 닫지 않은 화면 닫기 · 세우고 열지 않음 · 여는 줄에서 숨은 것(③). 작업공간의 짝 `tools/stage/staging_checks.py`는 같은 날 고쳤다(그 저장소 `e3329b3`) — 두 쪽이 같은 규칙이어야 한다.
4. `docs/PLAN.md`에 상태 · `docs/CLI.md`에 바뀐 것이 있으면 적는다.

## 그때까지

합치기(`st compose`)는 연출 쪽 글을 그대로 옮기므로 지금도 돈다 — 작업공간 샤통 3편의 연출 층에 `bigcard_open` · `bigcard_close`가 여덟 줄 들어 있다. 명세 표에 없는 동안 화면과 `st read`는 그 커맨드를 모르는 것으로 보일 것이다(확인하지 못했다).
