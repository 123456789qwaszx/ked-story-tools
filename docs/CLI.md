# `st` — 명령줄로 읽고 고치기

2026-11-22 · K3 (카드 층 · 바꾸기는 2026-11-23 · K7-6) · 설계는 [`PLAN.md`](PLAN.md) §4.3 · §4.5 · §2.4. AI 세션과 작업공간의 파이썬 도구가 부르는 입구다 — 화면(K4)과 같은 함수(`St.Authoring`의 `LineEditor`)를 지난다.

```
st read   <경로> [--line <LineId>] [--kind <종류>[,<종류>]]
st vocab  [--kind <종류>]
st cards  <경로> [--line <LineId>] [--catalog <폴더>]
st set    <경로> <주소> <칸> <값>          (값 대신 --clear)
st add    <경로> <LineId> <앵커> <커맨드> [인자…] [--index <순번>] [--card <카드 ID>]
st remove <경로> <주소>
st remove <경로> <LineId> --card <출처>
st replace <경로> <주소> <커맨드> [인자…]
st delay  <경로> <주소> <길이>
st gap    <경로> <LineId> <앵커> <길이>    (길이 대신 --clear)
st upgrade <경로> [--dry-run] [--json]
st compose <프로젝트/story/staging> [--dry-run] [--json] [--utf8]
st play   <경로> [--line <LineId>]
st assets <프로젝트 루트> [--json] [--utf8]
공통: --json · --dry-run · --specs <command-specs.json> · --utf8
```

Windows에서는 `st.cmd`, 그 밖에서는 `./st`. 처음 부르면 빌드한다(소스를 받아 온 뒤에는 `st-build`).

| | |
|---|---|
| `<경로>` | yarn 파일 하나, 또는 대본 폴더(그 아래의 `*.yarn` 전부). 폴더면 LineId로 파일을 찾는다 — 두 파일에 있으면 거절한다 |
| `<주소>` | `LineId/앵커/종류/순번` — `ln_abc/start/expression/0`. LineId는 대본의 `#line:` 뒤의 글이다. 순번은 그 앵커의 같은 종류 안에서 몇 번째인가(0부터) |
| `<종류>` | `camera` · `placement` · `expression`(표정) · `acting`(연기) · `emoji`(이모지) · `screen` · `setup` · `sound` · `time` |
| `<길이>` | 시간 토큰 — `15fr`(30fps) · `0.5s` |
| 종료 코드 | 0 됨 · 1 거절 또는 실패(`upgrade`는 이미 쓴 파일을 따로 알린다) · 2 쓰는 법이 틀렸다 |
| `--utf8` | 표준 출력 · 표준 오류를 UTF-8로 낸다 — **다른 프로그램이 받아 읽을 때** 준다(ked-story-director가 그렇게 부른다). 주지 않으면 콘솔의 코드 페이지다(한국어 Windows는 949 — 터미널에서 사람이 읽는 꼴) |

## 읽기

```
$ st read 대본폴더 --line ln_k7inl2cm --kind expression
ln_k7inl2cm · 하린 · Demo_Presentation · 124행
  종류: 표정
  start   "…"
  a       "…"
      a/expression/0         +0s      face_swap  slot=s1 face=3 duration=13fr
  b       "…"
      b/expression/0         +0s      face_swap  slot=s1 face=05 duration=13fr
  end
```

- 커맨드 줄의 첫 칸이 주소의 뒤 세 칸이다 — 앞에 LineId를 붙이면 주소다.
- `+0.5s`는 지연 — 앵커가 열린 뒤 그 커맨드가 시작하기까지. 종류로 걸러 `pause`가 보이지 않아도 지연은 남는다.
- `칸=값`은 대본에 적은 것, `칸=(값)`은 적지 않아 생략값으로 가는 것이다. `<칸>`의 이름은 `st vocab`이 보여 준다.
- 앵커는 커맨드가 없어도 모두 보인다 — 거기에 더할 수 있다. `간격 1s`는 그 앵커의 `<<gap>>`.
- `--line` 없이 부르면 줄의 목록이다(`--kind`를 주면 그 종류의 커맨드가 있는 줄만). `[읽기만]`은 고칠 수 없는 줄이다.
- 줄 태그가 글의 모양을 고른 줄은 목록의 끝에 `[자막]` · `[판 없는 대사]` · `[쌓이는 글]` · `[메신저]` …, 줄 하나의 머리에 `· 자막`처럼 적힌다(`docs/PLAN.md` §2.11). 걷힌 `#letterbox`는 그 줄의 `문제:`로 선다. 꼬리표는 대사 쪽(디렉터)의 것이라 `st`로 고치지 않는다.

