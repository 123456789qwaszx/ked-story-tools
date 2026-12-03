# 인수인계 — 런타임의 12-03 변경을 따라간다 (명세 표 · 코어 사본 · 연출 층 점검)

**상태(2026-12-03 — 끝): 2절 가 · 나 · 다 · 라를 지었다 — `43bf8bb` · `dc92705` · `80e7aef` · `480d49a`(이름 바꾸기) · 문서. 결정과 남은 것은 `../PLAN.md` §2.10.** 4절(`command-specs.json` — 작업공간 `a574df3`)과 3절(줄 태그의 딱지 — `../PLAN.md` §2.11)도 끝났다(12-04).

2026-12-03 · 쓴 곳: ked-vn-workspace의 세션(글이 서는 방식 · 화면의 띠) · **이 저장소의 코드는 고치지 않았다.**
그 세션에는 .NET이 없고 NuGet · .NET 내려받기 주소가 막혀 있어 빌드 · 시험을 돌릴 수 없었다. 소유자가 .NET이 되는 별도 세션에서 하기로 했다(12-03).

이 문서가 할 일의 차례다. 바뀐 것의 설명은 앞의 두 문서에 있다 — 함께 읽는다.

- `runtime-bigcard.md` — 큰 카드(`bigcard_open` · `bigcard_close`) · `cutin_panel`이 공개 런타임의 것이 됨
- `runtime-line-surfaces-and-bars.md` — 메신저 구간 명령 걷힘 · `#letterbox` 걷힘 · 화면의 띠(`screen_bars`) · 줄 태그(`#caption` · `#bare` · `#stack` · `#msg`)

## 0. 시작하기 전에

**커밋 `216c2f4`를 먼저 확인한다.** 다른 세션이 작업 폴더에 남긴 변경(연출 층 점검이 대사창 초상 `portrait`를 안다 — `StagingChecks.cs` · `SlotCast.cs` · 그 시험 · `PLAN.md` · `USER-GUIDE.md`)을
소유자의 말로 그대로 커밋했다. 글로 읽기에는 코드 · 시험 · 문서가 서로 맞지만 **빌드와 시험은 돌리지 못했다.**

```bash
dotnet build KedStoryTools.sln -c Release
dotnet test KedStoryTools.sln -c Release --no-build
```

여기서 떨어지면 그 커밋부터 고친다. 통과하면 아래로 간다.

`.git` 폴더에 `stale-…lock…`으로 시작하는 파일이 몇 개 있다 — 그 세션의 셸이 git의 잠금 파일을 지울 수 없어 이름을 바꿔 둔 것이다. 지워도 된다.

## 1. 런타임의 기준

| | |
|---|---|
| 공개 런타임 | `ked-presentation-runtime` · `feat/screen-bars` @ `f5ebc6fd`(`feat/line-surfaces` 위에 쌓였다. 둘 다 `dev`에 합치기 전일 수 있다 — 합쳐졌으면 `dev`의 그 뒤 커밋을 기준으로 잡는다) |
| 코어 사본의 지금 기준 | `refactor/overlay-screens` @ `8c89b42c`(`src/Ked.Presentation.Core/vendoring.md`) |
| 그 사이 코어(`Assets/Ked.Presentation/Core`)에서 바뀐 파일 | **셋뿐이다** — `Reduce/StageReducer.CutIn.cs`(+76) · `Reduce/StageReducer.cs`(+3) · `State/CutInState.cs`. 시험은 `Tests/EditMode/CutInTests.cs` |

글이 서는 방식 · 띠 · 대사창의 틀 · 그리는 차례 고침은 모두 코어 밖(`Playback` · `Stage` · 예제 UI)이다 — 코어 사본에는 닿지 않는다.

## 2. 할 일 — 이 차례로, 단계마다 전체 시험을 통과시키고 커밋한다

### 가. 명세 표 (`src/St.Spec/Spec`)

1. **본래 표(`StageCommandSpecTable.Core.cs`)에 더한다** — 종류는 화면. 자리는 그 묶음 곁에.
   - `screen_bars` — `Duration("0s")` · 위 높이 · 아래 높이 · `Ease()`. 높이는 화면 높이에 대한 비 0 ~ 1, 생략값 `0.124`(런타임 `ScreenBarsEffectController.DefaultHeight`).
     `Ranged(Number(…), 0f, 1f)` 꼴이 맞을 것이다 — 칸 이름은 `top` · `bottom`, 라벨은 「위 띠」 · 「아래 띠」쯤. **기다리지 않는다**(`waits` 없음).
     자리는 `screen_cover_clear` 바로 뒤가 읽기 좋다. 런타임의 표: `["screen_bars"] = c => EnqueueScreenBarsSpec(c.Arg(0, "0s"), Float(c, 1, 0.124), Float(c, 2, 0.124), c.Arg(3, ""))`.
   - `screen_bars_clear` — `Duration("0s")` · `Ease()`.
   - `bigcard_open` · `bigcard_close` — `runtime-bigcard.md` 「할 일」 2번 그대로.
