# VRC-3d

월드 소품을 단순한 도형의 조합으로 제작하는 Rust 편집기입니다. VCC 릴리스에는 Windows x64 실행 파일이 포함됩니다. 별도 설치 없이 Unity의 **Tools → VCC-MCP → Control Panel → VRC-3d**에서 실행하세요.

## MCP로 모델 만들기

`vrc3d_create`에 아래 인자를 보내면 두 재질을 쓰는 벤치가 생성됩니다. 이미 있는 모델 이름은 덮어쓰지 않습니다.

```json
{
  "modelName": "Bench",
  "name": "창가 벤치",
  "position": [2, 0, 2],
  "materials": [
    { "name": "oak", "rgb": [116, 70, 48] },
    { "name": "cloth", "rgb": [36, 97, 103] }
  ],
  "parts": [
    { "name": "base", "shape": "box", "material": 0, "position": [0, 0.18, 0], "rotation": [0, 0, 0], "size": [1.6, 0.36, 0.5] },
    { "name": "seat", "shape": "rounded_box", "material": 1, "position": [0, 0.405, 0], "rotation": [0, 0, 0], "size": [1.6, 0.09, 0.52] }
  ]
}
```

- 도형은 `box`, `rounded_box`, `sphere`, `cylinder` 중 하나입니다. 부품의 position은 중심점이며 크기의 단위는 미터입니다. 회전은 도 단위입니다.
- 재질 번호는 0부터 시작하며 RGB 값은 0\~255, 선택 항목인 emission은 0\~8입니다.
- 편집용 `.vrc3d.json`에는 modelName이 name으로 저장되고 씬 배치 정보는 빠집니다. 부품·재질 식별자는 영문, 숫자, 하이픈, 밑줄로 만드세요. 씬 오브젝트의 이름에는 한글을 쓸 수 있습니다.
- Unity에서 문서를 다시 열고 저장한 뒤 **Unity 모델 생성 · 갱신**을 누르면 같은 경로의 `.vrcmesh`가 갱신됩니다. 기존 `.olhmesh`는 사본의 확장자를 `.vrcmesh`로 바꿔 가져올 수 있습니다. 기존 프로젝트 전용 셰이더와 배치 코드는 포함되지 않습니다.
- 생성된 메시는 시각 모델입니다. 좌석이나 버튼은 `world_interaction`으로 연결하세요. 바닥이나 벽에는 이동을 막을 콜라이더를 별도로 붙이세요.

## 단축키

| 입력 | 기능 |
| --- | --- |
| 1~4 | 상자, 둥근 상자, 원기둥, 구 추가 |
| Tab, Shift+Tab, Del | 다음·이전 부품 선택, 삭제 |
| G, R, S | 이동, 회전, 크기 조절 |
| 방향키, PgUp, PgDn | X·Z 및 Y 조정. Shift로 간격 확대 |
| M | 재질 변경 |
| 드래그, 휠, F1~F6 | 회전, 확대, 고정 시점 |
| Ctrl+S, Ctrl+E | JSON 저장, OBJ·MTL 내보내기 |

## CLI

```powershell
vrc-3d.exe new prop.vrc3d.json
vrc-3d.exe edit prop.vrc3d.json
vrc-3d.exe view prop.vrc3d.json
vrc-3d.exe preview prop.vrc3d.json prop.png
vrc-3d.exe export prop.vrc3d.json prop.vrcmesh
vrc-3d.exe export prop.vrc3d.json prop.obj
```
