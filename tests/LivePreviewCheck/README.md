# Windows Player 실시간 시크 검사

Story Tools가 쓰는 `LivePreviewClient`로 검증용 Player를 조작한다. 타임라인 입력은 정해 둔 시각으로 대신한다. 마우스로 눈금을 놓는 동작과 화면 표시는 `St.App.Tests/PlayTests.LivePreview.cs`에서도 검사한다.

## 실행

Windows에서 두 저장소를 나란히 두고 .NET 10 SDK와 런타임의 `ProjectSettings/ProjectVersion.txt`에 지정된 Unity Editor를 준비한다. 현재 Unity 버전은 6000.3.16f1이다. 이 런타임 프로젝트가 Unity에 열려 있으면 닫고, **ked-story-tools 폴더**에서 실행한다.

```powershell
dotnet run --project .\tests\LivePreviewCheck -c Release -- ..\ked-presentation-runtime
```

Unity Hub의 기본 설치 경로를 사용한다. 다른 곳에 설치했다면 맨 뒤에 `--unity "D:\Unity\6000.3.16f1\Editor\Unity.exe"`를 붙인다. 첫 빌드에는 에셋을 가져오는 시간이 든다. 검사 중에는 Player 창을 최소화하거나 크기를 바꾸거나 조작하지 않는다.

이미 Unity에서 작업 중이면 **Ked → Player → 실시간 시크 검증용 Player 빌드**를 선택하고 빌드한 파일을 지정해도 된다. 이 명령은 재빌드 없이 검사를 반복할 때도 쓸 수 있다.

```powershell
dotnet run --project .\tests\LivePreviewCheck -c Release -- --player "D:\검증용 빌드\KedPlayer.exe"
```

기본 빌드는 `Builds/PreviewCheck/<빌드 ID>`에 생성한다. 검증용 실행 파일은 일반 Player 위치를 등록하지 않으며, 동봉한 견본과 검사 전용 저장 폴더를 사용한다. 릴리스용으로 배포하지 않는다.

## 판정과 결과

정상 실행을 마치면 Player가 종료되고 검사 성공은 종료 코드 0, 실패는 1이다. 먼저 콘솔에 출력한 `checks/<실행 ID>`의 `summary.json`을 본다. 중간에 종료했다면 검사 폴더의 `player.log`와 빌드 폴더 옆의 `<빌드 ID>.log`를 확인한다.

| 기록 | 의미 |
|---|---|
| `1.png`, `2.png`, `3.png` | 견본 천막 장면의 `line:db01_074`를 장면 루트에서 각각 0초, 0.4초, 0.8초까지 복원 |
| `4.png`부터 `7.png` | 캐시를 재사용해 0초, 0.8초, 0.4초, 0.4초 순으로 이동 |
| `1112.png` | 연속 1,000건의 마지막 요청인 0.4초 |
| `requests.json` | 편집기 측에서 확인한 요청 번호와 적용 응답 소요 시간 |
| `frames.json` | Player의 프레임 번호, 요청 시각, 캐시 사용, 글자 수, 픽셀 차이, 소리 재생 여부 |
| `summary.json` | 판정과 이유, 그래픽 장치, 지연 중앙값과 95백분위, 마지막 요청 |

같은 시각의 글자 수는 정확히 일치해야 한다. 전체 화면 중 RGB 한 채널이라도 2단계를 넘게 달라진 픽셀이 0.1%를 초과하면 실패한다. 이 기준은 초기 검사에 사용한 허용치다. 글자만 바뀌는 경우를 찾기 위해 0.4초와 0.8초의 화면 위쪽 2/3가 각각 0초와 다른지도 검사한다. 기준 화면은 같은 Player의 장면 재구성 결과다. 일반 재생의 영상과 직접 비교하는 검사는 별도로 진행한다.

소리 명령 생략 외에 일부 연출이 누락되거나, BGM·보이스가 재생 중이거나, 캡처 시점에 재생 중인 AudioSource가 있거나, 저장 파일이 생기거나, 취소 뒤 시크 상태나 트윈이 남아도 실패한다. Unity 오류·예외·단언 실패가 발생하면 로그를 확인한다.

지연 측정은 캡처와 예열 5회를 제외한 100회다. `ack`는 Story Tools에서 요청한 순간부터 상태 적용 응답을 받은 순간까지다. `frame`은 Unity 주 스레드가 요청 처리를 시작한 순간부터 해당 프레임의 `WaitForEndOfFrame`까지다. 두 구간은 겹치므로 합산하지 않는다. 모니터에 픽셀이 표시되기까지의 시간은 포함하지 않으며 속도 합격선은 정하지 않았다.

## 이미 실행 중인 Player에서 통신만 측정

```powershell
dotnet run --project .\tests\LivePreviewCheck -c Release -- --transport "D:\sample-project" line:db01_074
```

지정한 프로젝트에서 현재 재생을 끝내고 시각 미리 보기를 시작한다. 다른 편집기와 연결을 해제한 테스트용 프로젝트를 사용한다. 완료 시 미리 보기를 취소한다. 이 모드는 화면·저장·오디오를 검사하지 않는다.

### 같은 Player에서 여러 줄을 비교하기

```powershell
dotnet run --project .\tests\LivePreviewCheck -c Release -- --transport "D:\sample-project" line:db01_062 line:db01_074
```

견본의 첫 줄은 천막과 배역을 만들고, 둘째로 지정한 줄은 이미 배치한 인물을 움직인다. 검사기는 각 줄에 새로 연결한다. 첫 요청과 판 번호가 바뀐 두 요청의 시간을 따로 표시하고, 예열 뒤 같은 줄과 판의 응답 100회로 중앙값과 95백분위를 계산한다. 마지막 연속 요청은 별도로 표시한다.

**같은 줄이라도 매번 장면을 다시 구성할 수 있다.** Player 0.6.0에서 `bg_spawn`, `slot`, `cast`처럼 무대 구성을 바꾸는 명령이 실행된 뒤에는 재구성이 필요하다. 줄을 구성할 때 기존 연출 의도에 맞는다면 배치가 끝난 다음 대사에서 움직임을 조절하면 된다. 속도를 비교할 때는 같은 컴퓨터, 같은 Player, 같은 창 크기를 유지한다. 실제 재구성은 Player 로그의 `[시각 미리 보기]`와 `(장면 재구성)`을 확인한다. 응답 시간만으로 캐시 사용 여부를 판정하지 않는다.