## 카드 층

초안 도구와 카드 더하기는 카드에서 온 커맨드의 줄 끝에 출처를 남긴다 — `<<at start fade_in s1 0.57s>> // card:E04`, 한 줄에 같은 카드를 또 펼치면 둘째부터 `E04#2`(PLAN P5). `st cards`는 이 출처로 한 줄 안의 커맨드를 카드 한 장씩 묶는다.

```
$ st cards 대본폴더 --line ln_abc --catalog ../ked-vn-workspace/catalog
# …/ch09.yarn
  ln_abc            42행  하린: …  (자리와 구도 3 · 표정 2 · 연기 1)
  카드 3장
  E04      옆에서 들어옴  — 커맨드 2: start/placement/0 start/placement/1
  G01      뛰기  — 커맨드 2: start/acting/0 start/expression/0  [다음 줄에 이 카드의 다른 묶음]
  E04#2    옆에서 들어옴 · 일부  — 커맨드 1: a/placement/0
```

- 커맨드의 주소는 `st read --line`과 같은 꼴(뒤 세 칸 — 앞에 LineId를 붙이면 주소다).
- `--catalog`(작업공간의 `catalog/` — `cards.json` · `kinds.json`)를 주면 카드의 이름을 붙이고, 카드의 묶음과 커맨드 이름을 견주어 빠진 것이 있으면 **일부**라고 한다. 값을 고친 것은 일부가 아니다. 없으면 묶기만 한다.
- `[다음 줄에 이 카드의 다른 묶음]` — 같은 노드의 이웃 줄에 그 카드의 다른 묶음이 있다. 줄을 넘는 짝(B01 · M 계열)일 수 있다 — 짝인지는 카드가 말하지 않는다. 카탈로그가 있어야 안다. 묶기 · 빼기는 한 줄 안에서만 한다.
- 카드의 글(의도 · 해석 · 쓰인 자리)은 내지 않는다 — 팀의 위키에 있다.
- `--line` 없이 부르면 카드가 있는 줄의 목록(줄마다 출처, 일부면 `E04#2(일부)`). 출처가 없는 대본(재현 대본 · 스토리 공간)에는 카드가 없다.
- `--json`이면 `{ path, lineId, cards[ { tag, cardId, name, whole, elsewhere, commands[주소] } ] }`(줄 없이는 `{ files[ { path, lines[ { lineId, cards[…] } ] } ] }`). `whole`은 온전 true · 일부 false · 모름 null.

## 고치기

