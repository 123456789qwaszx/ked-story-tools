# L08 저장소별 완료 보고 · ked-story-tools

- 저장소 `ked-story-tools` · 브랜치 `dev` · 기준 `31f5b0a0a5cca01ec39a834fdb0f9fb85e93b84f` · 공통 자료 L08-4A~D 1.0 (2026-12-25)
- 구현 및 회귀 테스트 커밋 `3db8b6abc0af17244e252c51003ae14ae18bc36b`. 릴리스와 고정 버전 변경 없음.
- `src/St.Authoring/Composing`의 ProjectFolder, StoryLink, Playback, ComposeFolder에서 제작 명세, 경로, 목차, 줄 참조, 출력 소유권과 지문을 검사한다. 이전 출력과 지문이 다르면 합성 전체를 보류한다. 반영 중 예외가 발생하면 백업을 복구한다.
- `src/St.Authoring`의 Editing, Scripts, Reading, Playing 및 `src/St.App`, `src/St.Cli`에서 단일 연출 경로와 재생 요청을 적용했다. Workbench 대상은 절대 경로 `story/staging`이며 연결된 편집기는 합성을 미리 검사만 한다.
- `tests/Shared`, `tests/St.Authoring.Tests`, `tests/St.App.Tests`, `tests/Test-L08.ps1` 및 `docs/CLI.md`, `docs/USER-GUIDE.md`를 갱신했다. 전체 52개 파일은 `git show --name-only 3db8b6a`로 확인할 수 있다.
- 제품 코드와 현행 안내에서 구형 이야기 선택, `stories/<name>`, `game/story/<name>`, `compose.json`, `--dialogue`, `--out`, `--force`, `--story`, 공용 player.txt 자동 실행을 제거했다. 구형 경로와 인수 문자열은 거부 시험과 과거 계획·릴리스 기록에 남았다. `--line`은 편집 줄을 지정하는 Tools 인수이고 Player에는 `--preview-line`을 보낸다.

| 검증 항목 | 입력·명령 및 환경 | 기대 결과 | 실제 결과와 증거 | 판정 |
|---|---|---|---|---|
| 공통 자료 검사 | PowerShell 7.6.9, `pwsh -NoProfile -File ../ked-launcher/docs/L08/Test-L08.ps1` | 고정 입력 통과 | PASS L08-4C, 종료 0 | 통과 |
| 기존 빌드와 회귀 테스트 | Windows, .NET SDK 10.0.302, `dotnet test --no-restore -m:1 -p:UseSharedCompilation=false` | 솔루션 빌드와 갱신된 전체 시험 통과 | Core 589, Spec 71, Authoring 348, App 255. 총 1,263개, 실패·건너뜀 0, 종료 0 | 통과 |
| 담당 저장소의 새 계약 테스트 | 아래 통합 명령, 한글과 공백이 든 별도 임시 사본 | classic의 두 명령과 대사 전용 장면 유지, 빈 staging 생략 | 막차의 shot_reset_all과 shot_zoom 유지, 종점은 원문과 SHA-256 동일. dialogue 소유자 Director, empty 사용처 검사 실패 및 폴더 무생성, cycle 검사 성공 | 통과 |
| 손상·실패·복구 | 없는 줄, 외부 수정, 기록 파일 잠금, 삭제 대상 변경, 중복 줄, 누락 Yarn, 상위 이동, 잘못된 일정 | 오류를 반환하고 마지막 성공본 및 외부 변경 보존 | 합성 CLI 종료 1, held 확인. 기록 교체 실패 시 앞 장면 복원. 사용처 4개 손상 사본 모두 종료 1과 ok=false | 통과 |
| 다른 제품과 실물 연동 | Director 로컬 Vn.Authoring.dll, Tools st.exe | 원고 수정 후 재합성, 마지막 연출 삭제 확인 후 Director 반환 | ProjectStore.Load → DirectorSave.ExportCopy → st compose → DirectorSave.Save(confirmRemoval=true). DialogueYarn 두 개와 .composed.json 제거 확인. PASS Director export and confirmed removal, PASS L08 Story Tools, 종료 0 | 통과 |
| 다른 제품과 실물 연동 | Assets GUI, Launcher·Workbench·Unity Player, ZIP | 제품 간 왕복 | 실제 제품 설치 및 실행은 이번 검증 범위에서 제외했다. Workbench 파이프는 테스트 상대와 확인했다. | 미실행 |

