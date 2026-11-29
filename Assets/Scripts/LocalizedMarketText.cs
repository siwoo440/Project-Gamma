using UnityEngine.UI; // 일반 Canvas 텍스트와 같은 라벨형 API 사용

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    internal sealed class LocalizedMarketText : Text // 기존 한글 원문을 보관하고 현재 언어로 표시
    {
        private string source; // 언어 선택 전 화면 코드가 설정한 문자열
        private string sourceKey; // 소모품 이름처럼 뜻이 겹칠 때 쓸 명시 키
        private (string Name, object Value)[] sourceArguments; // 메뉴 숫자를 다시 번역할 때도 유지할 치환 값

        public override string text // 게임의 기존 라벨 갱신을 그대로 받는 텍스트 속성
        {
            get => base.text; // 현재 실제로 표시되는 문구 조회
            set // 창 설정 또는 데이터 갱신으로 원문이 변경되는 상태
            {
                source = value; // 반대 언어로 다시 바꿔도 사용할 작성 원문 보존
                RefreshLocale(); // 현재 언어의 새 표시값 렌더링
            }
        }

        internal void UseKey(string key, params (string Name, object Value)[] arguments) // 정확한 문구나 고정 치환값을 쓰는 원본 키 지정
        {
            sourceKey = key; // 선택된 항목의 실제 이름이나 설명 키
            sourceArguments = arguments; // 언어를 다시 선택할 때 사용할 같은 원본 숫자나 시각
            RefreshLocale(); // 현재 언어로 다시 그린 실제 텍스트 적용
        }

        internal void RefreshLocale() // 원래 언어로도 복원할 수 있는 텍스트 다시 표시
        {
            base.text = sourceKey == null ? MarketLocale.Literal(source) : sourceArguments.Length == 0 ? MarketLocale.Text(sourceKey, source) : MarketLocale.Format(sourceKey, source, sourceArguments); // 원문·고정 키·치환 키의 실제 표시값 선택
        }
    }
}