| 조작 | 하는 일 |
|---|---|
| `set` | 그 `<<at>>` 줄의 인자 하나. 뒤 칸을 적는데 앞 칸이 비어 있으면 앞 칸을 생략값으로 채운다(생략값이 없으면 거절). `--clear`는 그 칸을 비운다 |
| `add` | 그 앵커의 맨 뒤에 `<<at 앵커 커맨드 인자…>>`. `--index N`이면 그 종류의 N번째가 되게 끼운다. 커맨드가 아직 없는 앵커면 뒤 앵커의 줄 앞에 선다. `--card E04`면 줄 끝에 카드의 출처(`// card:E04`)를 남긴다 — 같은 카드를 한 줄에 또 펼칠 때의 번호(`E04#2`)는 부르는 쪽이 적는다 |
| `remove` | 그 `<<at>>` 줄. `--card <출처>`면(주소 대신 LineId) 그 줄의 그 카드(`E04` · `E04#2`)의 커맨드를 모두 — 한 번에 쓴다. 간격과 `pause`(지연)에는 출처가 없어 건드리지 않고, 카드의 커맨드가 선 앵커에 남은 것을 `알림:`으로 보인다 |
| `replace` | 그 `<<at>>` 줄을 제자리에서 다른 커맨드로 다시 쓴다 — 앵커 · 앞의 `pause`(지연) · 같은 앵커 안의 차례가 그대로다. 줄 끝의 카드 출처는 걷힌다(더는 그 카드의 것이 아니다). 다른 줄 끝 주석은 남는다. **인자를 적지 않으면 슬롯 · 길이 · 이징을 옛 커맨드에서 옮겨 적는다**(같은 갈래끼리 차례대로, 대본에 적힌 값만 — 거리 · 이름은 커맨드마다 뜻이 달라 옮기지 않는다). 꼭 적는 칸이 비면 거절한다. 인자를 적으면 그대로 쓴다 |
| `delay` | 지연을 그 값으로 — 그 커맨드 바로 앞의 `pause`를 넣거나 · 고치거나 · 뺀다. **`pause`는 같은 앵커의 뒤 커맨드를 모두 붙잡으므로 그 뒤의 커맨드도 같은 만큼 움직인다.** 더 앞선 기다림보다 당길 수는 없다 |
| `gap` | 그 앵커의 `<<gap>>`을 넣거나 · 고치거나 · (`--clear` · `0s`) 뺀다 |

지키는 것 — 시험이 지킨다:

1. **그 줄의 커맨드 묶음만 다시 쓴다.** 조작 하나는 묶음의 한 줄을 고치거나 넣거나 뺀다. 파일의 나머지는 바이트 하나 바뀌지 않는다(줄 끝 문자 · BOM · 주석 · 빈 줄 · 줄 끝 주석).
2. **깨진 yarn은 쓰지 않는다.** 고친 글을 줄 읽기로 다시 읽어, 새 문제가 생기거나 다른 줄의 읽기가 달라지거나 읽은 값이 고친 값과 다르면 거절한다.
3. 같은 값으로 고치면 쓰지 않는다("바뀐 것이 없다").

거절하는 것:

- **at 없는 명령이 든 줄**(걷힌 `<<step>>` 포함) — 읽기만 한다. 그 명령은 실행되지 않는다(런타임 N5) — 앵커를 붙이거나 지우는 것은 원문에서. 바로 실행하는 명령(`surface_reset` 같은 것)과 노드 끝의 명령은 걸리지 않는다.
- LineId가 없는 줄 · 한 대본에 LineId가 둘인 줄.
- 그 줄에 없는 앵커 — **표지(`[beat=이름/]`)를 새로 만들거나 옮기지 않는다**(대사 글의 일이다).
- 명세 표에 없는 커맨드를 더하기 · 바로 실행하는 명령을 더하기 · 꼭 적는 칸을 비우기 · 칸보다 많은 인자 · 읽지 못할 시간 토큰 · 정해진 낱말이 아닌 값.
- 값에 든 공백 · 따옴표 · `<<` · `>>` · `//`.

표지의 마지막 커맨드를 빼면 받아들이되 알린다 — 표지가 대사 글에 남는다(원문 검사의 경고).

값의 뜻(그 표정 · 모션 · 슬롯이 있는가, 거리 · 배율의 꼴)은 검사하지 않는다 — 런타임의 파서가 읽을 때 드러난다. 이름 인자의 후보는 K4에서 붙는다.

## 옛 연출 표기 옮기기

```sh
st upgrade story/staging --dry-run
st upgrade story/staging --json
```

첫 명령은 파일을 쓰지 않는다. 두 번째 명령은 같은 검사를 거쳐 연출 층을 고치고 게임 폴더에 합친다. 한 파일만 주면 그 파일만 고친다. 연출 층 전체를 반영하려면 폴더를 준다. 폴더에서는 보관소(`*.retired.yarn`)를 건너뛴다.

