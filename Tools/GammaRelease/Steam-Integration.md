---
# 50일차 한영 검증과 Steam 연동 상태

배포용 한영 문자열 1,331쌍에 뉴스 258건, 확인 기사 60건, 시장 이벤트 96건의 제목과 본문을 넣었다. 설정에서 언어를 바꾸면 배포 문구가 갱신되고 다음 실행에도 설정을 유지한다. Unity의 실제 장면에서 영어 전환, 150% 글자로 뉴스 본문 스크롤, 영어 파산 에필로그 진입을 확인했다. 데이터에 연결되지 않은 동적 안내는 한국어로 표시된다. [배포 언어표](../../Assets/StreamingAssets/Data/localization.csv)

---
## Steamworks 검증 기록

| 항목 | 로컬에서 확인한 근거 | Steam 검증 상태 |
| --- | --- | --- |
| Cloud | 데모와 본편의 저장 폴더를 분리했다. 본편에서 데모 21일 마감을 읽고 같은 진행을 유지하는 회귀 테스트가 통과했다. | App ID와 권한 확인이 필요하다. 실제 두 설치 환경의 업로드·다운로드·충돌 검증은 대기 중이다. |
| 도전과제 | 게임 기획에 맞춘 목표 35개와 Steam API 키를 원본에 기록했다. | Steamworks 등록, 아이콘, 한영 설명, 실제 계정의 획득을 검증해야 한다. |
| 랭킹 | 캠페인에서 결산 소요일·최종 순자산·거래 횟수를 기록한다. | Steam 리더보드 구성, 제출·조회·갱신·동률·오프라인 복구의 실증은 대기 중이다. |

[도전과제 원본](../GammaContent/Source/achievements.csv) · [Windows 데모 검증](Windows-Demo.md) · [Steam Cloud](https://partner.steamgames.com/doc/features/cloud) · [Steam 도전과제](https://partner.steamgames.com/doc/features/achievements) · [Steam 리더보드](https://partner.steamgames.com/doc/features/leaderboards)