2. **`cutin_panel`을 포크 표에서 본래 표로 옮긴다**(`cutin_open` 곁).
3. **`messenger_open` · `messenger_close`를 걷는다.** 그러면 포크 표(`StageCommandSpecTable.Fork.cs`의 `BuildForkSpecs`)에 남는 명령이 없다.
   - 정할 것: 포크 표라는 자리 자체를 남길지. 지금 포크에만 있는 커맨드는 없다(런타임 `runtime/FORK.md` — 남은 차이는 글 카드 종류와 메신저 화면의 모양뿐이고 둘 다 명령이 아니다).
     저장소 관습은 「안 쓰는 기능은 흔적 없이 지운다」다. 다만 `With(…)`로 표에 어휘를 얹는 길은 시험이 쓰고 있다 — 소유자에게 묻는다.
   - 걸리는 시험: `tests/St.Spec.Tests/StageCommandSpecTableTests.cs` 301 ~ 312행(포크 표의 이름 목록이 `cutin_panel` · `messenger_…`라고 본다) ·
     `tests/St.Spec.Tests/YarnLineReaderTests.cs` 355 ~ 385행(포크 어휘의 본보기로 `cutin_panel` · `messenger_open`을 쓴다 — 본보기를 지어낸 이름으로 바꾸면 된다).
   - 카탈로그 이름 `messenger_title` · `messenger_status` · `messenger_avatar` · `messenger_backdrop`을 다른 곳이 쓰는지 찾아 함께 걷는다.

### 나. 코어 사본 동기화 (`src/Ked.Presentation.Core`)

`vendoring.md`의 절차대로 `8c89b42c` → 1절의 기준. 바뀐 파일 셋과 시험 사본(`CutInTests` — 새 시험 가운데 폴드만 보는 것. `CutInPresetDBSO`를 쓰는 것은 뺀다 — `runtime-bigcard.md` 1번).
끝나면 `vendoring.md`의 원본 커밋 · 반입일을 고친다.

### 다. 연출 층 점검 (`src/St.Authoring/Reading/StagingChecks.cs`)

큰 카드를 컷인처럼 여닫는 화면으로 안다. 지금 컷인을 이름으로 가르는 자리가 넷이다.

| 행(216c2f4 기준) | 지금 | 고칠 것 |
|---|---|---|
| 131 | `command.Name is "cutin_close" or "insert_close"` | `bigcard_close`를 더한다 |
| 163 | `command.Name is not ("cutin_open" or "insert_open")` | `bigcard_open`을 더한다 |
| 199 ~ 201 | `ScreenEvent` — `"cutin_open" => (…, true)` · `"cutin_close" => (…, false)` | `bigcard_open` · `bigcard_close`를 같은 꼴로(첫 인자가 화면 이름, 비면 `stage01`) |

작업공간의 짝 `tools/stage/staging_checks.py`가 이미 그렇게 한다(그 저장소 `e3329b3`) — 두 쪽이 같은 규칙이어야 한다. 시험은 `StagingChecksTests`에 컷인의 것과 같은 꼴로 더한다.

띠(`screen_bars`)는 점검할 것이 없다 — 세우고 걷지 않은 채 장면이 끝나도 오류가 아니다(장면 끝에 걷힌다).

### 라. 문서

`docs/PLAN.md`에 결정과 상태 · `docs/CLI.md`(`st`의 출력이 바뀌면) · `docs/USER-GUIDE.md`.

## 3. 따로 정할 것 — 줄 태그의 딱지

지금 코드에서 줄 태그(`#portrait` · `#thought` …)를 화면 · `st read`가 어떻게 보이는지 그 세션에서는 보지 못했다.
보이는 자리가 있다면 새 이름(`#caption` · `#bare` · `#stack` · `#msg…`)을 알게 하고, 걷힌 `#letterbox`는 옛 이름으로 알린다. 자리가 없다면 할 일이 아니다.

## 4. 끝난 뒤

- 작업공간의 `catalog/command-specs.json`(`tools/stage/yarn_check.py --specs`가 읽는다)이 이 저장소에서 내는 것이라면 다시 낸다 — 새 명령 넷이 들어가야 한다.
- 디렉터(`ked-story-director`)의 노드 유형은 **지금 건드리지 않는다**(소유자 12-03).
- 프로젝트 문서 `claude/설계-글이-서는-방식-진행.md`의 6단계 칸에 이 저장소의 커밋을 적는다.

## 그때까지

합치기(`st compose`)는 연출 쪽 글을 그대로 옮기므로 지금도 돈다 — 작업공간의 연출 층에는 이미 `screen_bars` · `bigcard_open` · `#caption` · `#bare`가 들어 있고, 12-03에 여러 번 합쳐 Unity에서 확인했다.
명세 표에 없는 동안 화면과 `st read`는 새 커맨드를 모르는 것으로 보일 것이다(확인하지 못했다).