| 이전 명령 | 옮긴 결과 |
|---|---|
| `slot s1 stage00 mid`, `bg_spawn bg park stage00 far` | 마지막 깊이를 각각 `14`, `0`으로 적는다. 생략한 칸은 그대로 둔다 |
| `depth s1 back`, `size s1 front 12fr` | `depth s1 10`, `depth s1 16 12fr`. 숫자는 20 밖이라도 그대로 둔다 |
| `size s1 close keep_y 12fr` | `depth s1 20 12fr`. Y와 앞뒤 차례를 확인한다 |
| `size s1 x1.04 12fr` | `focus_scale s1 1.04 12fr`. 초점 계층의 배율과 타이밍을 확인한다 |
| `size_reset s1 0.3 Linear` | `depth s1 14 0.3s Linear`. 옛 길이를 생략했으면 즉시 복귀하는 `0s`를 적는다 |
| `stage_dim all 0.5` | `stage_dim 0.5`. 새 순서는 세기 · 길이 · 이징 · 무대다 |
| `stage_dim far 0.5` 등 층 지정 | 그대로 두고 알린다. 배경만 어둡게 하려면 실제 배경 슬롯을 확인해 `dim bg_main 0.5`처럼 적는다 |

`<<at …>>`의 명령만 제자리에서 바꾼다. 일반 교체와 달리 카드 출처와 접힘 표시도 남긴다. 읽기 전용 줄은 검토 대상으로 남긴다. 모든 대상의 교체를 미리 검증하고, 파일별로 한 번에 저장한다. 저장 중 오류가 나면 먼저 쓴 파일은 남는다. 게임 대본의 외부 수정을 강제로 덮지 않는다.

`--json`은 `ok`, `dryRun`, `written`(쓴 연출 파일 경로 배열), `composed`, `errors`, `items`를 낸다. 각 항목에 `path`, `line`(LineId), `anchor`, `row`(파일 행), `before`, `after`, `review`가 있다. `after`가 null이면 원문을 남긴다. `review`가 있으면 실행에 성공해도 해당 장면을 확인한다.

## 합치기

```powershell
st compose "D:\작품\story\staging" --json --utf8 --dry-run
st compose "D:\작품\story\staging" --json --utf8
```

제작용 `ked-project/2` 루트에서 Director가 `story/exported/yarn`에 내보낸 대사를 줄 ID로 연출과 결합한다. 최종 출력은 `game/script` 바로 아래의 Yarn이다. 연출 원본이 없는 장면도 대사를 유지한다. 장면별 SHA-256은 `story/staging/.composed.json`의 `files` 사전에 기록한다.

진행 그래프의 `DialogueEntryId`는 에피소드가 시작되는 Yarn 노드다. 다른 노드는 진입점에서 `jump`나 `detour`를 따라 도달할 수 있어야 한다. 합성과 사용처 검사 모두 파일 경계를 넘어 분기 대상을 확인한다. 진입점이나 대상이 없거나 노드 이름 또는 줄 ID가 중복되면 실패한다. 분기 참조 검사는 Player의 명령 지원 여부를 보장하지 않는다.

`story/staging/*.retired.yarn`은 보관소다. 보관소만 남아 있으면 활성 연출 원본은 0개다. 기존 합성 기록에 출력이 남아 있으면 Director에서 삭제를 확인한다. `game/script`에 보관소가 섞이면 Player도 읽게 되므로 합성과 사용처 검사를 중단한다.

- 반환값 0이면 성공이다. `owner`가 `Director`이면 연출 원본이 없어 건너뛰었다. `Tools`이면 전체 장면을 처리했다. `--dry-run`은 계획만 계산한다.
- 반환값 1이면 실패다. `errors`, `files[].change == "held"`와 표준 오류를 확인한다. 경로와 문서 검사 오류는 표준 오류로만 나갈 수 있다. 2는 인수 오류다.
- 첫 연출을 추가했거나 마지막 원본을 지웠다면 Director에서 저장해 최종 Yarn 소유권을 변경한다. 이전 합성 기록이 남은 상태에서 원본이 모두 사라지면 Director에서 삭제 확인이 필요하다.
- 외부 변경 또는 미해결 줄 참조가 있으면 합성 전체를 보류한다. 출력 반영 중 오류가 발생하면 변경한 파일을 복원한다. 비정상 종료 후 `.ked/tools-compose`가 남았다면 각 `.path`와 같은 번호의 원본 백업을 확인하고 복구한 뒤 다시 연다.

