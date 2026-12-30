# 개발 및 테스트

릴리스 ZIP을 만들 때만 Python 3.10 이상이 필요합니다. 이용자의 Unity 프로젝트에서는 Python을 설치할 필요가 없습니다.

## 로컬 검증

`python scripts/build.py --archive-only`로 ZIP만 만듭니다. 이 모드는 아직 배포하지 않은 버전을 index.json에 추가하지 않습니다. 설치용 ZIP에 포함되는 비텍스트 파일은 `Samples~/Navi/sheet.png` 하나입니다.

### 아바타 테스트

1. Windows에서 폐기 가능한 Unity 2022.3.22f1 Avatars 프로젝트(Base 및 Avatars 3.10.4)를 준비합니다. 독립형 2D2VRC와 Worlds SDK는 설치하지 않습니다.
2. ZIP을 `Packages/io.github.mcase28.vcc-mcp/`에 풀고 `tests/StandeeSmoke.cs`를 `Assets/Editor/`, 패키지의 `Samples~/Navi/sheet.png`를 `Assets/Inputs/Navi.png`로 복사합니다.
3. Unity 실행 인자로 `-batchmode -quit -projectPath <프로젝트> -executeMethod StandeeSmoke.Run -logFile <로그>`를 전달합니다. 그래픽 장치가 필요합니다. 매번 테스트 씬을 만들고 프로젝트 루트의 preview.png와 Navi.unitypackage를 갱신합니다.
4. 로그에서 `[StandeeSmoke] PASS`와 종료 코드 0을 확인합니다. HTTP 초기화, VCC-MCP 서버와 아바타 가이드, 등신대 도구 4개만 노출, 월드 도구 거부, 평면 메시, 예제 불러오기, PNG 두 입력 방식의 결과 일치, 잘못된 입력 거부, 프리팹 검사, 씬 재개방, 렌더와 내보내기를 검사합니다. 실제 착용은 VRChat에서 확인합니다.

#### 2D 등신대 착석 확인

전신 등신대는 본 없이 양면 평면으로 유지합니다. VR 트래커 연동은 제외합니다. 착석 동작은 아직 검증하지 않았으며 `StandeeSmoke`의 통과 범위에 포함되지 않습니다.

1. VRChat에서 같은 등신대로 서기 → 착석 → 일어서기를 반복합니다. 일반 앉기 동작과 의자(VRCStation) 착석을 구분해 기록합니다.
2. 본인 시점에서 눈높이 변화를 확인하고, 거울이나 다른 사용자 시점에서 허리와 좌석의 높이 차이, 하반신이 의자나 바닥을 뚫는 정도, 일어난 뒤 원래 위치로 돌아오는지 확인합니다.
3. 원화의 허리 부근을 좌석 높이에 맞추는 방식은 후보입니다. 기본 동작을 확인한 뒤 조정이 필요한지 판단합니다. 검증 전에는 모든 원화에 같은 허리 높이 비율을 적용하지 않습니다.

## 릴리스 준비

1. `Package/package.json`의 version과 url을 함께 변경합니다. 이미 공개한 버전의 ZIP은 교체하지 않습니다.
2. 저장소 루트에서 `python scripts/build.py`를 실행합니다. Unity 패키지 ZIP이 dist에 만들어지고, index.json에는 이전 버전을 유지한 채 새 버전과 SHA-256이 추가됩니다.
3. 아래 검증을 거쳐 변경사항을 커밋하고 해당 커밋에 `v<version>` 태그로 GitHub Release를 만듭니다. 생성된 ZIP을 이름 그대로 첨부합니다.
4. 인증 없이 공개 목록과 ZIP을 내려받아 해시를 확인합니다. VCC에서 목록을 새로고침하고 테스트 월드의 Manage Project에서 사용 가능한 버전을 확인합니다.

## 월드 통합 테스트

아래 테스트는 별도로 만든 **폐기 가능한 VRChat 월드 프로젝트** 전용입니다. 씬과 프로젝트별 MCP 설정 파일을 쓰므로 실제 작업 프로젝트에는 테스트 파일을 복사하지 마세요. 테스트 스크립트는 릴리스 ZIP에 포함되지 않습니다.

