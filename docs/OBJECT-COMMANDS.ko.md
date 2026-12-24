# 캐릭터 객체 선택과 명령의 적용 범위

## 검토 방법

Story Tools에서 대사의 낱말이나 시간 위치를 지정하고 하단의 「객체」 탭을 누른다. 객체 표의 **슬롯 키와 표시 상태가 적힌 버튼**을 눌러 대상을 선택한다. 배역 버튼은 캐스팅 편집, 속성 버튼은 해당 명령의 편집, ＋는 명시적인 새 명령 추가다. 선택만으로 대본은 바뀌지 않는다.

타이밍 탭에서 전체·강조·선택만을 바꿔 본다. 강조가 기본이다. 선택만 보더라도 전체 대사의 시간과 다른 명령에 의한 지연은 유지된다. F2에서 새 캐릭터 명령을 열면 대상 칸에 슬롯 키가 들어간다. 해제하면 이후 추가부터 직접 고른다. Player로 선택 정보를 보내지 않는다.

## 조사 범위와 판정 근거

2026-12-24 작업 시점의 두 등록표를 대조했다. 런타임 브리지의 85개 이름이 모두 편집기 명세에 있다. 편집기에는 앵커 밖에서 처리하는 대사창 배치 명령 두 개가 더 있다. 아래는 코드에서 확인한 대상과 편집 규칙이다. 모든 명령을 Player에서 각각 재생한 결과는 아니다.

