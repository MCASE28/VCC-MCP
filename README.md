# VCC-MCP

Unity에서 VRChat 월드를 편집하고 양면 PNG 등신대 아바타를 만드는 MCP 패키지입니다. Unity Editor가 직접 서버를 실행합니다. 설치된 SDK에 따라 Worlds 프로젝트는 월드 도구 18개, Avatars 프로젝트는 등신대 도구 4개를 제공합니다. 두 모드 모두 같은 제어판과 `vcc_mcp` 설정을 사용합니다.

**버전 안내** 0.4.0부터 Unity 2022.3에서 월드와 2D 등신대 아바타를 지원합니다. 0.3.1 이하는 월드 전용입니다. Unity 2019, 2021, Unity 6은 지원하지 않습니다.

## VCC에서 설치하기

1. VRChat Creator Companion의 **Settings → Packages → Add Repository**에 아래 주소를 붙여 넣고 추가합니다.

   ```text
   https://raw.githubusercontent.com/MCASE28/VCC-MCP/main/index.json
   ```

2. **Projects → 대상 프로젝트 → Manage Project**에서 **VCC-MCP** 옆의 **+**를 누릅니다. 저장소 등록은 한 번만 하면 됩니다. 프로젝트마다 패키지를 추가하세요.
3. Unity에서 패키지 컴파일이 끝나면 서버가 자동으로 시작됩니다. **Tools → VCC-MCP → Control Panel**을 열면 **서버 실행 중** 표시를 확인할 수 있습니다.
4. **에이전트 → 자동 설정**에서 사용할 앱을 선택합니다. 해당 앱에서 같은 Unity 프로젝트 폴더를 열고 신뢰 여부를 확인한 뒤 MCP를 다시 연결합니다.
5. 월드는 `world_status`, 아바타는 `2davatar_status`로 현재 프로젝트와 씬, SDK 버전을 확인하세요. Unity의 세션 목록에서 연결과 마지막 요청을 확인할 수 있습니다.

## 기존 프로젝트 업데이트

설치 버전은 프로젝트별로 유지됩니다. **0.3.1 이하에서 처음 올릴 때**는 Unity를 닫고 VCC에서 **Projects → Manage Project → VCC-MCP → Latest Version**을 선택하세요. 버전이 보이지 않으면 저장소를 활성화하고 목록을 새로고침하세요. 기존 서버 설정은 유지됩니다.

0.4.0부터 에디터 시작 시 Windows VCC의 로컬 저장소 목록에서 Unity 2022.3용 정식 버전을 비교합니다. 새 버전이 있으면 Console과 제어판에 알리고 `world_status` 또는 `2davatar_status`의 `package`에도 표시합니다. VCC에서 목록을 새로고침한 뒤 제어판의 **목록 다시 읽기**를 누르면 다시 확인합니다. 캐시가 오래되면 결과도 오래될 수 있고, 목록이 없으면 `updateAvailable`은 null입니다. 패키지를 자동으로 내려받거나 프로젝트 파일을 덮어쓰지 않습니다.

## 프로젝트 자동 선택

Unity가 프로젝트를 열거나 스크립트를 다시 로드할 때 설치된 SDK를 기준으로 하나의 도구 모음을 활성화합니다. 프로젝트 이름을 바꾸거나 빈 씬을 열어도 선택은 유지됩니다. VPM 패키지의 공통 의존성은 Base SDK입니다.

| VCC 프로젝트 | 필요한 SDK | 노출 도구 | 첫 호출 |
| --- | --- | --- | --- |
| World | `com.vrchat.worlds` 3.10.0 이상 | `world_*` | `world_status` |
| Avatar | `com.vrchat.avatars` 3.10.4 이상 | `2davatar_*` | `2davatar_status` |
| Base 단독, 두 SDK 동시 설치 또는 지원 버전 미만 | 지원 대상 없음 | 서버 시작 안 함 | VCC에서 프로젝트 종류와 SDK 확인 |

