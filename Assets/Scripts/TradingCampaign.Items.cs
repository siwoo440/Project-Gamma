using System; // 비용·날짜·행동 시간 검증
using System.Collections.Generic; // 확인한 뉴스의 원본 기록
using System.Linq; // 공개 기사 조회와 시장 방향 합산

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public readonly struct ItemResearchForecast // 한 종목의 제한된 기간 동안 유효한 리포트
    {
        public int FirstDay { get; } // 전망의 첫 거래일
        public int LastDay { get; } // 전망의 마지막 거래일
        public int Direction { get; } // 하락·중립·상승으로 해석하는 부호

        internal ItemResearchForecast(int firstDay, int lastDay, int direction) // 단서의 날짜 범위 저장
        {
            FirstDay = firstDay; // 첫 전망 날짜 저장
            LastDay = lastDay; // 마지막 전망 날짜 저장
            Direction = direction; // 현재 예정 정보가 시사하는 방향 저장
        }
    }

    public sealed partial class TradingCampaign // 구매·소모와 방 장비의 지속 효과
    {
        private const int InstalledEquipment = -1; // 배송이 끝나 영구 설치된 상태
        private const int GrocerySetDays = 7; // 식료품 세트 한 개의 식사 횟수
        private const int CoffeeTimeMinutes = 30; // 커피로 줄일 수 있는 최대 행동 시간
        private readonly int[] itemAmounts = new int[ItemCatalog.Items.Count]; // 소모품 재고와 장비 배송 상태
        private readonly HashSet<(string Id, int Day, int Tick)> checkedNews = new HashSet<(string Id, int Day, int Tick)>(); // 서비스를 이미 사용한 원본 기사
        private readonly Dictionary<int, ItemResearchForecast> researchForecasts = new Dictionary<int, ItemResearchForecast>(); // 종목별 유효한 리포트
        private long itemPurchasesDuringTrading; // 장 마감 전 구매한 물품 비용 합계
        private long deferredInterestNextMonth; // 아직 다음 달에 합산하지 않은 이월 이자

        public bool CoffeePrepared { get; private set; } // 다음 생활 행동에 적용할 당일 한 잔
        public bool CoffeeUsedToday { get; private set; } // 당일 장비의 준비 완료 여부
        public MarketNews? TomorrowPaperHeadline { get; private set; } // 경제지에서 확인한 다음 거래일 기사
        public int? TomorrowTvDirection { get; private set; } // TV 화면에서 열람한 예정 시장 방향
        public long CarriedDeferredInterest { get; private set; } // 당월 납부액에 포함된 이전 달 이자
        public bool InterestDeferredThisMonth => deferredInterestNextMonth > 0; // 당월 고지서가 정상 이월된 표시
        public bool CanUseMobileQuotes => !PlayActionsClosed && IsAwayFromRoom && HasEquipment(GameItem.Smartphone); // 장비를 설치한 외출의 시세 조회 조건
        public bool CancelsBlackout => HasEquipment(GameItem.BackupPower); // 정전 이벤트 적용 시 사용할 보호 상태
        public bool CanUseCoffee => !PlayActionsClosed && !IsAwayFromRoom && HasEquipment(GameItem.CoffeeMachine) && !CoffeeUsedToday; // 당일 한 번의 커피 준비 조건
        public bool CanWatchTelevision => !PlayActionsClosed && !IsAwayFromRoom && TradingDay < LastTradingDay && HasEquipment(GameItem.Television) && !TomorrowTvDirection.HasValue && GetRoomActionDuration(30) < MinutesUntilMidnight && (CurrentMinute < MarketEngine.OpeningMinute + MarketEngine.MinutesPerTick || CurrentMinute >= 18 * 60); // 09시 직후 또는 18시 이후의 시장 브리핑 시청 조건
        public bool CanUseInterestDeferral => CanUseBanking(BankingChannel.Bank) && InterestPaymentAvailable && CarriedDeferredInterest == 0L && ItemCount(GameItem.InterestDeferral) > 0 && TradingDay - DayOfMonth + 1 + TradingDaysPerMonth <= LastTradingDay; // 다음 달이 있으며 같은 이자를 다시 이월하지 않는 창구 신청 조건

        public int ItemCount(GameItem item) // 남은 소모품 수 또는 설치 장비 수 조회
        {
            var definition = ItemCatalog.Find(item); // 실제 카탈로그의 상품인지 확인
            if (definition == null) // 잘못된 상품 값 검사
            {
                return 0; // 존재하지 않는 물품의 재고 없음
            }
            if (item == GameItem.Groceries) // 식료품의 실제 재고는 이미 같은 캠페인에 있는지 확인
            {
                return GroceryDays; // 구매 세트 수 대신 실제 남은 식사 횟수 사용
            }
            var quantity = itemAmounts[(int)item]; // 수량 또는 배송일이 저장된 항목
            return definition.IsEquipment ? quantity == InstalledEquipment ? 1 : 0 : quantity; // 배송 예약을 설치된 장비로 계산하지 않는 수량
        }

        public bool HasEquipment(GameItem item) => ItemCatalog.Find(item)?.IsEquipment == true && itemAmounts[(int)item] == InstalledEquipment; // 당일 실제 설치 장비의 확인

        public int EquipmentDeliveryDay(GameItem item) => ItemCatalog.Find(item)?.IsEquipment == true ? Math.Max(0, itemAmounts[(int)item]) : 0; // 배송 대기 장비의 거래일 조회

        public int GetNetworkDelayTicks(int standardTicks) => HasEquipment(GameItem.HighSpecPc) ? Math.Max(0, Math.Min(1, standardTicks)) : Math.Max(0, standardTicks); // 인터넷 장애가 생겼을 때 장비로 줄인 지연 틱

        public bool CanBuyItem(GameItem item) // 위치·현금·장비의 중복 상태 확인
        {
            var definition = ItemCatalog.Find(item); // 실제 게임 상점의 판매 상품 확인
            if (definition == null || PlayActionsClosed || Account.Cash < definition.Price) // 비용을 감당할 수 있는 진행 중 게임인지 확인
            {
                return false; // 현금과 소유 상태 유지
            }
            var shop = CurrentOuting is OutingPlan outing && outing.Place.IsOpenAt(CurrentMinute) && !changingOuting // 영업 중인 매장에 실제로 도착한 상태 확인
                ? ItemCatalog.ForPlace(outing.Place.Id) : !IsAwayFromRoom && InternetBankingUnlocked ? ItemShop.Phone : ItemShop.None; // 방 휴대폰은 D등급 이후의 서비스 구매만 표시
            if ((definition.Shops & shop) == 0) // 이 물품을 파는 매장 또는 휴대폰 확인
            {
                return false; // 다른 장소에서 구매 거절
            }
            if (definition.IsEquipment) // 배송 및 캠페인 소유로 관리하는 장비 확인
            {
                return itemAmounts[(int)item] == 0 && TradingDay < LastTradingDay; // 배송과 설치를 중복하지 않고 수령 가능 날짜 확인
            }
            return item == GameItem.Groceries ? GroceryDays <= int.MaxValue - GrocerySetDays : itemAmounts[(int)item] < int.MaxValue; // 넘침 없는 추가 재고 확인
        }

        public bool TryBuyItem(GameItem item) // 검증·현금 차감·물품 지급을 한 번의 전이로 처리
        {
            if (Engine.IsUpdating || !CanBuyItem(item)) // 진행 중 재진입과 구매 가능 여부 재검증
            {
                return false; // 확인 전 현금과 재고를 바꾸지 않는 거래 거절
            }
            var definition = ItemCatalog.Find(item); // 소비하거나 배송할 상품 정보
            if (!Account.TryDebit(definition.Price)) // 확정 직전 실제 계좌의 가격 차감 확인
            {
                return false; // 결제를 못한 경우 지급 중단
            }
            if (item == GameItem.Groceries) // 식사 행동과 공유하는 7일분 소모품인지 확인
            {
                GroceryDays += GrocerySetDays; // 추가 알림 없이 같은 상태 전이로 냉장고 채우기
            }
            else // 장비와 일반 소모품의 공통 기록 배열 사용
            {
                itemAmounts[(int)item] = definition.IsEquipment ? TradingDay + 1 : itemAmounts[(int)item] + 1; // 배송일 예약 또는 재고 한 개 증가
            }
            RecordItemPurchase(definition.Price); // 시세 손익과 일반 구매 비용 분리
            Changed?.Invoke(); // 완성된 결제와 지급 상태 한번 갱신
            return true; // 현금 반영 후 구매 성공 전달
        }

        private void RecordItemPurchase(long price) // 지출을 장중 및 폐장 후 같은 거래일 정산에 기록
        {
            if (LastSettlement.Day != TradingDay) // 미정산 거래일의 구매인지 확인
            {
                itemPurchasesDuringTrading += price; // 장 마감에서 분리할 구매비 누적
                return; // 이전 거래일의 정산은 유지
            }
            var settled = LastSettlement; // 이미 마감한 오늘의 이자와 생활비 및 원금
            previousClosingValue = Account.TotalValue; // 실결제 후 새 총평가액과 다음 거래일 기준
            LastSettlement = new DailySettlement(TradingDay, settled.MarketChange, settled.LivingCostPaid, settled.InterestPaid, previousClosingValue, settled.ForcedSaleLoss, settled.PrincipalPaid, settled.ItemPurchases + price, settled.RescueGrant); // 다른 항목을 보존한 당일 구매 비용 추가
        }

        private void BeginItemDay() // 배송을 확정하고 새 날짜의 효과 초기화
        {
            CoffeePrepared = false; // 전일에 준비한 행동 할인 제거
            CoffeeUsedToday = false; // 새 거래일의 커피 사용 가능
            TomorrowPaperHeadline = null; // 전날 확인한 다음 거래일 기사의 선공개 종료
            TomorrowTvDirection = null; // 새 거래일에 다시 볼 수 있는 TV 브리핑
            foreach (var item in ItemCatalog.Items) // 구매한 영구 장비의 배송일 확인
            {
                if (item.IsEquipment && itemAmounts[(int)item.Id] == TradingDay) // 해당 거래일 도착하는 장비 확인
                {
                    itemAmounts[(int)item.Id] = InstalledEquipment; // 다음 배송을 막는 영구 설치 상태
                }
            }
        }

        private void RollDeferredInterestForward() // 월초 고지 전에 이전 달의 이월 이자를 합산
        {
            CarriedDeferredInterest = deferredInterestNextMonth; // 이번 달에 합산하여 납부할 금액
            deferredInterestNextMonth = 0L; // 새 거래월의 이월 신청 상태 초기화
        }

        public bool TryUseInterestDeferral() // 은행에서 신청서를 소모하고 현재 이자를 다음 달로 이월
        {
            if (Engine.IsUpdating || !CanUseInterestDeferral) // 창구와 같은 달의 고지서의 현재 사용 조건 확인
            {
                return false; // 이자와 재고를 유지하는 실패
            }
            deferredInterestNextMonth = MonthlyInterest; // 납부하지 않은 이번 고지 금액 고정
            itemAmounts[(int)GameItem.InterestDeferral]--; // 등록된 이월 한 건에 신청서 한 장 소모
            Changed?.Invoke(); // 창구와 일정 화면의 이월 상태 갱신
            return true; // 연체 없이 다음 달로 이월 완료
        }

        public bool TryUseEconomicPaper() // 구입한 경제지의 실제 다음 거래일 기사 1건 열람
        {
            if (Engine.IsUpdating || PlayActionsClosed || IsAwayFromRoom || TradingDay >= LastTradingDay || TomorrowPaperHeadline.HasValue || ItemCount(GameItem.EconomicPaper) == 0) // 한 날짜의 반복 열람과 자격 없는 사용 확인
            {
                return false; // 기존 기사와 경제지 부수 유지
            }
            var scheduled = Engine.PeekNewsSchedule(TradingDay + 1); // 다음 개장에 쓰는 동일한 뉴스 일정 조회
            if (scheduled.Count == 0) // 제공할 예정 기사가 없는 거래일 확인
            {
                return false; // 효과 없이 소모하지 않는 경제지
            }
            TomorrowPaperHeadline = scheduled[0]; // 정상 발행 시각을 바꾸지 않고 첫 기사 사전 열람
            itemAmounts[(int)GameItem.EconomicPaper]--; // 미리 공개한 기사에 경제지 한 부 사용
            Changed?.Invoke(); // 인벤토리와 달력에 확인한 정보 표시
            return true; // 예정 기사 확인 완료
        }

        public ItemResearchForecast? ResearchForecast(int stockIndex) => researchForecasts.TryGetValue(stockIndex, out var forecast) && forecast.LastDay >= TradingDay ? forecast : (ItemResearchForecast?)null; // 현재 유효한 종목의 리포트만 조회

        public bool TryUseResearchReport(int stockIndex) // 향후 5거래일의 예정 정보로 종목 방향 확인
        {
            if (Engine.IsUpdating || PlayActionsClosed || IsAwayFromRoom || !Account.IsStockUnlocked(stockIndex) || TradingDay >= LastTradingDay || ItemCount(GameItem.ResearchReport) == 0 || ResearchForecast(stockIndex).HasValue) // 동일 종목 유효 보고서와 현재 소모품 검사
            {
                return false; // 기존 전망을 덮거나 리포트를 중복 소모하지 않음
            }
            var ticker = Engine.Quotes[stockIndex].Ticker; // 조회할 유효한 종목 코드
            var end = Math.Min(LastTradingDay, TradingDay + 5); // 남은 캠페인 범위에서 최대 다섯 거래일 설정
            var signal = 0; // 아직 공개되지 않은 각 기사 방향의 합계
            for (var day = TradingDay + 1; day <= end; day++) // 내일부터 전망 종료일까지 순회
            {
                signal += Engine.PeekNewsSchedule(day).Where(item => item.Affects(ticker)).Sum(item => item.ReportedDirection); // 해당 종목을 가리키는 원본 기사의 방향 집계
            }
            researchForecasts[stockIndex] = new ItemResearchForecast(TradingDay + 1, end, Math.Sign(signal)); // 실제 수익이 아닌 예정 정보의 방향 표시
            itemAmounts[(int)GameItem.ResearchReport]--; // 유효한 전망 하나에 리포트 한 부 사용
            Changed?.Invoke(); // 계좌와 해당 종목 전망 갱신
            return true; // 종목 전망 확인 완료
        }

        public bool IsNewsChecked(MarketNews item) => checkedNews.Contains((item.Id, item.TradingDay, item.PublishedTick)); // 동일한 공개 원본의 확인 기록 조회

        public bool TryVerifyNews(MarketNews item) // 공개 기사 한 건의 원본 진위만 즉시 확인
        {
            if (Engine.IsUpdating || PlayActionsClosed || IsAwayFromRoom || !InternetBankingUnlocked || item.Id == null || IsNewsChecked(item) || ItemCount(GameItem.FactCheck) == 0 || !Engine.NewsHistory.Contains(item)) // 진짜 발행 원본과 확인권 재고를 검사
            {
                return false; // 원본이 아닌 요청이나 중복 확인의 재고 소모 없음
            }
            checkedNews.Add((item.Id, item.TradingDay, item.PublishedTick)); // 기사 ID와 실제 발행 시간으로 확인 저장
            itemAmounts[(int)GameItem.FactCheck]--; // 새로 확인한 기사 한 건에 확인권 한 개 사용
            Changed?.Invoke(); // 공개 목록은 유지하고 상세 창의 진위 배지만 갱신
            return true; // 확인 서비스 사용 완료
        }

        public bool TryUseCoffee() // 하루 한 번 다음 생활 행동의 단축 예약
        {
            if (Engine.IsUpdating || !CanUseCoffee) // 당일 한 번의 설치 장비 조작 조건 확인
            {
                return false; // 소비와 혜택 중복 방지
            }
            CoffeePrepared = true; // 다음 소요 시간 행동의 한 번만 적용
            CoffeeUsedToday = true; // 오늘 다시 커피를 만들 수 없는 상태
            Changed?.Invoke(); // 남은 생활 혜택 UI에 반영
            return true; // 오늘 커피 한 잔 준비 완료
        }

        public int GetRoomActionDuration(int minutes) => CoffeePrepared ? Math.Max(0, minutes - CoffeeTimeMinutes) : minutes; // 가장 가까운 생활 행동에만 적용한 소요 시간

        public bool TryAdvanceRoomAction(int minutes) // 유효한 방 행동의 시간과 커피 효과 처리
        {
            if (Engine.IsUpdating || PlayActionsClosed || IsAwayFromRoom || minutes <= 0) // 외출이나 종료의 방 행동 요청 차단
            {
                return false; // 잘못된 상태에서 시간과 커피 보존
            }
            var adjusted = GetRoomActionDuration(minutes); // 한 번 적용한 실제 게임 시간
            CoffeePrepared = false; // 소비한 할인은 다른 행동에 전달하지 않음
            if (adjusted > 0) // 실제 시간 경과가 남은 행동 확인
            {
                return AdvanceMinutes(adjusted); // 장중과 저녁의 공통 시계 사용
            }
            Changed?.Invoke(); // 0분으로 줄어도 행동 결과와 남은 혜택 갱신
            return true; // 시간 차감 없이 진행한 정상 행동
        }

        public bool TryWatchTelevision() // 설치된 TV로 다음 거래일의 시장 단서를 조회
        {
            if (Engine.IsUpdating || !CanWatchTelevision) // 브리핑 시간과 장비 상태 검사
            {
                return false; // 기존 시계와 시청 결과 유지
            }
            var signal = Engine.PeekNewsSchedule(TradingDay + 1).Sum(item => item.ReportedDirection); // 내일 예정 정보의 전반적인 방향 합계
            TomorrowTvDirection = Math.Sign(signal); // 확인된 예정 기사의 방향만 세 구간으로 분류
            return TryAdvanceRoomAction(30); // 브리핑 시청 시간과 커피 혜택 반영
        }

        public bool TrySellOnMobile(int stockIndex, int quantity, bool confirmed, out MarketOrderPreview result) // 외출에서 매수 경로 없는 시장가 매도
        {
            result = default; // 장비 확인 전의 빈 매도 결과
            if (Engine.IsUpdating || !CanUseMobileQuotes || !Engine.IsOpen) // 외출 장비와 현재 주문 가능 시점 확인
            {
                return false; // 시장과 보유 주식 유지
            }
            result = Account.ExecuteMarketOrder(OrderSide.Sell, stockIndex, quantity, confirmed); // 원래 계좌의 수량과 확인 조건 적용
            if (result.Error != MarketOrderError.None) // 확인을 요구하거나 수량이 잘못된 상태
            {
                return false; // 기존 계좌 원장을 유지한 거절 전달
            }
            Changed?.Invoke(); // 매도 체결과 자산 및 시세 표시 동시 갱신
            return true; // 원래 계좌에 기록된 판매 결과
        }
    }
}
