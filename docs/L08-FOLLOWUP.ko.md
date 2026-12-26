# L08 후속 보고 · 진입점과 Yarn 내부 분기

2026-12-26 · ked-story-tools · dev · L08-4A~D 규격 1.0
기준 `9a2bdd3372be40e78ecc5382671520d092fb8858` · 구현 `c31f6c7fd0bfb47cd8b0a48c80c15e7d1e1a6b91`

## 결과

Classic과 Cycle 0.7.2 최종 ZIP에서 꺼낸 **Starter와 sample-project 네 사본이 모두 통과**했다. 수정 전에는 Classic 두 사본만 통과했다. Cycle 두 사본은 진행 그래프의 진입점 11개와 Yarn 노드 17개를 같은 집합으로 요구해 `DialogueEntryId와 Yarn 노드 불일치`로 중단됐다.

| 패키지 | 재료 | 에피소드 진입점 | Yarn 노드 | detour | 장면 | 대사 | 사용처 | 결과 |
|---|---|---:|---:|---:|---:|---:|---:|---|
| Classic 0.7.2 | Starter | 4 | 4 | 0 | 1 | 17 | 8 | 통과 |
| Classic 0.7.2 | sample-project | 4 | 4 | 0 | 1 | 17 | 8 | 통과 |
| Cycle 0.7.2 | Starter | 11 | 17 | 6 | 8 | 36 | 62 | 통과 |
| Cycle 0.7.2 | sample-project | 11 | 17 | 6 | 8 | 36 | 62 | 통과 |

각 사본의 모든 재료 파일을 매니페스트 지문과 대조했다. 공백·한글 경로에 각각 새 프로젝트 ID와 원본 매니페스트 SHA-256을 넣은 제작 명세를 작성했다. Classic은 같은 버전의 빌드가 두 개라 Classic 보고서가 지정한 `Builds/L08-final`을 썼다. 이 ZIP의 두 재료 모두 ‘여름 주파수’다. Cycle은 `Builds/L08`을 썼다.

첫 합성에서 모든 최종 Yarn과 합성 기록의 파일별 지문이 패키지 원본과 일치했다. 두 번째 합성의 변경 파일은 0개였다. 각 사본의 대사 층에서 Classic `sf01_001`과 Cycle 분기 내부 `cy_meet_101`을 각각 수정해 재합성했다. 결과에서 변경 문구를 확인하고 대사를 되돌려 재합성한 뒤 원래 파일의 SHA-256과 대조했다.

## 구현과 판단

- [Playback.cs](../src/St.Authoring/Composing/Playback.cs)에서 모든 Yarn 파일을 하나의 노드 목록으로 읽는다. Progression의 시작점과 NextOptions는 해당 챕터의 EpisodeId로 검증한다. DialogueEntryId는 실제 Yarn 진입점으로 검증한다. 전체 에피소드 ID, 진입점, 노드명, 줄 ID의 중복을 거부한다.
- 각 `jump`와 `detour`의 인수 수와 대상 이름을 확인하고 파일 경계를 넘어 대소문자가 일치하는 노드를 찾는다. 모든 진입점에서 분기를 따라간다. 이미 방문한 노드는 다시 처리하지 않는다. 공유·중첩 분기와 도달 가능한 순환은 참조 검사에서 허용하고, 진입점과 끊긴 노드나 순환은 거부한다. 부분 연출의 분기 대상은 전체 대사 층과 대조한다.
- [ComposeFolder.cs](../src/St.Authoring/Composing/ComposeFolder.cs), StoryLink, EditSession, MainWindow.Files에서 `*.retired.yarn`을 활성 원본과 분리했다. 연출 시작 시 보관소를 복사하지 않는다. 연출이 없고 이전 출력 기록도 없으면 Director 소유로 반환하고 합성 파일을 만들지 않는다. 이전 출력이 남으면 지문을 대조해 외부 변경 또는 삭제 확인을 알린다. `files: {}`는 소유 출력이 없는 상태다.
- Player가 `game/script`의 모든 Yarn을 읽으므로 이 위치의 보관소는 합성과 ScriptAssets 검사 모두에서 오류로 처리한다. 해당 파일은 보존한다.
- ScriptSet, ScriptLibrary, PlayerLink, CharacterRigLink에서 프로젝트 대본·진행 파일의 재귀 탐색과 임의 하위 경로 재생, 게임 파일 옆의 모션 저작본 탐색을 제한했다. StLocation 주석과 [CLI 안내](CLI.md)도 갱신했다. 전체 변경 파일은 `git show --name-only c31f6c7`에서 확인할 수 있다.

## 검증

Windows x64 · PowerShell 7.6.9 · .NET SDK 10.0.302 · Debug 빌드. 아래 명령은 저장소 루트 기준이다.

```powershell
pwsh -NoProfile -File ../ked-launcher/docs/L08/Test-L08.ps1
dotnet test --no-restore -m:1 -p:UseSharedCompilation=false
pwsh -NoProfile -File tests/Test-L08.ps1 -Director ../ked-story-director/src/Vn.Authoring/bin/Release/net10.0/Vn.Authoring.dll
pwsh -NoProfile -File tests/Test-L08-Packages.ps1
```

