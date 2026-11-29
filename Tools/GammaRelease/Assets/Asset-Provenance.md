---
# 에셋 출처와 Steam 공개 증빙

2026-11-29에 에셋 원장 113건을 대조했다. 방 스프라이트 53개, 방 프리팹 1개, 창 조작 PNG 3개, 엔딩 PNG 5개, 효과음 30개, 배경음 12곡, 결말 큐 5개, 운영체제 글꼴 후보 4건이다. 파일로 존재하는 항목은 SHA-256과 Unity 메타데이터를 기록했다. [에셋 원장](asset-provenance.csv) · [기획서 11.2-A](https://docs.google.com/document/d/1c9o4LCjgKsvbeKf-nKNLps1Z7zcsbfQoEf2LajsvrcY/edit?tab=t.pwi9eqmvdb66)

| 대상 | 대조 결과 | 출시 승인 전 남은 확인 |
| --- | --- | --- |
| 기존 방·창 PNG 56개 | 기존 Drive의 이름과 Git 반입·원근 수정 기록. 축소 확인에서 읽을 수 있는 브랜드나 로고 미발견 | 원본 제작 도구·일시·정확한 요청, 참고 자료의 사용권, 해당 서비스 계약, 원본 크기 검토 |
| 엔딩 PNG 5개 | 생성일과 내장 ImageGen의 정확한 요청, 원본 이름, 1920×1080 출력 및 Git 파일 해시 | 생성 계정에 적용되는 계약, 원본 약관 캡처와 최종 검수 |
| 음원 47개 | Codex로 작성한 파형·화음·리듬 등의 합성 스크립트로 로컬에서 제작. 외부 음원, 구매 샘플과 MIDI 원본 사용 기록 없음 | 출시 후보의 실제 재생 범위와 공개 문구 대조 |
| 글꼴 후보 4건 | 운영체제에서 Malgun Gothic, Apple SD Gothic Neo, Noto Sans CJK KR, Arial을 순서대로 조회. 글꼴 원본 파일 동봉 0개 | 출시 환경의 글꼴 표시와 추후 동봉되는 글꼴의 배포 권리 |

[기존 방 아트 Drive](https://drive.google.com/drive/folders/1M53ViEhGj_X5B1I6jalhWGRhF6LN82Br) · [새 엔딩의 생성 기록](Ending-Art-Prompts.md)

---
## 공식 자료 확인과 공개 초안

2026-11-29에 공개 약관에서 입력에 필요한 권리, 서비스별 출력물 권리 조건, Codex 결과에 적용될 수 있는 제3자 라이선스 안내를 확인했다. URL과 조항의 조회 기록은 HTML에 저장했다. 현 작업 환경에서 공개 페이지 원본 캡처와 기존 방·창 원본의 계약 근거는 확인이 필요하다. [약관 확인 기록](Official-Source-Records.html) · [OpenAI 이용약관](https://openai.com/ko-KR/policies/terms-of-use/) · [OpenAI 서비스 계약](https://openai.com/policies/services-agreement/) · [OpenAI 서비스별 약관](https://openai.com/policies/service-terms/)

Steam Content Survey 초안에는 출시 전에 생성한 엔딩 일러스트 5장과 공개될 텍스트·번역·음향 제작에 사용한 AI 도구의 범위를 기록한다. 47개 음원은 로컬 합성으로 게임에 포함한다. 게임은 실행 중 AI로 새 글, 이미지, 음원을 생성하지 않는다. 기존 아트의 세부 기록을 확보한 뒤 최종 배포본과 앞으로 게시할 문구를 비교해야 한다. Steam 등록과 심사는 대기 중이다. [Steamworks 콘텐츠 설문](https://partner.steamgames.com/doc/gettingstarted/contentsurvey?language=english)
