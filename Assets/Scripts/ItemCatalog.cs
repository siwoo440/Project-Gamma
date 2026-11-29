using System; // 고정 상품 목록 읽기 전용화
using System.Collections.Generic; // 판매 상품 목록 형식

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum GameItem // 캠페인 중 구매할 수 있는 아이템
    {
        EconomicPaper, // 다음 거래일 기사 사전 열람
        ResearchReport, // 종목 추세 확인
        FactCheck, // 공개 뉴스의 진위 확인
        Groceries, // 냉장고의 식사 재료
        InterestDeferral, // 다음 달로 미루는 이자 신청서
        DualMonitor, // 두 종목 차트 장비
        HighSpecPc, // 차트 보조지표와 장애 대응 장비
        Smartphone, // 외출 중 시세 확인과 매도 장비
        Television, // 시장 브리핑 장비
        CoffeeMachine, // 하루 한 번 행동 시간 절약 장비
        BackupPower // 정전 대응 장비
    }

    [Flags] // 여러 장소에서 판매하는 상품 구분
    internal enum ItemShop // 물품 구입이 가능한 장소와 화면
    {
        None = 0, // 구매처가 아닌 위치
        Bank = 1, // 외출 은행 창구
        ConvenienceStore = 2, // 외출 편의점
        Bookstore = 4, // 외출 서점
        ElectronicsStore = 8, // 외출 전자상가
        Phone = 16 // 방 휴대폰에서 열리는 정보 서비스
    }

    public sealed class ItemDefinition // 기획서의 고정 상품 정보
    {
        public GameItem Id { get; } // 재고와 효과를 연결하는 상품 ID
        public string Name { get; } // 판매 화면에 표시할 이름
        public long Price { get; } // 실제 계좌에서 결제하는 원화 가격
        public string Effect { get; } // 상품의 확인 가능한 효과 설명
        public bool IsEquipment { get; } // 배송 이후 캠페인에 계속 남는 장비 여부
        internal ItemShop Shops { get; } // 방문 또는 휴대폰의 판매 목록

        internal ItemDefinition(GameItem id, string name, long price, string effect, ItemShop shops, bool isEquipment = false) // 상품 가격·효과·판매처 구성
        {
            Id = id; // 캠페인과 연결할 물품 ID
            Name = name; // 화면의 상품 이름
            Price = price; // 한 번에 결제할 가격
            Effect = effect; // 구매하기 전에 표시할 효과
            Shops = shops; // 구매할 수 있는 장소 플래그
            IsEquipment = isEquipment; // 장비의 배송 여부
        }
    }

    public static class ItemCatalog // 소모품과 장비의 공통 원본 목록
    {
        public static IReadOnlyList<ItemDefinition> Items { get; } = Array.AsReadOnly(new[] // 기획서의 아이템 가격과 구매처
        {
            new ItemDefinition(GameItem.EconomicPaper, "경제지", 150000L, "다음 거래일 예정 기사 1건", ItemShop.ConvenienceStore | ItemShop.Bookstore), // 편의점과 서점에서 파는 경제지
            new ItemDefinition(GameItem.ResearchReport, "리서치 리포트", 300000L, "종목의 향후 5거래일 추세 단서", ItemShop.Bookstore), // 서점의 종목 전망
            new ItemDefinition(GameItem.FactCheck, "정보 확인 서비스", 400000L, "공개 기사 1건 진위 확인", ItemShop.Phone), // D등급 휴대폰 구매
            new ItemDefinition(GameItem.Groceries, "식료품 세트", 100000L, "식사 7회분 · 하루 생활비 ₩5,000 절감", ItemShop.ConvenienceStore), // 냉장고의 하루 식사 재고
            new ItemDefinition(GameItem.InterestDeferral, "상환 유예 신청서", 500000L, "이번 이자 1회를 다음 달로 이월", ItemShop.Bank), // 은행 창구의 연체 없는 이월
            new ItemDefinition(GameItem.DualMonitor, "듀얼 모니터", 2000000L, "두 번째 종목 차트", ItemShop.ElectronicsStore, true), // 동시에 보이는 장중 차트 장비
            new ItemDefinition(GameItem.HighSpecPc, "고성능 PC", 5000000L, "이동평균 보조지표 · 인터넷 장애 완화", ItemShop.ElectronicsStore, true), // 차트와 장애 대응 장비
            new ItemDefinition(GameItem.Smartphone, "스마트폰 업그레이드", 1500000L, "외출 중 시세 확인 및 매도", ItemShop.ElectronicsStore, true), // 외출 화면의 매도 장비
            new ItemDefinition(GameItem.Television, "TV", 800000L, "다음 거래일 시장 브리핑", ItemShop.ElectronicsStore, true), // 방에서 시청하는 시장 정보
            new ItemDefinition(GameItem.CoffeeMachine, "커피 머신", 600000L, "하루 한 번 다음 생활 행동을 최대 30분 단축", ItemShop.ElectronicsStore, true), // 당일 한 행동에만 적용하는 시간 혜택
            new ItemDefinition(GameItem.BackupPower, "무정전 전원장치", 3000000L, "정전 대응", ItemShop.ElectronicsStore, true) // 향후 정전에 적용할 방 장비
        });

        public static ItemDefinition Find(GameItem id) // 잘못된 물품 값에서 안전하게 조회
        {
            var index = (int)id; // 열거 값과 카탈로그의 공통 위치
            return index >= 0 && index < Items.Count ? Items[index] : null; // 존재하지 않는 상품은 구매 목록에서 제외
        }

        internal static ItemShop ForPlace(OutingPlace place) => place switch // 외출 목적지에서 판매처 플래그 조회
        {
            OutingPlace.Bank => ItemShop.Bank, // 은행 방문 판매처
            OutingPlace.ConvenienceStore => ItemShop.ConvenienceStore, // 편의점 방문 판매처
            OutingPlace.Bookstore => ItemShop.Bookstore, // 서점 방문 판매처
            OutingPlace.ElectronicsStore => ItemShop.ElectronicsStore, // 전자상가 방문 판매처
            _ => ItemShop.None // 판매처가 아닌 값
        };
    }
}
