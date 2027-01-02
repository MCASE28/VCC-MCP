# VCC-MCP

**1.7.0**부터 제어판 상단에 현재 프로젝트에 설치된 VCC-MCP 버전이 표시됩니다. [2D 등신대 제작](#2d-등신대-아바타)에서 **Half / Full / 2D** 중 하나를 선택할 수 있습니다. 기본 선택인 Half는 집기와 앉기를 지원하며 이동 중에는 선 자세를 유지합니다.

Unity 2022.3에서 VRChat 월드를 편집하거나 아바타를 제작하는 MCP 패키지입니다. Worlds 프로젝트는 월드 도구 18개, Avatars 프로젝트는 2D 등신대 도구 4개, 3D 착용 도구 5개, 단일 의상 도구 3개와 3D 상태 조회·VRM 변환 도구 4개를 제공합니다. 모두 같은 제어판과 `vcc_mcp` 설정을 사용합니다.

[**VCC-MCP 1.6.0**](https://github.com/MCASE28/VCC-MCP/releases/tag/v1.6.0)의 [3D 뚜따](#3d-뚜따)에서 헤어, 의상, 장신구를 최대 32개 슬롯에 넣어 한 번에 조합할 수 있습니다. 아바타 제어판의 첫 줄은 **서버 / 세션**, 둘째 줄은 **2D 등신대 제작 / 3D 뚜따 / 3D 컨버팅**입니다.

[**VCC-MCP 1.4.0**](https://github.com/MCASE28/VCC-MCP/releases/tag/v1.4.0)에서는 관절형 등신대의 발등 각도와 앞코 길이를 따로 조절할 수 있습니다. [자세 테스트](#관절이-벌어질-때의-작업-기준)에서 **발 확대**를 켜면 걷고 뛸 때 양발과 밑창을 정면·사선·측면에서 확인할 수 있습니다. 기존 프리팹에는 자동 적용되지 않습니다.

같은 VCC 저장소에서 **VCC-MCP VRM (VSeeFace + Warudo)** 패키지를 추가하면 기존 VRChat 3D 아바타를 방송용 VRM 0.x로 내보낼 수 있습니다.

## 로컬 ZIP으로 사용하기

Unity를 닫고 프로젝트의 `Packages/io.github.mcase28.vcc-mcp/` 폴더에 [기본 패키지 ZIP](https://github.com/MCASE28/VCC-MCP/releases/download/v1.6.0/io.github.mcase28.vcc-mcp-1.6.0.zip)을 풉니다. 이 폴더 바로 아래에 `package.json`이 있어야 합니다. 기존 패키지가 있다면 중복 설치하지 마세요.

## VCC에서 설치하기

1. VRChat Creator Companion의 **Settings → Packages → Add Repository**에 아래 주소를 붙여 넣고 추가합니다.

   ```text
   https://raw.githubusercontent.com/MCASE28/VCC-MCP/main/index.json
   ```

2. **Projects → 대상 프로젝트 → Manage Project**에서 **VCC-MCP** 옆의 **+**를 누릅니다. 저장소 등록은 한 번만 하면 됩니다. 월드와 2D 등신대는 기본 패키지만 사용합니다. 3D 변환은 아래 설치 절차에 따라 선택 모듈도 추가하세요.
3. Unity에서 패키지 컴파일이 끝나면 서버가 자동으로 시작됩니다. **Tools → VCC-MCP → Control Panel**을 열면 **서버 실행 중** 표시를 확인할 수 있습니다.
4. 아바타는 **세션**, 월드는 **에이전트** 탭에서 사용할 앱의 자동 설정을 적용합니다. 해당 앱에서 같은 Unity 프로젝트 폴더를 열고 신뢰 여부를 확인한 뒤 MCP를 다시 연결합니다.
5. 월드는 `world_status`, 2D는 `2davatar_status`, 3D는 `3davatar_status`로 현재 프로젝트와 씬, SDK 버전을 확인하세요. Unity의 세션 목록에서 연결과 마지막 요청을 확인할 수 있습니다.

## 기존 프로젝트 업데이트

설치 버전은 프로젝트별로 유지됩니다. Unity를 닫고 VCC에서 **Projects → Manage Project → VCC-MCP**를 열어 프로젝트에 맞는 버전을 선택하세요. 버전이 보이지 않으면 저장소를 활성화하고 목록을 새로고침하세요. 기존 서버 설정은 유지됩니다.

0.4.0부터 에디터 시작 시 Windows VCC의 로컬 저장소 목록에서 Unity 2022.3용 정식 버전을 비교합니다. 새 버전이 있으면 Console과 제어판에 알리고 `world_status` 또는 `2davatar_status`의 `package`에도 표시합니다. VCC에서 목록을 새로고침한 뒤 제어판의 **목록 다시 읽기**를 누르면 다시 확인합니다. 캐시가 오래되면 결과도 오래될 수 있고, 목록이 없으면 `updateAvailable`은 null입니다. 패키지를 자동으로 내려받거나 프로젝트 파일을 덮어쓰지 않습니다.

## 프로젝트 자동 선택

Unity가 프로젝트를 열거나 스크립트를 다시 로드할 때 설치된 SDK를 기준으로 하나의 도구 모음을 활성화합니다. 프로젝트 이름을 바꾸거나 빈 씬을 열어도 선택은 유지됩니다. VPM 패키지의 공통 의존성은 Base SDK입니다.

| VCC 프로젝트 | 필요한 SDK | 노출 도구 | 첫 호출 |
| --- | --- | --- | --- |
| World | `com.vrchat.worlds` 3.10.0 이상 | `world_*` | `world_status` |
| Avatar | `com.vrchat.avatars` 3.10.4 이상 | `2davatar_*`, `3davatar_*` | `2davatar_status` 또는 `3davatar_status` |
| Base 단독, 두 SDK 동시 설치 또는 지원 버전 미만 | 지원 대상 없음 | 서버 시작 안 함 | VCC에서 프로젝트 종류와 SDK 확인 |

제어판에서 자동 선택 결과를 확인할 수 있습니다. MCP 연결 시 에이전트에 해당 프로젝트의 지침만 전달합니다. 상태 응답의 `target`은 프로젝트 종류, SDK 패키지, 도구 접두사, 첫 호출 이름을 제공합니다. 작업 대상과 다르면 편집을 중단하고 원하는 Unity 프로젝트의 MCP에 다시 연결하세요. 다른 종류의 도구를 호출해도 SDK를 변경하지 않습니다.

**Unity 버전** 이 패키지는 Unity 2022.3용이며 2022.3.22f1에서 검증했습니다. 2019용 VCC 템플릿의 SDK 3.4.x와 Unity 2021은 지원하지 않습니다. 기존 2019 프로젝트는 백업 후 [VRChat의 2022 이전 안내](https://creators.vrchat.com/sdk/upgrade/unity-2022/)를 참고하세요.

## 3D 뚜따

한 아바타에 헤어, 의상, 장신구를 함께 입히고 **착장 사본 하나**를 만듭니다. 장신구만 넣어도 됩니다. 슬롯마다 사본을 만들거나 씬에 배치할 필요가 없습니다.

1. Avatars 프로젝트에 [Modular Avatar](https://modular-avatar.nadena.dev/) 1.12 이상과 호환되는 NDMF, 에셋에 필요한 셰이더를 설치합니다. VRM 변환 모듈은 필요 없습니다. 각 제작자의 이용 조건과 적용 방법을 확인하고 아바타와 착용 프리팹을 가져오세요. 모델과 의상은 패키지에 포함되지 않습니다.
2. **Tools → VCC-MCP → Control Panel → 3D 뚜따**에서 씬의 Humanoid 아바타 또는 프로젝트의 아바타 프리팹을 지정합니다. 프로젝트의 착용 프리팹을 **착용 프리팹 1**에 넣고 **+ 착용 프리팹 추가**로 최대 32개까지 늘립니다. 위아래 화살표로 앞뒤 슬롯을 바꾸고 ×로 제거할 수 있습니다.
3. 슬롯을 펼쳐 자동으로 인식한 부위, 착용 여부와 사유를 확인합니다. 이름과 리그 정보로 추정한 부위는 직접 고칠 수 있습니다. 처음부터 꺼진 대체 의상은 켜지지 않습니다. 원래의 MA Merge Armature와 Bone Proxy 연결을 우선합니다. 일반 대응 의상은 본 경로와 기본 자세를 검사하고, 리그가 없는 장신구는 필요한 경우 **부착 본**을 지정합니다. 제작된 위치를 유지하므로 크기와 위치는 미리 맞아 있어야 합니다.
4. **숨길 기존 메시**와 **관통 보정**은 착용 결과에 따라 추천합니다. 수동으로 선택한 목록은 슬롯을 바꿔도 유지됩니다. **추천 복원**으로 다시 자동 선택합니다. 기존 바디에 지원되는 힐 자세 키가 있고 평평한 신발 아래로 발이 보인다면 신발 슬롯에서 **평평한 신발 · 힐 자세와 발 수축 해제**를 켜고 비교하세요. 이 옵션은 기본으로 꺼져 있고 `Shrink_Foot` 선택과 함께 쓸 수 없습니다.
5. **착장 미리보기**에서 드래그로 회전하고 우클릭 드래그로 이동하며 휠로 확대합니다. 같은 시점에서 다시 비교할 수 있습니다. **착장 사본 만들기**를 누르면 `Assets/VCC-MCP/Outfits/`에 고유한 이름으로 저장하고 연결과 적용 결과를 재검사합니다. 원본과 현재 씬은 유지하고 사본의 업로드 ID를 비웁니다. 사본이 참조하는 원본 리소스를 유지하세요.
6. **씬에 배치**는 별도 동작이며 Undo로 취소할 수 있습니다. Play Mode와 VRChat에서 보행, 착석, 관통, 기존 FX 토글을 확인하세요. 일부 프리팹은 FX나 MA 설정으로 착용 상태와 체형 키가 바뀔 수 있습니다. 메뉴나 애니메이션은 자동으로 다시 작성하지 않습니다.

### 같은 부위가 겹칠 때

| 설정 | 처리 |
| --- | --- |
| 자동 | 부위와 레이어가 같으면 번호가 큰 슬롯이 우선합니다. 같은 슬롯 안에 함께 구성된 파츠는 유지합니다. 우선 슬롯을 제거하면 가려졌던 파츠를 다시 계산합니다. |
| 고정 | 다른 슬롯의 자동 선택보다 우선합니다. 고정끼리 충돌하면 저장을 보류합니다. |
| 제외 | 해당 파츠를 사용하지 않습니다. 모든 파츠가 빠진 슬롯은 저장하지 않습니다. |
| 중복 허용 | 해당 파츠를 다른 파츠와 함께 입힙니다. 슬롯의 체크박스는 그 슬롯 전체에 적용합니다. |

- 1번 헤어의 앞머리와 바보털이 분리돼 있다면 2번 앞머리와 3번 바보털이 그 부분만 교체합니다. 1번의 옆머리와 뒷머리는 남습니다. 2번만 중복 허용하면 앞머리는 두 겹, 바보털은 3번만 남습니다.
- 상의와 겉옷, 양말과 신발, 네일과 네일 장식은 별개로 다룹니다. 같은 네일끼리는 좌우와 손가락 범위를 확인합니다. 범위를 모르는 네일이 겹치면 직접 지정하세요. 범용 장식은 함께 유지합니다.
- 일체형 헤어는 제작자가 제공한 부위별 숨김 키가 명확할 때만 해당 키를 사용합니다. 부분 교체가 불가능하면 **고정**, **함께 착용**, **제외** 중에서 고릅니다. 기존 아바타의 일체형 메시가 일부만 겹치면 기존 메시 목록에서 유지할지 통째로 숨길지 결정합니다.
- 원본 메시를 분할하거나 정점, 삼각형, 스킨 웨이트를 바꾸지 않습니다. 기존 렌더러의 표시 여부와 기존 쉐이프키, MA 연결을 사본에서 설정합니다. 제외 파츠만 사용하는 것으로 확인된 의상 PhysBone은 사본에서 끕니다. 지원되는 치마의 착석 보정은 슬롯별로 끌 수 있습니다.

### 에이전트로 착용하기

MCP 초기화 지침과 `vcc-mcp://avatar/guide`에 같은 작업 순서가 들어 있습니다. 에이전트는 현재 프로젝트와 각 에셋의 이용·위임 조건을 먼저 확인합니다. 원본 파일을 전송하지 않으며, 렌더 이미지 공유가 허용됐을 때만 미리보기를 요청합니다. 검사만 요청받은 경우 저장하지 않습니다.

| MCP 도구 | 사용 방법 |
| --- | --- |
| `3davatar_status` | 씬의 `avatars`와 `outfit.wear.available`, `panelRevision`을 확인합니다. `prefabQuery`는 이름 또는 폴더 일부로 `Assets/` 아래 프리팹을 최대 50개 찾습니다. 검색된 항목의 호환성은 별도로 검사합니다. |
| `3davatar_wear_analyze` | 착용할 `prefab`의 실제 렌더러 경로, 기본 표시 상태, 부위와 범위를 읽습니다. 루트 렌더러 경로는 `.`입니다. |
| `3davatar_wear_plan` | `{}`로 현재 제어판의 `input`을 읽습니다. 독립적으로 검사할 때는 아바타 `prefab` 또는 `instanceId` 하나와 `slots`를 전달합니다. 패널 변경을 요청받았을 때만 전체 입력에 최신 `panelRevision`을 추가합니다. |
| `3davatar_wear_preview` | 유효한 `planId`와 선택 항목 `view`로 정면 `front`, 측면 `side`, 후면 `back` 중 하나의 PNG를 받습니다. |
| `3davatar_wear_apply` | 저장을 요청받고 `canApply`가 참일 때 같은 세션의 최신 `planId`로 한 번 호출합니다. `prefab` 경로, `receipt`, `validation`을 반환합니다. 씬 배치와 업로드는 하지 않습니다. |
| `3davatar_wear_validate` | 반환받은 `prefab`과 `receipt`를 그대로 전달합니다. 새 세션에서도 저장된 파츠, 프리팹 참조, 본 연결, 보정과 업로드 ID를 재검사할 수 있습니다. |

예를 들어 상하의 세트에서 기존 신발만 교체하고, 앞머리를 겹쳐 쓰는 계획은 다음과 같습니다. 파일 경로는 프로젝트에 있는 프리팹으로 바꾸세요.

```json
{
  "prefab": "Assets/Avatar/Base.prefab",
  "slots": [
    { "slot": 1, "prefab": "Assets/Wear/Set.prefab" },
    { "slot": 2, "prefab": "Assets/Wear/Sneakers.prefab" },
    { "slot": 3, "prefab": "Assets/Wear/Bangs.prefab", "allowOverlap": true }
  ]
}
```

수동 선택이 있으면 반환된 `input`에서 해당 설정을 보존하세요. `parts`의 항목은 `path`로 지정하며 `role`, `area`, `mode`(`Auto`, `Keep`, `Skip`, `Overlap`)를 조정할 수 있습니다. 슬롯별 `bone`은 위치가 맞는 일반 장신구의 Humanoid 본 이름입니다. `flatFeet`는 지원되는 신발 자세 보정을 명시적으로 요청할 때만 사용합니다. `hide`와 `shrink`는 생략하면 추천값을 사용하고 빈 배열이면 해당 추천을 적용하지 않습니다.

`slots[].parts[].active`와 `reason`, `hidden`, `warnings`, `conflicts`를 확인합니다. 부위나 부착 본이 불분명하거나 일체형 처리에 선택이 필요하면 결정이 필요한 항목을 모아 물어봅니다. 아바타나 선택이 달라지면 다시 계획합니다. 완료 후에는 교체·유지한 부위와 검증 결과, 남은 동작 확인 사항을 구분해 보고합니다.

기존 단일 의상 도구 `3davatar_outfit_inspect`, `3davatar_outfit_apply`, `3davatar_outfit_validate`도 유지됩니다. 처음 두 도구에는 아바타 `prefab` 또는 `instanceId`와 의상 `outfit`을, 재검사에는 생성된 `prefab`과 원래 `outfit` 경로를 전달합니다.

## 3D 아바타를 VSeeFace와 Warudo로 내보내기

씬 또는 프리팹에 있는 VRChat Humanoid 아바타를 VRM 0.x로 내보냅니다. 원본 모델과 의상의 변환 및 방송 이용 조건을 확인하고, 처음에는 저장한 프로젝트의 복사본에서 작업하세요.

1. 변환할 Avatars 프로젝트에 기본 패키지 1.2.0 이상과 [lilToon](https://github.com/lilxyzw/lilToon/releases) 2.3.4 이상을 준비합니다. VCC로 이미 설치했다면 그대로 사용합니다.
2. Unity에서 **Assets → Import Package → Custom Package**로 [UniVRM 0.131.2](https://github.com/vrm-c/UniVRM/releases/tag/v0.131.2)의 VRM 0.x용 `UniVRM-0.131.2_a471.unitypackage`를 한 번 가져옵니다. UniGLTF도 포함됩니다. 이미 같은 패키지가 있다면 중복 설치하지 마세요. VRM 1.0용 패키지만 설치한 상태에서는 이 변환기가 활성화되지 않습니다.
3. Unity를 닫고 VCC의 **Manage Project**에서 **VCC-MCP VRM (VSeeFace + Warudo)** 패키지를 추가합니다. 수동 설치를 선호한다면 [변환 모듈 ZIP](https://github.com/MCASE28/VCC-MCP/releases/download/v1.2.0/vseeface.zip)을 `Packages/io.github.mcase28.vcc-mcp.vseeface/`에 풀어 이 폴더 바로 아래에 `package.json`이 오도록 합니다. 두 설치 방법 중 하나만 사용하세요.
4. Unity를 다시 열고 **Tools → VCC-MCP → Control Panel → 3D 컨버팅**(기존 **3D VRM**)에서 버전과 사용 앱을 확인합니다. 아바타를 지정하고 **리그 및 표정 검사**로 Humanoid, 스킨 메시, 모음과 눈꺼풀 연결을 확인합니다.
5. VRM 저작자와 선택 사항인 제목을 입력하고 **VRM 0.x 변환**을 누릅니다. 매번 아래 위치의 새 `Avatar_<고유 ID>/` 폴더에 `.vrm`과 수정용 `_Setup.prefab`을 만듭니다. 내보내는 동안 UniVRM은 원본 텍스처 압축 설정을 일시 변경할 수 있으며 변환기가 복원을 시도합니다.

| 제어판 사용 앱 | MCP `target` | 저장 위치 | 블렌드셰이프 |
| --- | --- | --- | --- |
| VSeeFace + Warudo (제어판 기본값) | `both` | `Assets/VRMExports/` | 추가 표정을 유지한 공용 파일 한 개 |
| VSeeFace | `vseeface` | `Assets/VSeeFace/` | 표정에 쓰이는 항목으로 축소 |
| Warudo | `warudo` | `Assets/Warudo/` | 별도 매핑에 쓸 추가 표정 유지 |

[VSeeFace](https://www.vseeface.icu/)에서는 내보낸 파일을 직접 불러옵니다. [Warudo](https://docs.warudo.app/docs/assets/character)에서는 데이터 폴더의 `Characters`에 복사한 후 캐릭터 소스로 선택합니다. Warudo 전용 `.warudo` 모드 제작은 별도 과정입니다. 각 앱에서 옷, 투명 재질, 머리카락, 눈 깜빡임, 시선과 입 모양을 확인하세요.

| MCP 도구 | 입력과 결과 |
| --- | --- |
| `3davatar_status` | 모듈 활성화 여부, 설치 버전, 지원 대상과 씬의 아바타 ID |
| `3davatar_inspect` | `prefab` 경로 또는 `instanceId` 하나. 리그와 메시를 검사하고 모듈이 있으면 표정과 물리 설정도 분석 |
| `3davatar_export` | 같은 대상과 필수 `author`, 선택 `title`, `target`을 전달. 기존 호출과의 호환을 위해 MCP에서 `target`을 생략하면 `vseeface` 적용 |
| `3davatar_validate` | 내보낸 `vrm` 경로로 GLB 구조, VRM 0.x 메타데이터, 본, 모음과 눈 깜빡임 바인딩 검사 |

```json
{"prefab":"Assets/Avatars/Model.prefab","author":"Artist","target":"both"}
```

현재 착장의 Viseme, 눈 설정과 FX 표정에서 대응하는 VRM 클립을 찾습니다. lilToon은 MToon으로, PhysBone은 SpringBone으로 근사 변환합니다. FX 동작 로직이나 의상 전환 메뉴는 옮기지 않습니다. Modular Avatar처럼 빌드 시 합치는 구성은 먼저 복사본에 적용하세요. `missingBindings`가 있으면 해당 표정을 연결하거나 생성된 프리팹의 BlendShape 설정을 수정하고 UniVRM으로 다시 내보내세요.

## 2D 등신대 아바타

PC용 양면 등신대입니다. 관절형은 앞뒤 원화 사이에 얇은 옆면을 넣고 양팔과 다리가 움직이도록 Humanoid 본 19개를 연결합니다. 손가락 본 없이 각 손이 한 조각으로 움직입니다. 앞뒤 원화로 입체 인체를 복원하거나 등신대를 3D 방송용으로 변환하지 않습니다.

| 제작 모드 | 동작 |
| --- | --- |
| **Half** (메뉴 기본값) | 어깨부터 손까지 움직여 물건을 집고 Full과 같은 방식으로 앉습니다. 걷기·뛰기·점프 중에는 선 자세로 이동합니다. |
| **Full** | 기존 관절형입니다. 기본 이동 애니메이션과 집기·착석을 사용하며 대기 흔들림을 조절할 수 있습니다. |
| **2D** | 앞뒤 PNG로 관절 없이 양면 평면을 만듭니다. 관절 위치와 손발 설정은 필요 없습니다. |

1. **Tools → VCC-MCP → Control Panel → 2D 등신대 제작**에서 모드를 선택합니다. 이전 독립 시제품 패키지 `io.github.mcase28.2d2vrc`는 중복 설치하지 마세요.
2. `Assets/` 아래의 투명 전신 PNG를 선택합니다. 시트는 왼쪽 절반에 앞면, 오른쪽에 뒷면을 넣고 중앙에 투명 여백을 둡니다. 두 장이면 앞뒤를 각각 지정합니다. 뒷면은 뒤에서 본 원화 그대로 사용하세요.
3. Half와 Full에서는 **관절 위치 확인**을 누르고 원화 위의 점을 끌어 어깨, 팔꿈치, 손목, 손끝, 엉덩이, 무릎과 발목을 맞춥니다. 손목은 소매 끝, 손끝은 가장 아래쪽 손가락에 둡니다. 발목은 발등이 돌아갈 중심인 신발 입구 중앙에 둡니다. 엉덩이 양쪽의 높이는 같이 움직입니다.
4. 아래 설정을 조절한 뒤 **새 프리팹 생성 후 씬에 배치**를 누릅니다. `Assets/2D2VRC/Generated/`에 새 폴더를 만들며 이름이 겹치면 번호를 붙입니다. 기존 프리팹에는 자동 적용되지 않습니다. 씬 배치는 Undo로 취소할 수 있고 저장은 직접 합니다.
5. Half와 Full은 **Tools → VCC-MCP → 등신대 자세 테스트**에서 프리팹을 선택하고 아래 순서대로 확인합니다. 씬의 등신대나 그 아래 본을 선택해도 됩니다. 비활성 인스턴스도 저장된 프리팹의 복제본으로 검사하므로 씬에서 조절 중인 본과 활성 상태가 유지됩니다.
6. [VRChat SDK의 리그 요건](https://creators.vrchat.com/avatars/rig-requirements/)을 확인하고 PC용 **Builder → Build & Test**에서 시점, 발 위치, 양손으로 물건 집기, 착석과 일어서기를 확인합니다. 실제 잡기와 앉기는 클라이언트의 IK, 입력 장치와 월드의 Pickup 및 Station 설정에 따라 달라집니다.

Half는 서기와 앉기 두 자세를 원화의 관절 위치에서 추출해 [Base 레이어](https://creators.vrchat.com/avatars/playable-layers/)에 저장합니다. 보행과 자동 발걸음은 사용하지 않습니다. [Seated, Grounded, Upright](https://creators.vrchat.com/avatars/animator-parameters/)를 읽어 착석하거나 지상에서 몸을 낮출 때 앉고, 일어서면 원래 자세로 돌아옵니다. 손은 IK를 유지합니다. Sitting 레이어는 Full과 같은 SDK 기본값입니다. [월드 전용 의자](https://creators.vrchat.com/worlds/components/vrc_station/)에서 별도 애니메이션을 지정하면 실제 자세가 달라질 수 있습니다.

### 관절이 벌어질 때의 작업 기준

**자세를 바꿀 때 관절 사이로 배경이 보이지 않는 것이 우선입니다.** 어깨·소매 끝·바지 안쪽의 무늬가 조금 늘어나도 됩니다. 팔과 몸 사이, 다리 사이처럼 원래 떨어져 있는 공간은 유지합니다. 생성기는 앞뒤 원화의 경계를 각각 찾고, 맞닿는 부분의 정점과 본 가중치를 일치시킵니다. 손목에서는 소매 끝을 손등 각도에 맞춰 비틉니다.

| 검사 | 재생을 멈추고 슬라이더로 확인할 지점 |
| --- | --- |
| T 포즈 | 양팔을 수평으로 편 뒤 왼쪽과 오른쪽 어깨만 따로 0~90° 돌립니다. 앞뒤에서 목깃과 소매 사이, 겨드랑이에 틈이 생기는지 봅니다. |
| 걷기·뛰기 | Half는 재생 내내 선 자세를 유지합니다. Full은 발이 교차할 때와 보폭이 가장 클 때 골반·옷단·무릎을 살핍니다. **발 확대**를 켜고 걷기 0%에서 좌우 각도를 −48°와 48°로 바꿔 양발의 앞코와 뒤꿈치를 확인합니다. 측면에서 발을 들기 시작할 때도 발목과 밑창을 확인합니다. |
| 집기 | 좌우 손을 바꿔 가며 주황색 큐브를 향해 뻗고 들어 올린 뒤 놓을 때 손목과 소매가 붙어 있는지 봅니다. |
| 앉기 | 내려가는 중간과 무릎을 굽힌 끝 자세에서 골반과 허벅지 사이를 살핍니다. 다시 설 때 발바닥이 원래 높이로 돌아오는지 확인합니다. |

`2davatar_validate`의 `seams.connected`는 양쪽 어깨와 손목의 정점 위치, 가중치와 판 옆면의 연결을 검사합니다. 원화의 투명 픽셀이나 모든 동작에서의 가림까지 판정하지는 않습니다. 값이 `false`이거나 육안으로 틈이 보이면 앞뒤 윤곽과 관절 위치를 다시 맞추고 새 프리팹을 만들어 비교하세요. 기존 프리팹은 검사 후 교체합니다. 패키지 업데이트만으로 기존 메시는 바뀌지 않습니다.

### 등신대 설정과 MCP 도구

| 항목 | 기본값과 조절 방법 |
| --- | --- |
| 키와 눈높이 | `height` 1.65 m, `eye` 0.89. 발바닥부터 눈까지 높이를 키로 나눈 값이며 시점은 판 앞쪽 4 cm |
| 판 두께 | `thickness` 0.014 m. 제어판에서는 3~40 mm. 손은 소매 끝에서 두꺼워 보이지 않도록 키의 0.31% 이내로 제한 |
| 손등 각도 | `handAngle` 45°. 양손을 손목에서 바깥쪽으로 대칭 회전. 정면 0°에서 측면 90° 사이로 조절하며 45°에서는 양쪽 모두 손등 폭이 약 71% |
| 손등 원화 | `handBack`은 기본 `front`. 손등이 뒷면 원화에 그려져 있으면 `back` 선택 |
| 발등 각도 | `footAngle` 35°. 발등 그림을 양쪽 발목 중심으로 바깥쪽으로 돌립니다. 손과 별도로 정면 0°부터 측면 90°까지 조절합니다. |
| 발끝 돌출 | `toeLengthRatio` 0.085. 키의 0~14%를 앞코에 더합니다. 키 1.65 m에서 기본값 8.5%는 약 14 cm입니다. 0으로 두면 각도만 적용하며 `footAngle`도 0으로 두면 기존 평면 발이 됩니다. |
| 대기 흔들림 | `sway` 0.65. 0~1 사이로 조절하며 0이면 비활성화. [Additive 레이어](https://creators.vrchat.com/avatars/playable-layers/)에서 팔과 다리만 조금씩 움직이며 이동하거나 착석하면 중지 |
| 제작 모드 | `2davatar_build`의 `mode`에 `Half`, `Full`, `2D` 중 하나를 지정합니다. 기존 MCP 호출 호환을 위해 생략하면 Full, `rigged: false`는 2D입니다. `2davatar_validate`에서 생성된 모드를 확인할 수 있습니다. |

발등 각도와 앞코 길이는 독립적으로 조절합니다. 발목 아래에서 발등은 앞으로, 뒤꿈치는 조금 뒤로 뻗습니다. 정면 폭과 밑창 높이는 유지하고 종아리와 발목은 한 판으로 이어집니다. 옆면은 앞뒤 원화의 일부를 이어 채우므로 무늬가 늘어날 수 있습니다. 맨발이나 형태가 다른 신발은 돌출 길이를 줄여 비교해 보세요.

`2davatar_validate`는 메시에서 손발 각도(`handDegrees`, `footDegrees`)와 양발의 전체 앞뒤 길이(`footDepthMeters.left`, `footDepthMeters.right`)를 측정합니다. 전체 길이에는 그림의 기울기, 판 두께와 뒤꿈치도 포함됩니다. 걷기·뛰기 미리보기는 각 신발의 길이에 맞게 발목 높이를 보정합니다. 실제 VRChat의 보행과 바닥 접촉은 클라이언트에서 확인하세요.

자동 관절 추정에는 팔을 내리고 손과 몸통, 두 다리 사이에 투명한 틈이 있는 원화가 적합합니다. 가려진 부분을 새로 그리지 않으므로 팔을 교차한 자세나 긴 옷, 크게 다른 앞뒤 윤곽은 움직일 때 잘리거나 늘어날 수 있습니다. 서로 같은 자세와 비율로 준비하세요. 파일은 장당 최대 4096 × 4096, 32 MiB입니다. 알파 128 이상인 영역을 자르고 각 면에 8 px씩 여백을 더해 합친 아틀라스도 4096 × 4096 이하여야 합니다. 원본 임포트 설정은 유지합니다.

| MCP 도구 | 입력과 결과 |
| --- | --- |
| `2davatar_status` | 프로젝트, 씬, Unity 및 SDK 버전과 재생·컴파일 상태 |
| `2davatar_inspect` | `sheet` 또는 `front`와 `back`의 영역, 비율 차이, 예상 관절 위치 `joints` |
| `2davatar_build` | 같은 PNG 입력과 `name`으로 프리팹 생성. 필요한 관절만 `joints`에 전달해 보정. `place` 기본값은 false |
| `2davatar_validate` | 반환된 `prefab` 경로의 메시, 시점과 재질 검사. 관절형은 본, 가중치, 판 두께, 손발 각도, 양발의 앞뒤 길이와 어깨·손목·옆면 연결(`seams`)도 검사 |

`joints`의 좌표는 여백을 잘라낸 앞면 그림의 왼쪽 아래가 [0, 0], 오른쪽 위가 [1, 1]입니다. 캐릭터의 오른손인 `rightWrist`는 화면 왼쪽입니다. 실제 원화의 `2davatar_inspect` 결과를 확인한 후 조절하세요.

```json
{"name":"Standee","sheet":"Assets/Inputs/Sheet.png","handAngle":45,"footAngle":35,"toeLengthRatio":0.085,"thickness":0.014,"sway":0.65,"place":true}
```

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

### 월드 조명

Player, PlayerLocal, MirrorReflection 레이어에 적용되는 빛을 확인합니다. 스폰, 좌석, 무대, 창가에서 앉은 높이와 선 높이, 정면광과 역광을 비교하세요. 자체 발광이 없는 재질의 가시성과 장식등 주변 과노출을 살피고 Unity에서 확인한 결과와 VRChat Build & Test 결과를 구분합니다. 이 지침은 기존 씬에 조명을 자동으로 추가하지 않습니다.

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
