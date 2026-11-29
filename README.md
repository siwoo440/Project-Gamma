<!-- Project Gamma 저장소 소개 -->
---
# Project Gamma

프로젝트 감마는 가상의 주식 시장에서 뉴스와 시세를 읽고, 제한된 시간 안에 자금을 운용해 채무를 갚는 Windows용 싱글플레이 시뮬레이션 게임입니다.

현재는 3일차 프로토타입입니다. 모의 시장의 가격 변동을 관찰하고 종목별 차트를 비교할 수 있습니다.

---
## 게임 화면

![Project Gamma 프로토타입의 종목 목록과 동보에너지 10분봉 차트](docs/screenshots/market-dashboard.png)

Unity 프로토타입 장면에서 촬영한 투자 화면입니다.

---
## 현재 기능

| 기능 | 설명 |
| --- | --- |
| 모의 시장 | 동보에너지(DBEN), 가온리츠(GAON), 넥시스게임즈(NXGM)의 시세가 실시간 2초마다 갱신됩니다. 게임 시간은 한 번에 10분씩 흐르고 거래 시간은 09:00–15:30입니다. |
| 10분봉 차트 | 선택한 종목의 장중 캔들, 현재가, 최근 봉의 시가·고가·저가·종가를 보여줍니다. 고가와 저가는 해당 구간의 관측 가격을 반영합니다. |
| 종목 선택 | 왼쪽 목록에서 종목을 클릭하거나 키보드의 숫자 `1`–`3`을 눌러 차트를 전환합니다. 다른 종목을 보고 있는 동안에도 각 종목의 이력이 쌓입니다. |

---
## 실행 방법

1. Unity Hub에서 Unity `6000.3.21f1`과 Windows Build Support를 설치합니다.
2. 저장소를 복제한 뒤 Unity Hub에서 프로젝트 폴더를 엽니다.
3. `Assets/Scenes/Prototype.unity`를 열고 Play를 누릅니다.

Windows 실행 파일은 Unity의 `Project Gamma > Windows 개발 빌드` 메뉴로 생성합니다. 출력 위치는 `Builds/Windows/ProjectGamma.exe`입니다.

시장 로직은 .NET 10 SDK 환경에서 `dotnet run --project Tests/MarketEngine.Tests/MarketEngine.Tests.csproj --configuration Release`로 검증할 수 있습니다.

---
## 개발 계획

시장가 매수·매도, 뉴스의 시세 반영, 채무 상환, 플레이어 방을 순차적으로 개발합니다. 일차별 작업과 완료 기준은 기획서에 기록합니다. [일차별 개발 계획](https://docs.google.com/document/d/1c9o4LCjgKsvbeKf-nKNLps1Z7zcsbfQoEf2LajsvrcY/edit?tab=t.tslgno9yv5mo)
