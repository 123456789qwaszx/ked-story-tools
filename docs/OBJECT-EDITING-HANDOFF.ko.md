# 객체 중심 연출 편집 인수인계

2026-12-24 기준. [원래 설계와 검증 시나리오](OBJECT-EDITING-PLAN.ko.md) · [Codex 실행 지시서](OBJECT-EDITING-CODEX.ko.md)

## 작업자가 경험해야 할 변화

연출가는 대사에서 타이밍을 고르고 하단에서 인물을 찾는다. 그 인물의 표정을 누르면 해당 시점에 표정을 넣거나 수정할 수 있다. 화면을 오가는 동안 대사와 타이밍은 유지된다.

예를 들어 같은 maru가 왼쪽과 오른쪽에 서 있을 때 오른쪽의 표정만 바꾸려면 두 자리의 포즈와 위치가 한눈에 보여야 한다. 오른쪽을 누른 뒤 캐릭터 이름으로 다시 검색하면 잘못된 자리를 고를 수 있다. 선택은 무대와 슬롯 키, 그 슬롯이 생성된 시점까지 추적한다. 같은 키가 다시 선언되면 이전 선택이 유효한지 확인한다.

선행 개편은 아래 세 가지다.

1. 새 장면의 첫 대사 전에 기본 5자리의 실제 `slot` 명령을 준비한다. 설정에서 수를 정하고 0으로 끌 수 있다. 캐스팅은 자리를 골랐을 때 진행한다.
2. 하단에서 빈 자리와 캐스팅된 자리를 함께 보여 준다. 캐릭터·포즈·표정·기본 배치(place)·포커스용 임시 이동량·깊이·블러·림 효과를 자리별로 비교한다.
3. 각 속성에서 직접 명령을 추가하거나 수정한다. F2는 계속 사용할 수 있다. 이후 선택을 타임라인과 연속 편집에 연결하고 Player 실측값을 보강한다.

## 저장소와 시작 상태

로컬 공통 경로는 `C:\Users\river\Documents\GitHub`다. 기존 두 폴더를 한 세션에서 열고 각 저장소의 현재 상태를 다시 확인한다.

| 저장소 | 인수 시점 dev | 역할 |
|---|---|---|
| ked-story-tools | `d9e839a` | 설계서까지 반영. O01 구현부터 시작한다. |
| ked-presentation-runtime | `95bca152` | 진행 흐름과 명령 실행, 리그 상태의 기준. 당시 `sample-project/`가 Git 미추적 상태였다. 보존한다. |

원본 계획서의 문서 작성 범위는 이전 작업에 해당한다. 이 인수인계에서 새로 시작하는 개발 단위는 O01이다. 두 저장소의 HEAD가 바뀌었으면 현재 코드를 우선 확인하고 차이를 기록한다. 이전 커밋으로 되돌리지 않는다.

## 두 저장소를 함께 읽어야 하는 이유

편집기에서 첫 줄을 찾는 일과 게임이 그 줄에 어떤 상태로 들어오는지 확인하는 일은 별개다. 이미 캐스팅된 키를 다시 선언하면 기존 연출에 영향을 줄 수 있다. 자동 준비를 허용하려면 생성 근거, 실행 진입점, 이전 리그의 수명 세 가지가 모두 필요하다.

아래 런타임 경로는 `Assets/Ked.Presentation/` 기준이다.

