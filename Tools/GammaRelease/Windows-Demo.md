---
# Windows 데모 21거래일 검증

데모는 21거래일 15시 30분 정산까지 진행한다. 그 시점의 진행을 `DemoCampaignSaves/handoff.gamma`에 기록한다. 본편은 저장 메뉴에서 이 파일을 검증한 뒤 22거래일을 진행할 수 있다. 테스트에서 본편 인계 전후 데모 파일의 내용이 같았고, 마감 시 외출 상태도 복원됐다.

Unity 6000.3.21f1의 Windows x64 배포 빌드에서 데이터 파일 8개가 원본과 일치했다. 실제 ZIP을 새 폴더에 풀고 패키지의 파일 해시를 대조했다. 설치본을 격리 프로필에서 처음 실행해 `month-01.gamma`를 12.05초에 확인했다.

| 설치 증빙 | 값 |
| --- | --- |
| 데모 ZIP | `GammaDemo-day46-20261129-2059a489.zip` |
| ZIP SHA-256 | `472D09668463A144A1EF6E2DA7235D14D78948A3AEB8EAF99DF92D09651D9818` |
| 실행 파일 SHA-256 | `48EFAB523AA684C653BD1254A6962D3410127B5C02DC1310F6F16F4810666556` |
| Windows | `10.0.26300.0` |

---
## 다시 검증하기

Unity의 배치 진입점은 `ProjectGamma.Editor.ReleaseBuild.BuildWindowsDemo`와 `ProjectGamma.Editor.ReleaseBuild.BuildWindowsRelease`다. 배포 도구는 ZIP에 포함한 실행 파일과 데이터의 해시를 기록하고, `Test-FirstLaunch.ps1`은 그 설치본을 기존 사용자 저장과 분리해 실행한다. [배포 도구](gamma_release.py) · [신규 실행 검증](Test-FirstLaunch.ps1)