초기 병렬 테스트는 출력 없이 대기해 중단했다. 샌드박스에서 로컬 파이프가 응답하지 않아 전체 시험은 동일 사용자 환경에서 직렬로 재실행했다. 기존 UI 시험에서 사라진 ‘↖ 002’ 버튼을 찾던 부분은 현재 ‘원본으로 이동’ 메뉴로 검증했다.

## 인계 사항

### 재현

저장소 루트에서 Debug 빌드 후 실행한다. Director 인수를 생략하면 대사 출력 사본만 변경하고 Director의 저장·반환 검증은 생략한다.

```powershell
pwsh -NoProfile -File tests/Test-L08.ps1 -Director ../ked-story-director/src/Vn.Authoring/bin/Debug/net10.0/Vn.Authoring.dll
st compose "<작품>\story\staging" --json --utf8
st assets "<작품>" --json --utf8
```

Director는 연출 원본이 하나라도 있으면 목차와 진행 파일만 `story/exported/.delivered.json`에 기록한 작업 사본을 넘긴다. Tools는 연출 없는 장면을 포함한 모든 최종 Yarn을 기록한다. 연출이 모두 사라지고 이전 기록이 남았으면 합성은 실패한다. Director가 삭제를 확인하고 저장할 때만 기록을 넘긴다. `*.retired.yarn`은 Tools의 보관소이므로 Director도 원본 개수를 셀 때 제외해야 한다. 확인한 Director 소스는 모든 `*.yarn`을 세므로 보관소만 남는 경우의 조정이 필요하다.

classic 원고의 ‘두 장’을 ‘세 장’으로 고친 후, 삭제 확인 전의 출력이다. `.composed.json`의 files는 파일명에서 아래 지문으로 가는 사전이다.

| 실제 파일 | SHA-256 |
|---|---|
| game/script/z_depart_room.yarn | `383be8fd54bfa933efd0d551b32c2b5469fc810dae5cb520028d089516eb313a` |
| game/script/a_arrive_room.yarn | `313aa3569b8f8fcdba382e7b39f27bf042936b50f5dfbf35502023f738e83e0c` |
| story/staging/.composed.json | `0d46a18c1f273e662585ce214930a6cbfaaff8a160d0d6a50f1a6971c65b1019` |

### Assets

Story 구분을 제거하고 `scene`을 도입해 사용처 형식을 `st-assets/2`로 올렸다. 확인 당시 Assets의 ScriptMatch는 `st-assets/1`을 요구한다. Assets 담당자가 수신 규격을 맞춰야 한다. `scene`은 확장자를 뺀 장면 파일명이다. 아래는 별도 검사용 명령을 추가한 뒤의 실제 uses 항목이다.

```json
{"catalog":"bgm","name":"audio/night","scene":"z_depart_room","file":"game/script/z_depart_room.yarn","line":"demo_001","command":"bgm"}
```

성공은 종료 0과 `ok=true`다. 실행 실패, 규격 불일치, `ok=false`는 사용 여부 미확정으로 처리하고 삭제를 보류한다. 원본 대사 이동에는 `St.App.exe "<작품>\story\staging" --line demo_001`을 사용한다.

### 검증 바이너리와 한계

파일 버전은 모두 1.0.0.0이다. 경로는 각 프로젝트의 `bin/Debug/net10.0/` 기준이다.

| 프로젝트 / 파일 | SHA-256 |
|---|---|
| src/St.Cli / st.exe | `2aa149fb942980b5536305c51dc9518dd0a5d7523afb094b6b05d027764c74e0` |
| src/St.Cli / st.dll | `d98bb871eb96f2a677aa839269aadd1fe53755446961491fddeada979892d7d8` |
| src/St.Authoring / St.Authoring.dll | `5e4b772d24fded68f331880918ceacbc02b3134f4d2f4d0eaa20d92865bd5958` |
| src/St.App / St.App.dll | `43cf27f38ed979c0ff2af942920420efb367ca359c866f7866a995905264122c` |
| ../ked-story-director/src/Vn.Authoring / Vn.Authoring.dll | `9c208d4016cfc09e01a33d5ebc9ef5777fe4600414b1b00f25b6305bb5164c21` |

독립 실행은 Launcher에서 이미 실행한 Player를 대상으로 한다. 실제 강제 종료 후의 수동 복구는 미검증이다. `.ked/tools-compose`가 남으면 원본과 백업을 확인해 복구하기 전까지 작업을 보류한다. 시작 시 로컬 변경은 없었다. 공통 자료와 다른 저장소는 수정하지 않았다.