| 확인할 사항 | Story Tools | Presentation Runtime |
|---|---|---|
| 어느 장면이 새로 생겼는가 | `src/St.Authoring/Composing/ComposeFolder.cs`, `StoryLink.cs`에서 신규 생성과 재합성 구분 | `ProgressionHost/SceneRunner.cs`에서 장면 진입과 에피소드 실행 구분 |
| 첫 명령이 실행되는 위치 | `src/St.Authoring/Reading/ScriptLibrary.cs`의 장면·에피소드·대사 연결, LineEditor의 Pre 판정 | `SceneRunner`의 `CurrentEpisode.DialogueEntryId`, 선택 후 `AdvanceTo`와 `IsSameScene`, `Playback/Host/ScenePresentation.cs` |
| 슬롯 생성과 재선언의 영향 | `src/St.Spec/Spec/StageCommandSpecTable.Commands.cs`, `SlotTimeline.cs`, `StageHistory.cs` | `Playback/CommandBridge/CommandBridge.Table.cs`와 `CommandBridge.CharRigSetup.cs`, `Stage/Character/Commands/SetupCharRigCommand.cs`, `Stage/Character/Rig/CharacterRigRegistry.cs`, `Core/Reduce/StageReducer.Slot.cs` |
| 화면에서 보이는 효과 | 시점별 상태와 명령 출처를 분리해 조회 | `Stage/Character/Commands/CharVisualFocusCommandCharR.cs`, `Stage/Character/Visual/CharacterVisualFocusPresetDBSO.cs`에서 프리셋과 강도 확인 |
| 실시간 상태를 받을 수 있는가 | `src/St.Authoring/Playing/LivePreviewClient.cs`, `src/St.App/MainWindow.LivePreview.cs` | `Playback/Studio/LivePreviewPump.cs`, `LivePreviewServer.cs`, `ProgressionHost/StudioSceneCapture.cs`, `Stage/Equivalence/StageStateCapture.cs`에서 실제 응답 범위 확인 |

`src/Ked.Presentation.Core`는 런타임에서 가져온 사본이다. 직접 수정하지 않는다. 공통 동작을 바꿀 필요가 확인되면 런타임 원본과 테스트를 먼저 변경하고 `src/Ked.Presentation.Core/vendoring.md`에 따라 필요한 범위만 동기화한다. 명령 인자·기본값은 런타임 테이블과 St.Spec 양쪽에서 대조한다.

## 확인된 사례와 아직 모르는 부분

- Classic의 `sample-project/stories/dune_bazaar/staging/dune_bazaar_01_camp.yarn`에서 `db01_023`에 여섯 자리가 있다. `maru_a`와 `maru_b`는 같은 배우다. 뒤의 `guard_c`는 card 무대다. 기본값 5 때문에 여섯 번째 자리를 지우거나 두 maru를 합치면 안 된다.
- Cycle의 `sample-project/stories/cycle/staging/ch_meet_ch_meet_scene.yarn`에서 `cy_meet_001`은 배경을 준비하고 `cy_meet_002`에서 seoha가 등장한다. 첫 줄이 비어 보여도 기존 장면이다. 두 샘플은 각각 형제 저장소 `ked-template-classic`과 `ked-template-cycle`에서 찾는다.
- `slot s1 stage00 14`의 두 번째 인자는 무대다. 기본 무대와 깊이를 쓰면 `<<at in slot s1>>`처럼 줄일 수 있다. `in`은 예시다. 기존 위치 0 표지가 `pre`라면 그 이름을 쓴다. 이전 임시 대본 시험에서 두 이름 모두 다섯 명령 추가와 일괄 Undo가 됐다. 표지 없이 `in`을 지정한 경우 거절됐다.
- 장면 전환 때 실제 리그가 언제 비워지는지, 직접 실행과 복원에서도 같은지, 신규 생성이 도구 밖에서 이뤄질 때 어떤 증거가 전달되는지는 조사 대상이다. `shot_reset_all`만 보고 전체 리그 소멸을 단정하지 않는다.
- 편집기의 정적 계산과 Player의 재생 중 관측값을 구분한다. 프리셋을 읽을 수 없는 경우 블러와 림을 ‘미확인’으로 표시한다. 이동 중인 객체는 명령의 목표값과 순간 위치가 다를 수 있다.

## 유지할 사용자 경험

- 창 너비와 관계없이 현재의 좁은 배치를 유지한다. 상단 챕터·장면·에피소드 선택 방식은 사용자 설정을 유지한다.
- F2 통합 창에서 왼쪽 카탈로그와 오른쪽 명세, 선택 강조를 유지한다. 카테고리 버튼은 펼쳐 둔다. 드롭다운으로 바꾸지 않는다.
- 객체를 눌러도 기존 편집기와 검증·저장·실행 취소 경로를 공유한다. 이전 대사에서 물려받은 표정을 이 대사에서 바꿀 때 이전 대사의 원본은 그대로 둔다.
- 파일을 외부에서 재정렬하면 같은 순번이 다른 사람을 가리킬 수 있다. 저장 직전에 대상과 원문을 대조한다. 같은 항목을 다시 눌러도 입력 중인 값이 사라지지 않게 한다.