## 재생

`st play <프로젝트 루트> --line demo_001`은 Launcher에서 실행한 Player에 줄 미리보기를 요청한다. 줄을 생략하면 `previewStart`를 요청한다. 템플릿에서 지원하는 기능만 사용한다. Workbench에 연결된 편집기는 Workbench를 통해 요청한다.

## 재료의 목록

`st assets <프로젝트 루트> --json --utf8`은 목차와 진행 참조가 유효한 `game/script/*.yarn`을 읽는다. 재생본이 없거나 손상되면 종료 코드 1과 `ok: false`, `message`를 반환한다. 사용 여부를 판단할 수 없는 상태이므로 자료 삭제를 보류한다.

```json
{
  "format": "st-assets/2",
  "ok": true,
  "project": "D:\\작품",
  "uses": [
    { "catalog": "bgm", "name": "audio/night", "scene": "z_depart_room", "file": "game/script/z_depart_room.yarn", "line": "demo_001", "command": "bgm" }
  ],
  "problems": []
}
```

`scene`은 Yarn 파일명에서 확장자를 뺀 값이다. `line`은 접두사를 뺀 ID이며 줄에 속하지 않은 명령에서는 null이다. 명세에 catalog가 지정된 이름 인수 중 실제로 적은 값만 내보낸다. 표정과 포즈의 인물 및 옷을 알면 `character`, `pose`를 추가한다. 슬롯 배정은 해당 파일 안의 명령 순서로 계산한다.

## 자리 적기 — `st.txt` (2026-12-10)

`st`는 돌 때마다(어느 명령이든) 제 실행 파일의 절대 경로 한 줄을 `%LOCALAPPDATA%\Ked\programs\st.txt`에 적는다. ked-story-director가 그것을 읽어, 저장한 뒤 연출 층이 있는 이야기의 합치기(`st compose <연출 층 폴더> --json --utf8`)를 부른다 — Director가 읽는 것은 종료 코드와 `errors` · `files[].change`(`held`)다.

| | |
|---|---|
| 꼴 | UTF-8 · BOM 없음 · 한 번에 바꿔 쓴다. 같은 글이면 다시 쓰지 않는다. 여러 판이 있으면 마지막에 돈 것이 적힌다 |
| 누가 | `st` 자신, 그리고 화면(St.App)이 켜질 때 곁의 `st.exe`(릴리스의 묶음) |
| 소스에서 | `st.cmd` · `./st`는 `dotnet st.dll`이라 프로세스가 dotnet이다 — dll 곁의 `st.exe`(빌드가 함께 낸다)를 적는다 |
| 못 적으면 | 표준 오류에 `경고: st의 자리를 적지 못했다 — …` 한 줄. 하던 일은 한다(종료 코드에 들지 않는다) |

## AI가 쓸 때

- 한 줄의 한 종류만 고칠 때 줄 전체를 읽고 다시 쓰지 않는다 — `st read … --line … --kind …`로 주소를 얻고 조작을 부른다.
- 먼저 `--dry-run`으로 바뀔 줄(`-` · `+`)을 본다.
- 초안을 카드 단위로 고칠 때 — `st cards … --line …`로 그 줄의 카드를 보고, `st remove … --card`로 통째로 빼고, 다른 카드는 `st add … --card`로 커맨드마다 넣는다(카드를 바꾸는 한 번의 조작은 화면에만 있다).
- `--json`이면 읽기는 `{ path, line: { lineId, box, tags, editable, anchors, steps[ { anchor, gap, commands[ { address, name, kind, delay, args[…] } ] } ] } }`, 고치기는 `{ ok, changed, written, target, removed, added, warnings, notes, line }`다. 한 번에 여럿을 고친 것(`remove --card`)은 `removed` · `added`가 줄바꿈으로 이어진다. `notes`는 함께 알리는 것(남은 간격 · 지연, 옮겨 적은 인자).
- 다른 판의 명세 표로 읽을 때는 `--specs <command-specs.json>`이다. 표에 없는 커맨드는 "명세 표에 없다"로 보이고 주소가 없어 고칠 수 없다.