1. 저장소 루트에 `test-project`라는 이름으로 VCC World 프로젝트(Unity 2022.3.22f1, Worlds 3.10.7)를 준비합니다. ClientSim이 입력을 읽을 수 있도록 테스트 프로젝트의 **Active Input Handling**이 **Both**인지 확인합니다. Unity를 닫고 ZIP을 `test-project/Packages/io.github.mcase28.vcc-mcp`에 풉니다. 그 안의 Editor에 이 디렉터리의 WorldSmoke.cs와 PlaySmoke.cs를 복사합니다.
2. 첫 설치는 새 프로젝트 경로에서 검증합니다. Unity Editor에 `-batchmode -nographics -projectPath <테스트 프로젝트 절대 경로> -executeMethod VccMcp.Editor.WorldSmoke.CheckSessionStartup -quit -logFile <시작 로그>`를 전달합니다. VCC 목록의 정식 버전 선택과 다른 저장소 제외를 검사합니다. 배치 모드에서 서버가 꺼져 있는지 확인한 뒤 일반 에디터의 시작 콜백을 직접 실행합니다. 첫 연결 키 발급 후 서버 시작, 수동 정지 유지 여부를 검사합니다.
3. 이전 테스트에서 생성된 `test-project/Library/endpoint.txt`와 `verify.txt`가 남아 있다면 두 파일만 지웁니다. Unity Editor 실행 파일에 `-batchmode -nographics -projectPath <테스트 프로젝트 절대 경로> -executeMethod VccMcp.Editor.WorldSmoke.Start -logFile <로그 파일>`을 전달합니다. 새 세션에서 시작 검사를 반복합니다. 테스트가 직접 종료하므로 -quit은 사용하지 않습니다.
4. `Library/endpoint.txt`가 생성된 후 별도의 터미널에서 Python MCP SDK 2.2.0으로 `python tests/smoke.py`를 실행합니다. MCP 연결, 월드 도구 18개와 단일 지침 리소스, 패키지 버전 일치, 월드 보호, 일괄 편집 롤백, SDK 에셋 배치, UdonSharp 연결과 씬 저장을 검사합니다. Unity 로그에서 `VCC-TEST PASS saved scene`과 종료 코드 0을 확인합니다.
5. 앞의 Unity 명령에서 executeMethod를 `VccMcp.Editor.PlaySmoke.Start`로 바꿔 같은 프로젝트를 실행합니다. ClientSim에서 버튼 토글, 영역 진입과 퇴장, 좌석 위치를 확인하고 종료합니다. VRChat 클라이언트와 멀티플레이 동작은 별도 검증 대상입니다.

6. 그래픽 장치가 있는 에디터에서 5단계까지 끝난 같은 테스트 프로젝트를 사용합니다. `tests/EditorSmoke.cs`도 패키지의 Editor 폴더로 복사합니다. `-batchmode -projectPath <프로젝트 절대 경로> -executeMethod VccMcp.Editor.EditorSmoke.Start -logFile <로그 파일>`로 실행합니다. `-quit`과 `-nographics`는 제외합니다.
7. `test-project/Library/editor-ready.txt`가 생기면 저장소 루트에서 `python tests/editor_smoke.py`를 실행합니다. 새 파일 가져오기, C# 및 UdonSharp 컴파일, 의도적인 C# 오류 검출과 복구, 로그 필터와 가림 처리, 도메인 재로드 후 같은 세션 유지, ClientSim 시작·종료, Play Mode 편집 거부, 두 종류의 PNG를 확인합니다. `Editor lifecycle PASS`와 Unity 종료 코드 0을 확인합니다. `Library/scene.png`와 `Library/game.png`에서 테스트 오브젝트를 확인할 수 있습니다.

`endpoint.txt`, `editor-ready.txt`와 에이전트 설정 파일에는 로컬 연결 키가 포함되므로 공유하지 마세요.
