# 개발 및 테스트

릴리스 ZIP을 만들 때만 Python 3.10 이상이 필요합니다. 이용자의 Unity 프로젝트에서는 Python을 설치할 필요가 없습니다.

## 로컬 검증

Avatars의 `StandeeSmoke.Run`과 Worlds의 `WorldSmoke.CheckSessionStartup`에서 제어판 제목의 버전이 설치된 패키지와 일치하는지 검사합니다. Unity에서 제어판 폭을 410px로 줄이고 제작 탭과 서버 탭을 오가며 버전과 서버 상태가 겹치지 않는지 확인합니다.

`python scripts/build.py --archive-only`로 ZIP만 만듭니다. 이 모드는 아직 배포하지 않은 버전을 index.json에 추가하지 않습니다. 설치용 ZIP에 포함되는 비텍스트 파일은 `Samples~/Navi/sheet.png` 하나입니다.

### 아바타 테스트

1. Windows Unity 2022.3.22f1과 VRChat Avatars SDK 3.10.4 이상의 빈 테스트 프로젝트를 준비합니다. 실제 작업 중인 프로젝트에서 테스트를 실행하지 마세요.
2. 기본 ZIP을 `Packages/io.github.mcase28.vcc-mcp/`에 풉니다. `tests/StandeeSmoke.cs`와 `tests/RigSmoke.cs`를 함께 `Assets/Editor/`로 복사합니다. 패키지의 `Samples~/Navi/sheet.png`를 `Assets/Inputs/Navi.png`로 복사합니다. 이 시트는 회귀 테스트용입니다. 제어판은 샘플을 가져오지 않습니다.
3. Unity 실행 인자로 `-batchmode -quit -projectPath <프로젝트> -executeMethod StandeeSmoke.Run -logFile <로그>`를 전달합니다. Unity 렌더에는 그래픽 장치가 필요합니다.
4. 로그에서 `[RigSmoke] PASS`, `[StandeeSmoke] PASS`와 종료 코드 0을 확인합니다. 아바타 제어판의 두 줄 메뉴, 서버의 실제 HTTP 초기화와 가이드, 명시적인 `prefabQuery` 검색과 선택 상태 유지, 2D 도구 4개와 3D 도구 12개 노출, 잘못된 입력 및 월드 도구 거부, 원화 두 입력 방식, 고정형 생성과 내보내기, 관절형의 3D 변환 거부를 검사합니다.
5. `RigSmoke`는 SDK의 `AnalyzeIK`와 `proxy_idle`, `proxy_tpose`, `proxy_walk_forward`, `proxy_run_forward`, `proxy_stand_point`, `proxy_sit`을 사용합니다. 단일 프레임인 SDK 자세와 별개로, 미리보기의 T 포즈·좌우 어깨 단독 회전·걷기·뛰기·양손 각각 집기·앉기와 복귀를 33개 시점씩 검사합니다. `BakeMesh`로 변형된 접합점 사이가 0.1 mm 이상 벌어지거나 보폭, 손과 큐브 접촉, 무릎 굽힘, 시작 자세 복귀 조건이 깨지면 실패합니다. 원화의 투명 영역은 [관절이 벌어질 때의 작업 기준](../README.md#관절이-벌어질-때의-작업-기준)에 따라 앞뒤와 옆에서 별도로 확인합니다. SDK에서 내부 함수나 샘플 위치가 바뀌면 테스트 경로를 확인하세요.
6. 프로젝트 루트의 `hands.png`는 왼쪽부터 35°·45°·55°이며 위는 정면, 아래는 측면입니다. `rig-preview.png`에서는 앞·사선·옆·뒤와 손 확대, 대기·팔 뻗기·착석을 확인합니다. `hands-default.png`는 기본값에서 양손과 측면 손등을 확대해 보여줍니다. `preview.png`와 `Navi.unitypackage`는 고정형 결과입니다.
7. 에디터 종료 후 같은 테스트 프로젝트에서 `-executeMethod RigSmoke.Reload`를 실행합니다. `rig-test.json`에 기록된 Full과 Half 프리팹을 새 세션에서 불러와 자세와 애니메이션을 다시 검사하고 `[RigSmoke] Reopened prefab PASS`를 확인합니다.

메뉴는 **Half / Full / 2D** 순서로 표시하며 처음에는 Half가 선택됩니다. 기존 MCP 호출은 모드를 생략하면 Full로, `rigged: false`를 지정하면 2D로 생성됩니다. Half는 걷기·뛰기의 33개 시점에서 모든 정점이 제자리에 있는지, 양쪽 집기와 착석 검사가 Full과 동일하게 통과하는지 확인합니다. `[Half] Controller PASS`는 별도 Animator 재생 검사입니다. 공중에서 선 자세 유지, 착석과 지상에서 몸 낮추기, 일어서기, 손 추적 설정을 확인합니다. `half-preview.png`는 자세 테스트의 이동·집기·착석 순입니다.

PC용 VRChat Build & Test에서는 걷기·뛰기·점프 때 발이 교차하지 않는지, 좌우 손으로 물건을 집을 수 있는지, 기본 의자에 앉고 일어서는지 확인합니다. 별도 컨트롤러를 쓰는 월드 의자는 구분해 기록합니다.

손발 회귀 검사는 MCP 기본값(손 45°, 발 35°, 앞코 돌출 8.5%), 범위 밖의 입력 거부, 0°·45°·90° 조합과 돌출 길이 0·8.5·14%를 포함합니다. 발목 위치를 옮긴 뒤 발등 회전, 앞코와 뒤꿈치의 방향, 정면 폭, 밑창 높이와 종아리 위치를 비교합니다. 걷기·뛰기에서 발이 0.1 mm 넘게 바닥을 뚫거나 걷기에서 두 발이 모두 바닥에서 0.1 mm 이상 뜨면 실패합니다. **등신대 자세 테스트 → 발 확대**에서 걷기 0%의 좌우 −48°·48°와 양쪽 측면을 확인하세요.

#### 3D 뚜따

Modular Avatar 없이도 기본 아바타 테스트가 통과하고 `3davatar_status`의 `outfit.available`이 false여야 합니다. 구버전 컴파일과 도구 등록 확인에는 SDK 3.10.4, Modular Avatar 1.12.5, NDMF 1.7.10을 함께 사용합니다. MA 1.12.0과 NDMF 1.7.0은 NDMF 초기화 중 예외가 발생합니다. MA 1.12.0과 NDMF 1.7.10, 1.9.4 또는 1.14.0을 조합하면 구버전 MA 내부에서 `IVirtualizeMotion` 컴파일 오류가 발생합니다.

1. 별도의 비공개 테스트 프로젝트에 Avatars SDK 3.10.7, Modular Avatar 1.17.1, NDMF 1.14.0, lilToon 2.4.1과 기본 패키지를 설치합니다. 비공개 테스트용 시나노 1.02와 [Classical Dress](https://booth.pm/ja/items/9042198), [Day dreaming](https://booth.pm/ja/items/6175841), [Melty Phantasma](https://booth.pm/ja/items/8479073)는 제작자 패키지의 원래 경로로 가져옵니다. 테스트 프로젝트와 모델 파일은 커밋하거나 배포용 ZIP에 넣지 않습니다.
2. `StandeeSmoke.cs`, `RigSmoke.cs`, `OutfitSmoke.cs`, `OutfitPlaySmoke.cs`를 `Assets/Editor/`에 넣고 그래픽 장치를 사용해 `-batchmode -quit -projectPath <프로젝트> -executeMethod OutfitSmoke.Run -logFile <로그>`로 실행합니다. 프리팹 검색 및 호환성 검사 18건, 잘못된 입력 거부, 시나노 프리팹과 씬 사본, 원본 파일 보존, 업로드 ID 제거, MA 연결과 체형 보정, 생성된 3종의 NDMF 처리와 자세별 스킨 변형을 확인합니다. `[OutfitSmoke] PASS`와 종료 코드 0이 기준입니다.
3. 새 세션에서 `-executeMethod OutfitSmoke.Reload`로 `outfit-test.json`의 세 프리팹을 다시 검사할 수 있습니다. `outfit-0.png`부터 `outfit-2.png`는 에디터에서 물리 재생 없이 검사한 메시입니다.
4. 같은 프로젝트에서 `-batchmode -projectPath <프로젝트> -executeMethod OutfitPlaySmoke.Start -logFile <로그>`로 실행합니다. Play Mode에서 직접 종료하므로 `-quit`과 `-nographics`는 빼세요. `Assets/Shinano-Outfits.unity` 또는 뒤에 번호가 붙은 테스트 씬을 생성합니다. SDK 대기 → 보행 자세 → 착석 → 대기 순으로 전환하며 손과 골반 위치, 치마 본 이동과 앞쪽 본 교차를 검사합니다. `[OutfitPlay] PASS`, 종료 코드 0과 프로젝트 루트의 `play-0.png`부터 `play-3.png`까지 앞·사선·착석·뒤 렌더를 확인합니다.
5. 실제 VRChat에서 손 위치, 의자 높이, 격한 움직임과 기존 의상 토글을 별도로 확인합니다. 긴 치마는 손이 안으로 들어갈 수 있습니다. 제작자 기본 물리와 비교할 때는 착석 보정을 끄세요.

#### 여러 착용 프리팹과 에이전트

1. 위 비공개 프로젝트에 Watagashi hair의 A(MA)와 B(일반), 横須賀スカジャン의 Shinano Type2를 추가하고 `tests/WearSmoke.cs`와 `tests/WearPanelSmoke.cs`를 `Assets/Editor/`에 복사합니다. 전체 입력 경로는 `WearSmoke.cs` 상단에 있습니다. 슬롯 검증 환경은 Unity 2022.3.22f1, Avatars SDK 3.10.7, MA 1.20.2, NDMF 1.15.4, lilToon 2.4.1입니다.
2. 그래픽 장치를 사용해 `-batchmode -quit -projectPath <프로젝트> -executeMethod WearSmoke.Run -logFile <로그>`를 실행합니다. HTTP로 8개 슬롯의 우선순위와 복원, 분리형·일체형 헤어, 기존 숨김 키, 좌우와 손가락, 장신구 단독 착용, 잘못된 입력, 패널 동기화, 오래된 계획과 중복 저장 거부, 원본 보존을 확인합니다. `[WearSmoke] PASS`와 종료 코드 0을 확인합니다.
3. 프로젝트 루트의 `wear-original.png`와 `wear-front.png`를 비교하고 `wear-side.png`, `wear-back.png`로 신발과 머리 위치를 확인합니다. 새 에디터 세션에서 `-executeMethod WearSmoke.Reload`를 실행해 `wear-test.json`의 사본과 검증 정보를 읽고 NDMF 처리 후 머리와 발 본 연결을 검사합니다.
4. 같은 프로젝트에서 `OutfitSmoke.Run`과 `WearSmoke.Run`의 두 결과가 준비되면 `-batchmode -projectPath <프로젝트> -executeMethod OutfitPlaySmoke.StartWear -logFile <로그>`를 실행합니다. `-quit`과 `-nographics`는 빼세요. 4번째 아바타가 헤어와 의상 세트를 함께 착용합니다. 각 자세에서 머리와 신발 연결, 귀걸이 제외, 힐 자세 해제가 유지되는지 확인합니다.
5. `-batchmode -quit -executeMethod WearPanelSmoke.Run`으로 폭 385px의 검사 창에서 실제 제어판 그리기, 슬롯 교환 시 선택 유지, 변경 전 계획 차단과 일체형 경고를 확인합니다. 제어판에서 헤어, 앞머리, 바보털을 각각 넣어 부분 교체와 중복 허용을 비교합니다. 고정된 두 파츠가 겹치거나 일체형의 부위를 따로 숨길 수 없으면 사본 만들기가 잠겨야 합니다. 실제 VRChat의 FX 메뉴와 움직임은 따로 검사합니다.

#### VSeeFace와 Warudo 모듈 검증

- `python scripts/build_vseeface.py`로 `dist/vseeface.zip`을 빌드합니다. [ouor/vrc-to-vrm 고정 커밋](https://github.com/ouor/vrc-to-vrm/tree/3b3e25f40970c915c31f5af7e6d89bc68d59b5d8)의 ZIP과 SHA-256을 대조합니다. 로컬 ZIP은 `--source <ZIP>`으로 지정합니다. MIT 고지와 변환 코드만 포함하고 네임스페이스를 분리하며 기존 결과 폴더를 덮어쓰지 않습니다.
- 별도 Avatars SDK 3.10.7 테스트 프로젝트에 [3D 모듈 설치](../README.md#3d-아바타를-vseeface와-warudo로-내보내기)를 마치고 위 두 스크립트와 `tests/VSeeFaceSmoke.cs`를 함께 `Assets/Editor/`에 둡니다. 앞의 3단계 명령에서 `-executeMethod VSeeFaceSmoke.Run`을 사용합니다.
- `[VSeeFaceSmoke] PASS`와 종료 코드 0을 확인합니다. 자체 생성한 Humanoid의 프리팹과 씬 인스턴스로 기본 호출, 공용, Warudo, VSeeFace를 검사합니다. UniVRM으로 네 파일을 다시 불러와 표정 8개 연결, 추가 블렌드셰이프 유지 여부, MToon과 SpringBone을 확인하고 원본 파일과 참조를 대조합니다. 이어서 Avatars SDK의 PC용 Robot Avatar 예제 씬을 열고 공용 VRM으로 변환해 다시 불러온 뒤 본, 표정, SpringBone을 검사합니다. 실제 방송 앱에서 외형과 트래킹을 따로 확인하세요.

#### 2D 등신대 착석 확인

1. PC의 VRChat **Build & Test**에서 손을 내리고 거울로 앞과 옆에서 손등, 소매 연결, 판 두께를 확인합니다. 각 손으로 물건을 집고 뻗고 놓습니다. 컨트롤러 모드와 데스크톱을 구분해 기록합니다.
2. 같은 등신대로 서기 → 착석 → 일어서기를 반복합니다. 일반 앉기와 의자(VRCStation) 착석을 구분합니다. 눈높이 변화, 허리와 좌석의 높이 차이, 무릎 방향과 발이 바닥을 뚫는 정도를 확인합니다.
3. 일어선 뒤 원래 높이와 자세로 돌아오는지, 이동이나 착석 중에 추가 흔들림이 멈추는지 확인합니다. 어긋난 경우 원화의 관절 위치, 입력 방식, 정면과 측면 화면, Builder의 첫 오류를 기록합니다. SDK 포즈 재생으로는 실제 Pickup과 Station 연동을 확인할 수 없습니다.

## 릴리스 준비

1. `Package/package.json`의 version과 url을 함께 변경합니다. 이미 공개한 버전의 ZIP은 교체하지 않습니다.
2. 기본 패키지만 출시하면 `python scripts/build.py`를 실행합니다. VRM 모듈도 함께 출시하면 `python scripts/build_vseeface.py`로 모듈을 먼저 만들고 `python scripts/build.py --with-vrm`을 실행합니다. `dist/`에 ZIP이 생성되며 `index.json`에 이전 버전을 유지한 채 각 패키지의 새 버전과 SHA-256이 추가됩니다.
3. 아래 검증을 거쳐 변경사항을 커밋하고 해당 커밋에 `v<version>` 태그로 GitHub Release를 만듭니다. 생성된 기본 ZIP과 함께 배포하는 선택 모듈 ZIP을 이름 그대로 첨부합니다. 공개 다운로드를 확인한 뒤 `main`의 목록을 갱신합니다.
4. 인증 없이 공개 목록과 ZIP을 내려받아 해시를 확인합니다. VCC에서 목록을 새로고침하고 테스트 월드의 Manage Project에서 사용 가능한 버전을 확인합니다.

## 월드 통합 테스트

아래 테스트는 별도로 만든 **폐기 가능한 VRChat 월드 프로젝트** 전용입니다. 씬과 프로젝트별 MCP 설정 파일을 쓰므로 실제 작업 프로젝트에는 테스트 파일을 복사하지 마세요. 테스트 스크립트는 릴리스 ZIP에 포함되지 않습니다.

1. 저장소 루트에 `test-project`라는 이름으로 VCC World 프로젝트(Unity 2022.3.22f1, Worlds 3.10.7)를 준비합니다. ClientSim이 입력을 읽을 수 있도록 테스트 프로젝트의 **Active Input Handling**이 **Both**인지 확인합니다. Unity를 닫고 ZIP을 `test-project/Packages/io.github.mcase28.vcc-mcp`에 풉니다. 그 안의 Editor에 이 디렉터리의 WorldSmoke.cs와 PlaySmoke.cs를 복사합니다.
2. 첫 설치는 새 프로젝트 경로에서 검증합니다. Unity Editor에 `-batchmode -nographics -projectPath <테스트 프로젝트 절대 경로> -executeMethod VccMcp.Editor.WorldSmoke.CheckSessionStartup -quit -logFile <시작 로그>`를 전달합니다. VCC 목록의 정식 버전 선택과 다른 저장소 제외를 검사합니다. 배치 모드에서 서버가 꺼져 있는지 확인한 뒤 일반 에디터의 시작 콜백을 직접 실행합니다. 첫 연결 키 발급 후 서버 시작, 수동 정지 유지 여부를 검사합니다.
3. 이전 테스트에서 생성된 `test-project/Library/endpoint.txt`와 `verify.txt`가 남아 있다면 두 파일만 지웁니다. Unity Editor 실행 파일에 `-batchmode -nographics -projectPath <테스트 프로젝트 절대 경로> -executeMethod VccMcp.Editor.WorldSmoke.Start -logFile <로그 파일>`을 전달합니다. 새 세션에서 시작 검사를 반복합니다. 테스트가 직접 종료하므로 -quit은 사용하지 않습니다.
4. `Library/endpoint.txt`가 생성된 후 별도의 터미널에서 Python MCP SDK 2.2.0으로 `python tests/smoke.py`를 실행합니다. MCP 연결, 월드 도구 18개와 단일 지침 리소스, 패키지 버전 일치, 월드 보호, 일괄 편집 롤백, SDK 에셋 배치, UdonSharp 연결과 씬 저장을 검사합니다. Unity 로그에서 `VCC-TEST PASS saved scene`과 종료 코드 0을 확인합니다.
5. 앞의 Unity 명령에서 executeMethod를 `VccMcp.Editor.PlaySmoke.Start`로 바꿔 같은 프로젝트를 실행합니다. ClientSim에서 버튼 토글, 영역 진입과 퇴장, 좌석 진입 및 하차 후 이동을 확인하고 종료합니다. VRChat 클라이언트와 멀티플레이 동작은 별도 검증 대상입니다.

6. 그래픽 장치가 있는 에디터에서 5단계까지 끝난 같은 테스트 프로젝트를 사용합니다. `tests/EditorSmoke.cs`도 패키지의 Editor 폴더로 복사합니다. `-batchmode -projectPath <프로젝트 절대 경로> -executeMethod VccMcp.Editor.EditorSmoke.Start -logFile <로그 파일>`로 실행합니다. `-quit`과 `-nographics`는 제외합니다.
7. `test-project/Library/editor-ready.txt`가 생기면 저장소 루트에서 `python tests/editor_smoke.py`를 실행합니다. 새 파일 가져오기, C# 및 UdonSharp 컴파일, 의도적인 C# 오류 검출과 복구, 로그 필터와 가림 처리, 도메인 재로드 후 같은 세션 유지, ClientSim 시작·종료, Play Mode 편집 거부, 두 종류의 PNG를 확인합니다. `Editor lifecycle PASS`와 Unity 종료 코드 0을 확인합니다. `Library/scene.png`와 `Library/game.png`에서 테스트 오브젝트를 확인할 수 있습니다.

`endpoint.txt`, `editor-ready.txt`와 에이전트 설정 파일에는 로컬 연결 키가 포함되므로 공유하지 마세요.