제어판에서 자동 선택 결과를 확인할 수 있습니다. MCP 연결 시 에이전트에 해당 프로젝트의 지침만 전달합니다. 상태 응답의 `target`은 프로젝트 종류, SDK 패키지, 도구 접두사, 첫 호출 이름을 제공합니다. 작업 대상과 다르면 편집을 중단하고 원하는 Unity 프로젝트의 MCP에 다시 연결하세요. 다른 종류의 도구를 호출해도 SDK를 변경하지 않습니다.

**Unity 버전** 이 패키지는 Unity 2022.3용이며 2022.3.22f1에서 검증했습니다. 2019용 VCC 템플릿의 SDK 3.4.x와 Unity 2021은 지원하지 않습니다. 기존 2019 프로젝트는 백업 후 [VRChat의 2022 이전 안내](https://creators.vrchat.com/sdk/upgrade/unity-2022/)를 참고하세요.

## 2D 등신대 아바타

서버 이름은 `vcc_mcp`이며 PNG 등신대 도구는 `2davatar_`로 시작합니다. 추후 3D 도구에는 `3davatar_`를 사용할 예정입니다. 현재 제공하는 아바타 도구는 아래 네 개입니다.

1. Avatars 프로젝트에서 **Tools → VCC-MCP → Control Panel → 2D 등신대**를 선택합니다. 이전 독립 시제품을 쓰고 있다면 `io.github.mcase28.2d2vrc` 패키지를 먼저 제거하고 서버 설정은 `vcc_mcp`만 사용하세요. 기존 프리팹과 PNG는 그대로 유지됩니다.
2. **Navi 예제 시트 가져오기** 또는 투명 전신 PNG를 사용합니다. 한 장은 왼쪽 절반에 앞면, 오른쪽 절반에 뒷면을 넣고 중앙에 투명 여백을 둡니다. 두 장은 앞뒤를 각각 지정합니다. 뒷면은 뒤에서 본 원화 그대로 사용하세요.
3. 키와 눈높이 비율을 조절하고 **새 프리팹 생성 후 씬에 배치**를 누릅니다. 기본값은 키 1.65 m, 눈높이 89%, 시점은 패널 앞 4 cm입니다. 눈높이는 발바닥에서 눈까지 거리를 전체 키로 나눈 값입니다.
4. `Assets/2D2VRC/Generated/`에 새 폴더를 생성합니다. 이름이 겹치면 번호를 붙여 기존 파일을 보존합니다. 씬 배치는 Undo로 취소할 수 있습니다. 저장은 직접 하세요.
5. PC용 **VRChat SDK → Builder → Build & Test**에서 시점, 발 위치, 거울과 방향 전환을 확인합니다. 고정형 비휴머노이드로, 정확히 옆에서는 거의 보이지 않습니다. Live2D 런타임, 립싱크, 전신 추적, Quest는 지원하지 않습니다.

| 도구 | 기능 |
| --- | --- |
| `2davatar_status` | 프로젝트, 씬, Unity와 SDK 버전, 재생 및 컴파일 상태 |
| `2davatar_inspect` | 알파 128 이상인 두 면의 영역과 가로세로비 차이 검사 |
| `2davatar_build` | 텍스처, 재질, 양면 메시와 아바타 프리팹 생성. `place` 기본값은 false |
| `2davatar_validate` | 반환된 `prefab` 경로의 컴포넌트, 텍스처, 면 방향 및 시점을 검사 |

에이전트에게 아래처럼 요청할 수 있습니다.

> 2davatar_status로 SDK를 확인하고 Assets/Inputs/front.png와 Assets/Inputs/back.png를 2davatar_inspect로 검사해 줘. 두 장으로 Navi를 키 1.65 m, 눈높이 0.89로 생성해서 씬에 배치한 뒤 2davatar_validate 결과를 알려 줘.

검사와 생성에는 `sheet` 또는 `front`와 `back`을 전달합니다. 예제 시트를 가져온 뒤 생성할 때의 인수 예시입니다.

```json
{"name":"Navi","sheet":"Assets/Navi-sheet.png","height":1.65,"eye":0.89,"place":true}
```

Assets 아래의 PNG만 읽습니다. 파일당 최대 4096 × 4096, 32 MiB입니다. 투명 여백 제거 후 양쪽에 8 px씩 패딩을 넣은 아틀라스도 4096 × 4096 이하여야 합니다. 양면은 각각 원래 비율을 유지한 채 높이와 발밑을 맞춥니다. 시점은 직접 조절하세요. 분리된 장식과 그림자가 높이 계산에 영향을 줄 수 있습니다. 원본 임포트 설정은 변경하지 않습니다. 생성 텍스처에도 원화가 포함됩니다. SDK 로그인, 업로드 및 클라이언트 검증은 별도입니다.

## 첫 월드 작업

3D 모델은 원하는 도구로 직접 만든 뒤 Unity 프로젝트에 가져와 사용하세요. 빈 씬을 연 뒤 아래처럼 요청할 수 있습니다.

> 현재 씬에 월드 디스크립터가 없으면 world_setup으로 추가해 줘. 바닥은 8 × 0.1 × 8m로 만들고 윗면을 y=0에 맞춰 줘. 프로젝트에서 벤치 프리팹을 찾아 (2, 0, 2)에 배치하고 앉는 높이가 0.45m인 좌석을 연결해 줘. 조명을 켜고 끌 수 있는 버튼도 만들고 world_validate 결과를 알려 줘. 저장은 내가 할게.

상호작용은 로컬 플레이어 기준입니다. 좌석에는 VRCStation, 진입·퇴장 위치, 콜라이더와 UdonSharp 프로그램이 연결됩니다. 좌석 위치는 앉을 위치로 지정하고 하차 위치는 `exit` 상대 좌표로 조정합니다. 버튼은 보이는 작은 박스가 포함됩니다. 영역 트리거는 보이지 않는 BoxCollider입니다. 여러 플레이어가 같은 상태를 봐야 한다면 별도로 동기화가 구현된 프로젝트 UdonSharp 프로그램을 사용하세요.

### 에이전트 설정

| 앱 | 프로젝트 기준 설정 파일 |
| --- | --- |
| Codex | `.codex/config.toml` |
| Claude Code | `.mcp.json` |
| Cursor | `.cursor/mcp.json` |
| VS Code / Copilot | `.vscode/mcp.json` |

Unity에서 지원 프로젝트를 열 때마다 서버가 자동으로 시작됩니다. **서버 정지**를 누르면 스크립트를 다시 컴파일해도 정지 상태가 유지됩니다. 같은 세션에서 다시 사용하려면 **서버 시작**을 누르세요. 배치 모드에서는 자동으로 시작하지 않습니다.

각 프로젝트는 별도의 포트와 임의 키가 포함된 URL을 사용합니다. 접속은 127.0.0.1로 한정되며 브라우저 Origin이 붙은 요청은 거부됩니다. 자동 설정은 프로젝트 파일만 갱신하며 기존 파일을 `Library/VCC-MCP`에 백업합니다. **설정 파일과 연결 URL에 키가 있으므로 공유하거나 커밋하지 마세요.** 기존 파일을 공유하고 있다면 복사 기능으로 개인 설정에 등록하세요.

- 포트 충돌 시 서버를 정지하고 포트를 바꾼 뒤 자동 설정을 다시 적용합니다. 키 재발급 후에도 같은 절차가 필요합니다.
- 30분간 요청이 없으면 MCP 세션이 만료됩니다. Unity 도메인 재로드 중에는 서버가 잠시 연결을 닫고 같은 에디터 세션의 클라이언트와 작업 상태를 복원합니다. 연결이 끊기면 잠시 후 상태를 다시 조회하세요.
- 수동 편집한 항목이나 주석이 있는 JSON 파일은 자동 병합이 중단될 수 있습니다. **복사**로 설정을 직접 병합할 수 있습니다.
- Unity 컴파일 오류가 발생하면 먼저 Console의 첫 오류를 확인하세요. UdonSharp에서 `String conversion error`가 발생하면 영문 프로젝트 경로에서 재현되는지 확인하세요.

### 아바타 조명 공통 기준

자체 Light나 발광 보정이 없는 아바타를 기준으로 월드 조명을 설계합니다. Player, PlayerLocal, MirrorReflection 레이어에 적용되는 빛을 확인하고 스폰, 좌석, 무대, 창가에서 앉은 높이와 선 높이, 정면광과 역광을 비교합니다. 얼굴이 어둡거나 장식등 근처에서 과노출되는지 살피고 월드의 색감과 밝기도 변경 전후로 비교합니다. Unity 테스트 재질 검사와 VRChat Build & Test에서 자체 조명이 없는 실제 아바타로 확인한 결과는 구분해서 보고합니다. 이 지침은 연결 시 에이전트에 전달되며 기존 씬에 조명을 자동으로 추가하지 않습니다.

### 월드 도구

| 도구 | 동작 |
| --- | --- |
| `world_status`, `world_setup` | 상태 조회, 디스크립터가 없는 씬에 SDK VRCWorld 프리팹 추가 |
| `world_find`, `world_inspect` | 비활성 오브젝트 포함 검색, ID·계층·컴포넌트·프리팹 확인 |
| `world_assets`, `world_place` | Assets와 Packages에 이미 들어온 프리팹, FBX, OBJ 등 검색 및 배치, 기본 도형 생성 |
| `world_transform`, `world_light` | 이름·부모·위치·회전·크기·활성 상태·재질 편집, 점광원 및 스폿 조명 생성 |
| `world_interaction` | 버튼·영역 트리거·좌석 생성. toggle, show, hide, teleport, audio, seat 지원 |
| `world_udon` | 컴파일된 프로젝트 UdonSharp 프로그램을 연결하고 선언된 public 필드 설정 |
| `world_batch` | 배치·변형·조명·상호작용을 최대 25개씩 한 번의 Undo로 묶음. 중간 실패 시 되돌림 |
| `world_validate`, `world_save` | 누락된 참조 등 기본 검사, 명시적 씬 저장 |
| `world_refresh` | Edit Mode에서 변경된 프로젝트 파일을 AssetDatabase로 가져오기 |
| `world_compile` | 기본 `scope="all"`은 변경 사항 가져오기, C# 컴파일, 도메인 재로드 대기, UdonSharp 컴파일 순으로 진행. `csharp`는 C#까지만, `udonsharp`는 이미 가져온 스크립트만 컴파일 |
| `world_console` | 에디터에서 수집한 로그, 컴파일 진단, ClientSim 런타임 메시지 조회 |
| `world_play` | `action`에 `start`, `status`, `stop`을 지정해 ClientSim 시작, 상태 확인, Play Mode 종료 |
| `world_screenshot` | `view`에 `scene` 또는 `game`을 지정해 이미지와 크기, 캡처 방식 반환 |

월드 편집은 Edit Mode의 활성 씬에서만 가능합니다. 월드 디스크립터가 정확히 하나 있어야 하며, Prefab Mode와 Play Mode에서는 편집을 차단합니다. 위치와 회전은 부모 기준 로컬 좌표(m, °)입니다. `world_find`가 반환한 ID는 현재 열린 씬에서 사용하세요. 다른 씬의 ID와 경로는 사용할 수 없습니다. `world_save`는 현재 씬을 저장하므로 기존에 편집한 내용도 함께 저장됩니다.

`world_udon`은 기존 클래스의 전체 이름과 해당 UdonSharp Program Asset이 필요합니다. bool, int, float, string, Vector3, GameObject와 Component 참조를 지원합니다. 임의 C# 실행, 외부 패키지 다운로드, 월드 업로드 및 릴레이 기능은 제공하지 않습니다. `world_validate`는 SDK 빌드 검사와 멀티플레이 검증을 대체하지 않습니다.

패키지를 제거하기 전에 씬과 프리팹에서 패키지의 UdonSharp 프로그램을 참조하는 오브젝트를 확인하세요.

### 스크립트 수정 후 검증하기

1. `world_status`로 프로젝트와 활성 씬을 확인합니다. 스크립트를 바꿨으면 `world_compile {}`, 에셋만 바꿨으면 `world_refresh {}`를 호출합니다. Unity가 작업 중인 프로젝트의 변경 사항 전체를 읽으므로 신뢰하는 프로젝트에서 사용하세요.
2. C# 컴파일을 요청하면 첫 응답의 `retryAfterMs`(15초)만큼 기다립니다. UdonSharp 단독 컴파일은 바로 조회할 수 있습니다. 응답의 `id`를 사용해 `world_status {"waitFor":"받은 id"}`를 호출합니다. 한 번에 최대 5초를 기다립니다. `job.status`가 `running`이면 응답의 `retryAfterMs`만큼 밀리초 단위로 기다린 뒤 같은 ID로 상태만 다시 조회합니다. 도메인 재로드 직전에는 서버가 대기 중인 조회에 12초 대기를 안내합니다. 이 구간에 새로 연결하거나 재로드가 길어져 연결이 끊기면 간격을 늘려가며 상태만 다시 조회하세요. 연결 실패만으로 작업 실패를 판단하지 마세요. 동시에 한 작업만 실행되며 최근 작업 하나를 보관합니다. 재연결 시에도 작업을 중복 요청하지 마세요.
3. `failed`이면 `job.error`와 `world_console`을 확인합니다. `level="error"`, `after=job.after`로 해당 작업 이후 오류를 좁힐 수 있습니다. `succeeded`이면 `world_validate`로 씬을 검증합니다. 컴파일이나 Play Mode 전환 후 오브젝트 ID는 다시 조회하세요.
4. Unity에서 ClientSim이 활성화돼 있으면 `world_play {"action":"start"}`를 호출하고 같은 방식으로 완료를 기다립니다. `play.clientSimActive`를 확인하고 `world_screenshot {"view":"game"}` 또는 `world_console {}`으로 결과를 확인합니다. 테스트가 끝나면 `world_play {"action":"stop"}`의 완료까지 확인합니다. 위 작업은 씬을 저장하지 않습니다.

콘솔은 패키지 로드 이후 최근 250건을 세션에 보관합니다. `level`은 `all`, `info`, `warning`, `error` 중 하나입니다. `query`로 메시지 일부를 검색하고 `limit`으로 최신 1~100건을 지정합니다(기본 30건). `stackTrace=true`로 호출 스택을 포함하고, 이후에는 응답의 `latest`를 `after`로 사용하세요. 긴 메시지는 잘리며 URL과 연결 키는 가려집니다. 그 밖의 민감한 프로젝트 정보가 있을 수 있으므로 외부 공유 전에 확인하세요.

캡처는 Unity의 Scene 또는 Game 렌더 결과를 PNG 이미지로 직접 반환합니다. `maxSize`는 긴 변 기준 128~2048픽셀입니다(기본 1280). `source="view"`는 최근 뷰 프레임입니다. 뷰가 없거나 배치 모드이면 가능한 경우 해당 카메라로 렌더링합니다(`source="camera"`). 이때 에디터 기즈모, 화면 오버레이와 일부 후처리는 보이지 않을 수 있습니다. Scene 캡처에는 열린 Scene 뷰가 필요하며 `-nographics` 모드에서는 캡처할 수 없습니다.

## 개발과 검증

[빌드 및 테스트 안내](tests/README.md)를 참고하세요. 구조와 사용 흐름은 [swax의 UdonSharp 컴포넌트 설명](https://github.com/swax/UnityMCP-VRC/blob/main/docs/006-udonsharp-components.md), [CoplayDev Unity MCP](https://github.com/CoplayDev/unity-mcp), [IvanMurzak Unity MCP](https://github.com/IvanMurzak/Unity-MCP)를 참고했습니다. 외부 MCP 패키지를 설치하거나 실행하지 않습니다.

[VCC 패키지 목록 형식](https://vcc.docs.vrchat.com/vpm/repos/) · [VRChat Station](https://creators.vrchat.com/worlds/components/vrc_station/) · [MCP Streamable HTTP](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports)