| 검증 항목 | 입력과 기대 결과 | 실제 결과와 증거 | 판정 |
|---|---|---|---|
| 공통 자료 검사 | 공통 고정 입력 통과 | PASS L08-4C, 종료 0 | 통과 |
| 기존 빌드와 회귀 테스트 | 솔루션 빌드와 전체 테스트 | Core 589, Spec 71, Authoring 361, App 255. 총 1,276개, 실패·건너뜀 0 | 통과 |
| 새 계약과 손상 검사 | PlaybackTests, CharacterRigLinkTests. 유효한 분기 허용, 잘못된 대상과 구형 경로 차단 | 교차 파일 분기, 잘못된 인수·대소문자, 누락 진입점, 중복 노드·줄, 고립 순환, 진행 대상 오류, 잘못된 보관소 위치, 모션 소유 경로 확인 | 통과 |
| 손상·실패·복구 | 공통 사본에서 대사 변경, 없는 줄, 외부 수정, 중복, 누락, 상위 이동, 일정 손상 | 마지막 지문과 외부 수정 보존, invalid duplicate/missing/escape/schedule 모두 거부. PASS L08 Story Tools | 통과 |
| Director 연동 | Release DLL로 대사 출력 후 마지막 연출을 없애고 보관소만 남겨 삭제 확인 | 확인 전 합성 보류. 확인 후 Director가 두 Yarn 소유, 보관소 SHA-256 유지, Tools 기록 미생성. PASS Director export and confirmed removal with retired Yarn | 통과 |
| 실물 패키지 | [Test-L08-Packages.ps1](../tests/Test-L08-Packages.ps1)로 네 사본 합성·사용처·수정·복원 | PASS L08 packages 4/4, 종료 0 | 통과 |
| Unity Player와 실제 편집기 세션 | 게임 진행, 분기 실행, GUI 조율 | 제작 데이터와 CLI 및 Director DLL 범위로 검증했다. Unity와 Launcher·Workbench 실물 세션은 실행하지 않았다. | 미실행 |

## 최종 경로 조사

`src`, README, 현행 CLI·사용자 안내를 대상으로 `stories/`, `game/story`, Story 선택 인수, `PlayStory`, `ChooseStory`, `runtime.target`, `compose.json`, `--out`, `--dialogue`, `--force`, `player.txt` 등을 검색한 결과 일치 항목은 0건이었다. 상위 폴더에서 `ked-project.json`을 찾는 코드는 소속 루트 판별용이다. 프로젝트 안에서는 고정 폴더만 사용한다. 프로젝트 밖에서 직접 연 독립 대본과 자료 목록의 재귀 탐색은 유지했다.

거부 시험과 가짜 Player 오류 문구, 이전 보고·계획·인계·릴리스 기록에는 과거 표기가 남아 있다. `CLAUDE.md` 43행에도 이전 경로 설명이 남아 있으므로 현재 규격은 [CLI 안내](CLI.md)를 참조한다. 다른 저장소와 공통 자료에는 쓰지 않았다. 시작 시 사용자 변경은 없었고 릴리스·버전 변경·푸시는 하지 않았다.

## 인계

[이전 보고](L08-REPORT.ko.md)의 보관소 불일치는 이번에 확인한 Director Release DLL과의 시험에서 해소됐다. Assets 소스의 ScriptMatch도 `st-assets/2`를 선언하고 있다. GUI 수신까지는 확인하지 않았다. `jump`는 Tools에서 대상 참조를 검사한다. 현재 확인한 Runtime의 EpisodeScriptReader는 `jump` 실행을 허용하지 않는다. 실제 0.7.2의 분기는 모두 `detour`이며 `jump`는 별도 회귀 입력으로 검증했다. 샌드박스에서 CLI 위치 등록용 `st.txt` 쓰기 경고가 있어 명시한 바이너리 경로로 검증했다.

아래는 SHA-256 실측값이다. 두 재료의 합성 기록이 같은 패키지는 한 행으로 표시했다.

| 파일 | SHA-256 |
|---|---|
| Classic 0.7.2 최종 ZIP | `3387b833addece8ce66729258c69bb442167a475858b0422025845cf5849976b` |
| Classic ked-template.json | `50ddf498835c6209cb74e49631ef5c7dd1fc9ddb87222f60d917a24084337a88` |
| Classic story/staging/.composed.json | `2676ee7c01defd9220085b16e3e9fd4daf1e059c4223ab62a3ff44d39f732496` |
| Cycle 0.7.2 ZIP | `fcad473a3e58ac0ad18841c63fc9ec36b68c122ed2f1d96e679b052e72857acd` |
| Cycle ked-template.json | `82ae0397b357c853d37092517f97d97e0a736e126fc6cd28901ddfd230090453` |
| Cycle story/staging/.composed.json | `1593833e76749c57e08d1306977a02268eb48592288d52a69583df8cc147ce3e` |
| src/St.Cli/bin/Debug/net10.0/st.exe 1.0.0.0 | `7bb560347fae0bbf4161568f53bb2b8e3102cd555259c4cabc374d9173995a04` |
| src/St.Cli/bin/Debug/net10.0/st.dll 1.0.0.0 | `f452efa20f18be443ba456661c9689a4b4a92b31a7d1ada004d4b81e43787475` |
| src/St.Authoring/bin/Debug/net10.0/St.Authoring.dll 1.0.0.0 | `1b4e7218bff677893421545fca068782ea5b984e6c0e4570163f348b134dee66` |
| Director Vn.Authoring.dll Release 1.0.0.0 | `2762ce55b6fe2206ad5534d6eb63a2fa0621668cd4ebfd1aa2a2dfa16a1f753e` |
