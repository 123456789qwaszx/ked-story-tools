# ked-story-tools

연출가가 **yarn을 보지 않고** 연출을 고치는 툴. 대사 한 줄(LineId)을 잡고, 고치려는 종류(카메라 · 자리와 구도 · 표정 · 연기 · 이모지 · 화면)만 걸러 보며, 그 종류의 카탈로그에서 골라 넣고 수치를 맞춘다. 고친 것은 yarn에 그대로 적히고, ked-presentation-runtime에서 되감으면 화면에 반영된다.

화면(`St.App`)은 플레이어나 디렉터를 크게 띄워 두고 곁에 작게 쓰는 보조 툴이다. 위의 자리 막대로 챕터 · 장면 · 에피소드를 고르고, Space · R로 줄을 넘긴다. 고른 줄의 대사에서 낱말을 골라 그 자리에 연출을 더하고(자주 쓴 것 · 찾기 · 카드), 타임라인에서 막대를 끌어 지연 · 길이를 맞추며, 속성 창에서 값을 고친다. 속성 창은 바깥을 누르면 숨고, 고정할 수도 있다. 연속 보기에서는 에피소드 전체를 스크롤하고 대사 아래 연출을 눌러 바로 고친다. 고칠 때마다 파일에 쓰고 F6으로 해당 줄, Shift+F6으로 두 줄 앞, Ctrl+F6으로 지정한 시작점부터 재생한다. 카드에서 온 커맨드에는 출처(`// card:E04`)가 남는다. 쓰는 법은 [`docs/USER-GUIDE.md`](docs/USER-GUIDE.md).

Story Assets의 사용처에서 열면 해당 대사 줄을 선택합니다(`St.App.exe <이야기 폴더> --line <줄 ID>`). 반대로 속성 창의 도감에서 그림이나 소리가 있는 후보를 우클릭하고 **Story Assets에서 보기**를 선택하면 그 파일을 선택한 창이 열립니다. 새 버전의 Story Assets를 한 번 실행하면 실행 경로가 등록됩니다.

명령줄 `st`는 줄을 종류로 걸러 읽고 조작(값 바꾸기 · 더하기 · 빼기 · 지연 · 간격)으로 고친다 — 다른 툴과 AI 세션이 부른다.

```
st read  대본폴더 --line ln_abc --kind expression
st set   대본폴더 ln_abc/start/expression/0 face 05
```

- 쓰는 법: [`docs/USER-GUIDE.md`](docs/USER-GUIDE.md)(화면) · [`docs/CLI.md`](docs/CLI.md)(`st`)
- 설계: [`docs/PLAN.md`](docs/PLAN.md)
- 세션마다 넘겨받을 일: [`docs/handoff/`](docs/handoff/)

- [Windows Player 실시간 시크 검사](tests/LivePreviewCheck/README.md)에서 검증용 빌드와 화면 비교를 한 번에 실행할 수 있다.

## 받기

[Releases](https://github.com/123456789qwaszx/ked-story-tools/releases)의 zip을 풀고 `St.App.exe`를 연다 — 또는 [ked-launcher](https://github.com/123456789qwaszx/ked-launcher)에서. 명령줄 `st`는 저장소에서 쓴다(`st.cmd`).

## 릴리스

`main`은 릴리스한 판이다. 판 번호는 `v0.x.y` — 쓰는 사람이 따라 바꿀 것(짝 런타임 · 대본의 꼴)이 바뀌면 가운데를, 고치기만 했으면 끝을 올린다.

1. 코어 사본이 런타임 `dev`의 커밋인지 본다(`src/Ked.Presentation.Core/vendoring.md`). 저장소 뿌리 `release.json`의 `pins`가 그 커밋인지도 — 어긋나면 `ReleaseManifestTests`가 막는다.
2. 릴리스 노트 `docs/releases/<태그>.md`를 쓴다 — 받기 · 짝 · 들어 있는 것 · 없는 것.
3. `dev`를 푸시하고 CI(test)가 통과하는 것을 본다.
4. `git checkout main && git merge --ff-only dev && git push origin main`
5. `git tag <태그> && git push origin <태그>` — release가 시험을 돌린 뒤 exe zip과 `release.json`을 붙인 릴리스를 만든다. zip에는 화면 `St.App.exe`와 명령줄 `st.exe`가 한 폴더에 든다 — 화면이 켜질 때 곁의 `st.exe`의 자리를 PC에 적고(`%LOCALAPPDATA%\Ked\programs\st.txt`), ked-story-director가 그것으로 합치기를 부른다.

`release.json`은 런처가 읽는 설명 파일이다 — 이 판의 zip · 여는 파일 · 짝(런타임의 부품과 커밋). 저장소 뿌리의 것은 바탕이고(`version` `0.0.0` · `{version}`), 판 번호와 zip의 지문은 워크플로가 채운다. 꼴은 [ked-launcher `docs/SPEC.md` §1](https://github.com/123456789qwaszx/ked-launcher/blob/main/docs/SPEC.md).
