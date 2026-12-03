# DK Ez Logo Maker

Windows 10/11 x64용 로고 편집기입니다. 한 캔버스에서 출력 규격을 정하고 로고와 두 줄 문구를 배치한 뒤 PNG로 내보낼 수 있습니다.

[Windows 설치 파일 받기](https://github.com/danhk0612/DK-Ez-Logo-Maker/releases/latest/download/DK-Ez-Logo-Maker-win-x64.msi)

## 사용 방법

1. 로고를 창에 놓거나 이미지 그룹에서 불러오기 또는 붙여넣기를 선택합니다.
2. 캔버스에서 140×60, 200×60 또는 직접 입력한 규격과 여백을 지정합니다. 원본 이미지의 배경 제거와 캔버스 배경색을 각각 조절할 수 있습니다.
3. 글자 그룹에서 한 줄 또는 두 줄을 입력합니다. 배치 그룹에서 정렬하거나 캔버스에서 직접 옮깁니다. 점선 선택 테두리와 조절 핸들은 편집 화면에만 표시됩니다.
4. PNG 내보내기(Ctrl+E)에서 배율을 선택합니다. 나중에 편집할 작업은 프로젝트 저장(Ctrl+S)으로 보관합니다.

## 프로젝트와 공유 프리셋

- `.logoproject`에는 원본 이미지, 실제 문구, 배치와 출력 배율이 포함됩니다.
- 프리셋 메뉴에서 현재 설정을 `.logopreset.json`으로 내보내고 다른 PC에서 가져올 수 있습니다. 고정 로고 포함 여부를 선택할 수 있습니다. 프리셋은 입력한 문구를 유지합니다.
- 개인 설정과 프리셋 보관함은 `%LOCALAPPDATA%\DK Ez Logo Maker\2`에 저장됩니다.

## 설치와 업데이트

MSI는 현재 사용자용으로 앱과 .NET 런타임을 설치합니다. 버전 2.0부터 실행 시 공식 GitHub Releases를 확인합니다. 업데이트 설치를 누르면 앱이 설치 파일을 받아 공식 배포 키로 서명한 버전·파일명·SHA-256 정보를 검증합니다. 미저장 작업을 저장하고 설치하거나 설치를 미룰 수 있습니다. ‘이 버전 건너뛰기’는 다음 배포 버전에 영향을 주지 않습니다. 1.x 사용자는 위 MSI로 2.0을 설치할 수 있습니다.

## 빌드와 릴리스

Windows, .NET 10 SDK, PowerShell 7을 사용합니다. 로컬 실행은 `dotnet run --project DK.EzLogoMaker.csproj`입니다. MSI 작성에는 WiX CLI 5.0.2가 필요합니다.

```powershell
dotnet tool install --global wix --version 5.0.2
./Build-Release.ps1
```

공식 릴리스는 배포자 계정에서 `./Build-Release.ps1 -SignUpdate`로 생성합니다. 개인 키는 해당 Windows 사용자 CNG 키 저장소의 `DK-Ez-Logo-Maker.Release.v2`에 있습니다. 공개 키는 앱에 포함됩니다. 키를 보유한 환경을 배포용으로 보존해야 합니다. 서명은 앱 내부의 업데이트 검증에 사용됩니다. 결과 폴더 `publish/<버전>`의 MSI, `update.json`, `update.sig`를 버전과 일치하는 `v<버전>` 정식 릴리스에 함께 게시합니다.

[MIT 라이선스](LICENSE)