- 실행 등록과 인자 순서는 형제 저장소 ked-presentation-runtime의 Assets/Ked.Presentation/Playback/CommandBridge/CommandBridge.Table.cs에 있다.
- 같은 폴더의 CharRigSetup, ShotResponse 등 명령별 구현과 Core/Reduce/StageReducer.*의 목표값 계산을 대조한다. 캐스팅 시 복원 축은 StageReducer.Anchor.cs의 목록을 따른다.
- 편집기의 인자 형식은 [등록표](../src/St.Spec/Spec/StageCommandSpecTable.Commands.cs), 자동 입력 대상은 [CharacterCommands.cs](../src/St.Authoring/Reading/CharacterCommands.cs), 시점별 소속은 [StageHistory.cs](../src/St.Authoring/Reading/StageHistory.cs)에서 확인한다.
- Classic과 Cycle의 sample-project/stories/*/staging/*.yarn에서 줄별 첫 번째 at 명령을 집계했다. Classic 442건 중 place 29건, focus_scale 24건, face_swap 45건이다. Cycle 82건 중 place 4건, motion 15건이며 focus_scale은 없었다. 예를 들어 Classic의 db01_023은 여러 슬롯의 배율을 첫 대사 전에 각각 조정한다. 이 용례에서 화자 여부를 추론할 수 없다.

## 자동 입력하는 명령

기존 캐릭터 슬롯을 첫 인자로 받는 아래 명령만 허용한다. 실제 추가할 위치에 선택한 슬롯이 존재하고 같은 키가 다른 대상으로 해석되지 않아야 한다.

| 명령 | 무엇이 바뀌는가 | 편집 시 주의점 |
|---|---|---|
| `cast` | 배역 → 포즈 → 표정 → 역할 앵커 적용 | 기본 위치·누적 이동과 초상 연기 변환이 초기화된다. 슬롯의 누적 회전·구도 보정·깊이는 유지된다. 등장은 별도다. |
| `pose` | 의상·포즈와 해당 역할 앵커 | 기존 배치와 연기 축을 초기화하지 않는다. |
| `face`, `face_swap` | 표정 즉시 교체 또는 전환 | 목표 표정이 같아도 전환 길이와 원본 명령을 보존한다. |
| `mirror` | 방향 지정 또는 토글 | 현재 방향과 전환 지시를 구분한다. |
| `place` | CharSlot_Track의 절대 위치 | 누적 이동과 구도 보정을 더해 저장하지 않는다. |
| `left`, `right`, `up`, `down`, `move_reset` | 슬롯의 가로·세로 이동량을 누적하거나 두 축을 0으로 복원 | 원래 위치는 유지된다. |
| `rotate_by`, `rotate_reset` | CharSlot_SwayPivot의 상대 회전과 초기화 | 새 회전에는 변화량을 입력한다. |
| `depth` | 깊이 레벨 | 깊이 곡선·리그 설정에 따라 크기, Y와 그리는 순서에 관여한다. |
| `focus_move`, `focus_rotate`, `focus_scale`, `focus_reset` | CharFocus 계층의 별도 위치·발밑 회전·발밑 배율을 절대값으로 지정 | 구도 보정이다. 초기화는 위치 (0,0), 각도 0, 배율 1을 함께 지정한다. 화자 변경이나 다음 대사에서 자동 복귀한다고 가정하지 않는다. |
| `char_move_to` | CharacterPortrait_Track에 이동량을 더한다 | 현재 브리지는 MoveBy의 상대 모드와 YarnUnitParser.Parse를 사용한다. 음수는 0으로 처리한다. 정적 합계에는 모션의 중간값이 포함되지 않는다. |
| `char_rotate_to`, `char_scale_to` | 초상 연기 축의 목표 각도와 배율 | 슬롯의 누적 회전, 깊이, 구도 보정과 별개다. |
| `motion` | 캐릭터 모션 클립 실행 | 클립 채널의 상대·절대 모드와 재생 인자를 유지한다. |
| `emoji`, `emoji_off` | 이모지 표시와 제거 | 제거할 이름 생략 시 해당 슬롯의 이모지를 모두 내린다. |
| `fade_in`, `fade_out`, `fade` | 가시성·불투명도 | 숨김은 슬롯 소멸이 아니다. |
| `char_visual`, `char_visual_focus`, `char_visual_defocus`, `char_visual_dim`, `char_visual_silhouette`, `char_visual_inner_rim`, `char_visual_outer_rim`, `char_visual_clear` | 프리셋과 세기로 비주얼 스타일 지정 또는 해제 | 블러와 두 림은 프리셋의 채널이다. 개별 토글로 합성하지 않는다. |
| `dim` | 단일 리그에 검정을 곱한다 | 배경에도 쓸 수 있다. 비주얼 프리셋 및 무대 전체의 감광과 구별한다. |

## 선택한 슬롯을 자동 입력하지 않는 명령

| 명령 | 대상과 판단 |
|---|---|
| `slot`, `actor` | 새 슬롯 선언과 별칭 등록이다. actor의 두 번째 인자가 기존 슬롯이다. 두 명령은 소속 막대에 포함하지만 입력 칸을 덮지 않는다. |
| `pause` | 같은 앵커에서 뒤 명령을 지연한다. 대상별 필터로 이 지연을 제거하지 않는다. |
| `shot_zoom`, `shot_pan`, `shot_focus`, `shot_reset` | 렌즈의 절대 축과 렌즈 복원이다. shot_focus는 줌 시 층이 벌어지는 기준이 되는 무대 좌표다. |
| `shot_track`, `shot_dolly`, `shot_roll`, `shot_reset_all`, `shot_shake` | 카메라 이동·회전, 전체 구도 복원, 일시적 흔들림이다. |
| `bg_spawn`, `bg_sprite`, `bg_fade_in`, `bg_fade_out`, `bg_move`, `bg_scale` | 배경 생성·소재·표시·상대 이동·배율을 다룬다. |
| `stage_mask`, `stage_mask_reset` | 무대 마스크 프리셋과 전체 마스크 복원이다. |
| `insert_open`, `insert_close`, `cutin_open`, `cutin_close`, `cutin_panel`, `bigcard_open`, `bigcard_close` | 덮는 무대를 열고 닫거나 컷인 판을 교체한다. 닫으며 사라진 슬롯의 선택을 해제한다. |
| `popup`, `popup_close` | 그림 팝업을 열고 닫는다. |
| `stage_dim`, `stage_dim_reset` | 지정 무대의 리그를 어둡게 하거나 전체 감광을 초기화한다. |
| `portrait`, `portrait_close` | 대사창 초상이다. 첫 인자는 캐릭터 리소스 키다. |
| `bgm`, `stop_bgm`, `sfx`, `stop_all_sfx`, `voice`, `stop_voice` | 음원과 재생 채널을 다룬다. |
| `screen_cover`, `screen_cover_clear`, `screen_bars`, `screen_bars_clear` | 화면 덮개와 상하 바를 설정하거나 걷는다. |
| `screen_flash`, `screen_flash_clear`, `screen_vignette`, `screen_vignette_clear`, `screen_noise`, `screen_noise_clear` | 화면 효과 프리셋과 해제 명령이다. |
| `surface_layout`, `surface_reset` | 편집기 명세에 별도로 등록된 즉시 실행 명령이다. |

## 선택 수명과 한계

- 같은 배우가 두 자리에 서면 슬롯별로 선택한다. 소속 판정은 해당 명령이 실행되기 직전의 별칭·캐릭터 바인딩을 사용한다. 같은 이름의 배경, 음원, 프리셋은 포함하지 않는다.
- 장면과 무대, 선언 노드·대사 ID·앵커·슬롯 키·동일 앵커 내 선언 순번으로 선택을 추적한다. 같은 자리의 재캐스팅은 유지한다. 재선언, 소멸, 장면 변경, 확인되지 않는 선행 경로와 외부 대본 갱신에서는 이전 선택을 이어 쓰지 않는다.
- 대사 끝 추정값과 새 명령의 삽입 위치를 분리한다. 이전 시점에 없던 자리를 자동 입력하지 않는다. 카드는 여러 대상을 포함할 수 있어 기존 인자를 유지한다.
- Player 선택 표시와 클릭 수신, 실제 보간값 조회는 이번 범위에서 제외한다.
