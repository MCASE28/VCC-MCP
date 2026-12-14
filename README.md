# VCC-MCP

VRChat 월드를 만들기 위한 Unity MCP 패키지입니다. Unity Editor가 직접 MCP 서버를 열고, 에이전트가 활성 월드 씬에 프리팹과 VRC-3d 모델을 배치하고 UdonSharp 상호작용을 연결합니다. 별도 Node.js 서버, Python, Git 패키지 설치는 필요 없습니다.

## VCC에서 설치하기

1. VRChat Creator Companion의 **Settings → Packages → Add Repository**에 아래 주소를 붙여 넣고 추가합니다.

   ```text
   https://raw.githubusercontent.com/MCASE28/VCC-MCP/main/index.json
   ```

2. **Projects → 월드 프로젝트 → Manage Project**에서 **VCC-MCP** 옆의 **+**를 누릅니다. 저장소 등록은 한 번만 하면 됩니다. 새 월드마다 패키지를 추가하세요.
3. Unity에서 컴파일이 끝나면 **Tools → VCC-MCP → Control Panel**을 엽니다. **서버 · 세션 → 서버 시작**을 누릅니다.
4. **에이전트 → 자동 설정**에서 사용할 앱을 선택합니다. 해당 앱에서 같은 Unity 프로젝트 폴더를 열고 신뢰 여부를 확인한 뒤 MCP를 다시 연결합니다.
5. 에이전트에게 `vcc_mcp의 world_status로 현재 프로젝트, 씬, Worlds SDK 버전을 확인해 줘`라고 요청합니다. Unity의 세션 목록에서도 접속한 클라이언트와 마지막 요청을 확인할 수 있습니다.

**지원 환경**은 Unity 2022.3과 VRChat SDK Worlds 3.10.0 이상입니다. Windows x64, Unity 2022.3.22f1, Worlds 3.10.6에서 검증했습니다. VRC-3d 편집기와 모델 생성은 Windows x64용입니다. 기존 .vrcmesh 모델의 Unity 임포터는 C#으로 동작합니다. VRChat 아바타 프로젝트와 일반 Unity 프로젝트는 지원하지 않습니다.

## 첫 월드 작업

빈 씬을 연 뒤 아래처럼 요청할 수 있습니다.

> 현재 씬에 월드 디스크립터가 없으면 world_setup으로 추가해 줘. 바닥은 8 × 0.1 × 8m로 만들고 윗면을 y=0에 맞춰 줘. VRC-3d로 벤치를 만들어 (2, 0, 2)에 배치하고 y=0.45에 앉을 수 있는 좌석을 연결해 줘. 조명을 켜고 끌 수 있는 버튼도 만들고 world_validate 결과를 알려 줘. 저장은 내가 할게.

상호작용은 로컬 플레이어 기준입니다. 좌석에는 VRCStation, 진입·퇴장 위치, 콜라이더와 UdonSharp 프로그램이 연결됩니다. 좌석 위치는 앉을 위치로 지정하고 하차 위치는 `exit` 상대 좌표로 조정합니다. 버튼은 보이는 작은 박스가 포함됩니다. 영역 트리거는 보이지 않는 BoxCollider입니다. 여러 플레이어가 같은 상태를 봐야 한다면 별도로 동기화가 구현된 프로젝트 UdonSharp 프로그램을 사용하세요.

### 에이전트 설정

| 앱 | 프로젝트 기준 설정 파일 |
| --- | --- |
| Codex | `.codex/config.toml` |
| Claude Code | `.mcp.json` |
| Cursor | `.cursor/mcp.json` |
| VS Code / Copilot | `.vscode/mcp.json` |

서버는 기본적으로 꺼져 있습니다. **프로젝트 열 때 시작**을 켜면 다음에 이 프로젝트를 열 때 시작합니다. 각 프로젝트는 별도의 포트와 임의 키가 포함된 URL을 사용합니다. 접속은 127.0.0.1로 한정되며 브라우저 Origin이 붙은 요청은 거부됩니다. 자동 설정은 프로젝트 파일만 갱신하며 기존 파일을 `Library/VCC-MCP`에 백업합니다. **설정 파일과 연결 URL에 키가 있으므로 공유하거나 커밋하지 마세요.** 기존 파일을 공유하고 있다면 복사 기능으로 개인 설정에 등록하세요.

- 포트 충돌 시 서버를 정지하고 포트를 바꾼 뒤 자동 설정을 다시 적용합니다. 키 재발급 후에도 같은 절차가 필요합니다.
- 30분간 요청이 없거나 Unity가 도메인을 다시 로드하면 MCP 세션을 다시 연결해야 할 수 있습니다.
- 수동 편집한 항목이나 주석이 있는 JSON 파일은 자동 병합이 중단될 수 있습니다. **복사**로 설정을 직접 병합할 수 있습니다.
- Unity 컴파일 오류가 발생하면 먼저 Console의 첫 오류를 확인하세요. UdonSharp에서 `String conversion error`가 발생하면 영문 프로젝트 경로에서 재현되는지 확인하세요.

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
| `vrc3d_create` | 형상과 재질 정의로 새 모델 파일을 만들고 현재 월드에 배치 |
| `world_validate`, `world_save` | 누락된 참조 등 기본 검사, 명시적 씬 저장 |

월드 편집은 Edit Mode의 활성 씬에서만 가능합니다. 월드 디스크립터가 정확히 하나 있어야 하며, Prefab Mode와 Play Mode에서는 편집을 차단합니다. 위치와 회전은 부모 기준 로컬 좌표(m, °)입니다. `world_find`가 반환한 ID는 현재 열린 씬에서 사용하세요. 다른 씬의 ID와 경로는 사용할 수 없습니다. `world_save`는 현재 씬을 저장하므로 기존에 편집한 내용도 함께 저장됩니다.

`world_udon`은 기존 클래스의 전체 이름과 해당 UdonSharp Program Asset이 필요합니다. bool, int, float, string, Vector3, GameObject와 Component 참조를 지원합니다. 임의 C# 실행, 외부 패키지 다운로드, 월드 업로드 및 릴레이 기능은 제공하지 않습니다. `world_validate`는 SDK 빌드 검사와 멀티플레이 검증을 대체하지 않습니다.

### VRC-3d

기존 옳3d의 범용 Rust 메시 생성기와 Windows 편집기를 VRC-3d로 통합했습니다. [모델 형식 및 조작법](vrc-3d/README.md)을 참고하세요. 모델 생성 시 `Assets/VRC-3d`에 편집용 JSON과 Unity 메시가 남습니다. 씬에서 Undo를 해도 모델 파일은 유지됩니다. 패키지를 제거하면 이 임포터와 패키지의 UdonSharp 프로그램을 참조하는 오브젝트가 동작하지 않으므로 제거 전 참조를 정리하세요.

## 개발과 검증

[빌드 및 테스트 안내](tests/README.md)를 참고하세요. 구조와 사용 흐름은 [swax의 UdonSharp 컴포넌트 설명](https://github.com/swax/UnityMCP-VRC/blob/main/docs/006-udonsharp-components.md), [CoplayDev Unity MCP](https://github.com/CoplayDev/unity-mcp), [IvanMurzak Unity MCP](https://github.com/IvanMurzak/Unity-MCP)를 참고했습니다. 외부 MCP 패키지를 설치하거나 실행하지 않습니다.

[VCC 패키지 목록 형식](https://vcc.docs.vrchat.com/vpm/repos/) · [VRChat Station](https://creators.vrchat.com/worlds/components/vrc_station/) · [MCP Streamable HTTP](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports)
