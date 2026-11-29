using System; // 구매 확인과 시장 시간 표기
using UnityEngine; // 구매 화면과 원래 위치의 잠금 처리
using UnityEngine.EventSystems; // 닫힌 뒤 초점 복귀
using UnityEngine.InputSystem; // 물품 화면의 뒤로 가기 처리
using UnityEngine.UI; // 아이템 버튼과 표시 요소

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 외출 상점과 방 보유품의 공통 표시
    {
        private RectTransform itemOverlay; // 상점과 인벤토리의 입력 차단막
        private Button itemClose; // 이전 방 또는 방문 장소 복귀
        private Button itemSource; // 물품 화면을 열었던 버튼
        private Button itemShopEntry; // 방문 장소에서 판매 상품을 보는 버튼
        private Button itemPhoneEntry; // 휴대폰에서 정보 확인권을 사는 버튼
        private Button itemMobileEntry; // 외출 중 스마트폰의 시세 조회 진입
        private Text itemHeading; // 장소별 상점 또는 방 보유품 제목
        private Text itemMessage; // 상품 사용과 잔액 상태 안내
        private RectTransform itemCatalogRows; // 보유품과 판매 상품 목록
        private ItemShop displayedItemShop; // 현재 표시하는 판매처 또는 방 보유품 상태
        private bool displayingMobileMarket; // 스마트폰 시세 화면 표시 상태
        private RectTransform mobileStockRows; // 외출 중 조회하는 시세와 매도 정보
        private Button mobileConfirm; // 외출 중 한 번 더 확인하고 매도하는 버튼
        private int mobileSaleStock = -1; // 확인하기 전 선택된 매도 종목 번호
        private int mobileSaleQuantity; // 확인하기 전 선택된 매도 수량
        private Text[] mobileQuotes; // 종목별 최신 시세와 매도 가능 주식 수
        private Button[] mobileSales; // 종목별 매도 주문 확인 버튼
        private Button[] itemBuyButtons; // 상품별 구입 버튼
        private Button[] itemUseButtons; // 상품별 실제 사용 버튼
        private Text[] itemStatuses; // 상품별 수량과 배송 상태
        private RectTransform[] itemRows; // 장소에 따라 순서대로 배치할 상품 행

        private void BuildRoomItemEntry() // 방에서 보유품과 장비를 볼 수 있는 진입 버튼
        {
            Button entry = null; // 닫은 뒤 포커스를 되돌릴 방 진입점
            entry = OrderButton(roomContent, "Room inventory", "아이템·장비", 1220, 703, 195, 40, RoomPanelColor, () => OpenItemScreen(entry, ItemShop.None)); // 방의 보유 물품 보기
            roomFocusOrder.Add(entry); // 탭 이동으로 보유품 화면 진입 허용
        }

        private void BuildOutingShop(RectTransform visit) // 방문 장소의 상품 및 모바일 시세 진입점
        {
            itemShopEntry = OrderButton(visit, "Outing shop", "판매 물품", 30, 240, 188, 48, ActiveRow, OpenOutingShop); // 현재 머무는 장소의 상품 목록
            itemMobileEntry = OrderButton(visit, "Mobile market", "스마트폰 시세·매도", 30, 184, 236, 44, Row, OpenMobileMarket); // 스마트폰을 설치한 이후의 외출 중 조작
        }

        private void BuildRoomItemPhoneEntry(RectTransform card) // 방 휴대폰의 정보 서비스 구매 진입 버튼
        {
            itemPhoneEntry = OrderButton(card, "Phone fact-check shop", "정보 확인 서비스", 30, 284, 285, 39, Row, OpenPhoneItemShop); // D등급부터 정보 확인권 구매
            itemPhoneEntry.gameObject.SetActive(false); // 휴대폰 외 다른 오브젝트에서 숨김
        }

        private void BuildItemScreens() // 방문 화면 위에 물품·휴대폰 대화창 배치
        {
            var shade = Block(roomFrame, "Item overlay", 0, 0, 1440, 810, new Color32(10, 8, 8, 226)); // 방과 외출을 가리는 입력 차단막
            shade.raycastTarget = true; // 아래쪽 물품과 공간의 입력 방지
            itemOverlay = shade.rectTransform; // 물품 화면 전체 표시 상태
            var panel = Block(itemOverlay, "Item panel", 208, 77, 1024, 646, RoomPanelColor).rectTransform; // 상품명·상태·결제·사용 배치 기준
            itemHeading = Label(panel, "Item panel heading", "", 22, 14, 620, 49, 27, Foreground, bold: true); // 보유품과 상점 제목
            itemClose = OrderButton(panel, "Close item panel", "닫기", 852, 16, 150, 43, ActiveRow, CloseItemScreen); // 이전 방이나 방문 위치로 복귀
            itemCatalogRows = Block(panel, "Item rows", 22, 70, 980, 494, RoomPanelColor).rectTransform; // 현재 필요한 목록 행의 부모
            BuildItemRows(); // 기획서의 모든 물품과 실제 조작 버튼 구성
            BuildMobileRows(panel); // 스마트폰으로 시세 및 매도 대상 확인
            itemMessage = Label(panel, "Item notice", "", 22, 579, 756, 52, 17, RoomAmber); // 구매 결과와 소모 여부 표시
            itemOverlay.gameObject.SetActive(false); // 버튼으로 물품 또는 시세를 열기 전 숨김
        }

        private void BuildItemRows() // 상품 11종의 가격과 조작 버튼 생성
        {
            var count = ItemCatalog.Items.Count; // 상점 전체 물품 수
            itemRows = new RectTransform[count]; // 화면에 표시할 물품 행
            itemStatuses = new Text[count]; // 재고와 예정일 정보
            itemBuyButtons = new Button[count]; // 결제 가능한 상품 버튼
            itemUseButtons = new Button[count]; // 사용 가능한 물품 버튼
            foreach (var item in ItemCatalog.Items) // 상품 ID 순서로 실제 매장 목록 구성
            {
                var index = (int)item.Id; // 카탈로그와 행 번호의 공통 위치
                var row = Block(itemCatalogRows, item.Name + " item row", 0, index * 44, 980, 42, Row).rectTransform; // 한 상품의 판독 가능한 정보 영역
                itemRows[index] = row; // 판매처에 따라 표시 위치를 움직일 행 저장
                BindLocaleKey(Label(row, "Item name", item.Name, 12, 0, 196, 42, 17, Foreground, bold: true), ItemLocaleKey(item.Id, "title")); // 소모품과 장비의 고유 이름 키
                BindLocaleKey(Label(row, "Item effect", item.Effect, 214, 0, 356, 42, 15, Muted), ItemLocaleKey(item.Id, "body")); // 사용 전에 확인할 실제 판매 효과 키
                itemStatuses[index] = Label(row, "Item status", "", 573, 0, 176, 42, 16, Foreground); // 실제 재고 또는 배송 상태 표시
                itemBuyButtons[index] = OrderButton(row, "Buy item", Won(item.Price), 746, 4, 112, 34, ActiveRow, () => BuyItem(item.Id)); // 표시 가격으로 상품 하나 구매
                itemUseButtons[index] = OrderButton(row, "Use item", "사용", 866, 4, 103, 34, ActiveRow, () => UseItem(item.Id)); // 상품 유형에 맞는 효과 사용
            }
        }

        private void OpenOutingShop() // 실제로 도착한 장소에서 상품 목록 열기
        {
            if (campaign.CurrentOuting is OutingPlan outing) // 출발 전이나 방에 돌아온 뒤의 구매 화면 제한
            {
                OpenItemScreen(itemShopEntry, ItemCatalog.ForPlace(outing.Place.Id)); // 장소별 판매 물품 열기
            }
        }

        private void OpenPhoneItemShop() // 방 휴대폰에서 정보 서비스만 표시
        {
            var source = roomPanelSource; // 휴대폰을 선택한 방 오브젝트 보관
            CloseRoomPanel(); // 기존 휴대폰 알림을 닫은 뒤 구매 모달 진입
            OpenItemScreen(source, ItemShop.Phone); // 전화로 주문하는 아이템 목록 표시
        }

        private void OpenItemScreen(Button source, ItemShop shop) // 현재 위치와 판매처의 공통 물품 화면 열기
        {
            itemSource = source; // 모달 닫은 뒤 원래 열기 버튼으로 복귀
            displayedItemShop = shop; // 장소 조건에 맞는 상품 필터
            roomHoveredObject = null; // 모달에 가려진 방 소품 안내 제거
            roomControlsInput.interactable = false; // 열린 화면 밖의 방 조작 잠금
            roomControlsInput.blocksRaycasts = false; // 화면 아래 방의 마우스 클릭 차단
            if (outingsOverlay.gameObject.activeSelf) // 외출 패널 위로 상점이나 모바일을 열었는지 확인
            {
                outingControlsInput.interactable = false; // 모달 뒤에 있는 귀가나 금융 버튼 차단
            }
            itemOverlay.SetAsLastSibling(); // 방과 장소의 입력 영역보다 앞에 배치
            itemOverlay.gameObject.SetActive(true); // 화면과 입력 차단막 표시
            itemMessage.text = ""; // 이전 방문의 결과 문구를 지운 새 화면
            RefreshItemScreen(); // 현재 매장과 실제 소유품의 상태 표시
            EventSystem.current?.SetSelectedGameObject(itemClose.gameObject); // 닫기를 시작 위치로 지정
        }

        private void CloseItemScreen() // 물품 화면 이후 방문 또는 방으로 이동
        {
            itemOverlay.gameObject.SetActive(false); // 물품 구매와 사용 패널 숨김
            displayingMobileMarket = false; // 다음 진입은 보유품이나 판매 화면으로 시작
            mobileSaleStock = -1; // 이전 모바일 매도의 입력 의도 제거
            outingControlsInput.interactable = true; // 외출 패널의 일반 조작 복구
            var roomReady = !outingsOverlay.gameObject.activeSelf && !roomPanel.gameObject.activeSelf; // 외출이나 방 모달이 여전히 있는지 확인
            roomControlsInput.interactable = roomReady; // 현재 보이는 방 버튼만 복구
            roomControlsInput.blocksRaycasts = roomReady; // 방 화면에서 마우스 조작 복구
            var focus = itemSource != null && itemSource.gameObject.activeInHierarchy ? itemSource : roomMonitor; // 열린 위치가 사라지면 기본 모니터 선택
            EventSystem.current?.SetSelectedGameObject(focus?.gameObject); // 모달을 열었던 장소로 포커스 복귀
            itemSource = null; // 다음 열기의 이전 포커스 참조 해제
        }

        private bool TryHandleItemInput() // 구매와 모바일 화면에 열린 Esc 처리
        {
            if (itemOverlay == null || !itemOverlay.gameObject.activeSelf) // 물품 화면 없이 방에 있는 상태 확인
            {
                return false; // 기존 방 화면이나 외출 패널이 키 입력 유지
            }
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) // 창 닫기 단축키 확인
            {
                CloseItemScreen(); // 상점에서 방문 장소로 복귀
            }
            return true; // 뒤 화면으로 같은 키 전달 차단
        }

        private void RefreshOutingShop() // 방문 위치와 배치 장비의 메뉴 갱신
        {
            itemShopEntry.interactable = campaign.CurrentOuting is OutingPlan outing && outing.Place.IsOpenAt((int)campaign.TimeOfDay.TotalMinutes); // 방문한 장소가 현재 영업 중인지 확인
            itemMobileEntry.gameObject.SetActive(campaign.CanUseMobileQuotes); // 스마트폰이 실제 설치된 외출에만 메뉴 표시
        }

        private void RefreshItemScreen() // 결제와 소비를 실제 계좌에서 다시 읽기
        {
            if (itemOverlay == null || !itemOverlay.gameObject.activeSelf) // 화면이 닫힌 상태 확인
            {
                return; // 필요 없는 물품 표시 계산 생략
            }
            if (campaign.IsComplete && itemSource != null && itemSource.transform.IsChildOf(outingsOverlay)) // 캠페인 종료로 외출 화면이 닫힌 상태 확인
            {
                CloseItemScreen(); // 후속 화면으로 이동할 수 있도록 상점을 닫기
                return; // 사라진 외출 화면의 가격과 시세 갱신 중단
            }
            itemCatalogRows.gameObject.SetActive(!displayingMobileMarket); // 시세와 일반 상품 중 하나만 표시
            mobileStockRows.gameObject.SetActive(displayingMobileMarket); // 모바일 시세 탭의 화면 표시
            mobileConfirm.gameObject.SetActive(displayingMobileMarket && mobileSaleStock >= 0 && engine.IsOpen); // 지금 가능한 매도 확인 버튼 표시
            if (displayingMobileMarket) // 실제 외출 모바일 화면의 갱신 여부 확인
            {
                RefreshMobileMarket(); // 장중 시세와 매도 가능 수량 표시
                return; // 목록 갱신을 현재 화면으로 제한
            }
            var inventory = displayedItemShop == ItemShop.None; // 현재 위치의 전체 보유품 여부
            itemHeading.text = inventory ? "아이템·장비" : $"판매 물품 · 현금 {Won(account.Cash)}"; // 현재 조작 가능한 화면 제목과 잔고
            var rowIndex = 0; // 상품과 실제 표시 순서의 분리
            foreach (var item in ItemCatalog.Items) // 소유와 판매 조건 재검사
            {
                var index = (int)item.Id; // 카탈로그 번호와 연동한 화면 항목
                var shown = inventory || (item.Shops & displayedItemShop) != 0; // 해당 위치에서 취급하는 상품만 표시
                itemRows[index].gameObject.SetActive(shown); // 현재 목록에 속한 물품의 표시 여부
                if (!shown) // 표시 대상이 아닌 상품 확인
                {
                    continue; // 숨겨진 행의 조작 갱신 생략
                }
                itemRows[index].anchoredPosition = new Vector2(0f, -44 * rowIndex++); // 상품을 빈 칸 없이 이어 배치
                itemStatuses[index].text = ItemStatusText(item); // 재고·배송·당일 사용 상태 표시
                itemBuyButtons[index].gameObject.SetActive(!inventory); // 판매 화면에서만 실제 결제 버튼 표시
                itemBuyButtons[index].interactable = campaign.CanBuyItem(item.Id); // 위치·일정·장비 중복·현금 검사 결과
                var canDisplay = inventory && (item.Id == GameItem.EconomicPaper || item.Id == GameItem.ResearchReport || item.Id == GameItem.Television || item.Id == GameItem.CoffeeMachine) || displayedItemShop == ItemShop.Bank && item.Id == GameItem.InterestDeferral; // 실제 사용 가능한 화면 위치 확인
                itemUseButtons[index].gameObject.SetActive(canDisplay); // 위치에 맞는 소모품과 장비의 사용 버튼
                itemUseButtons[index].interactable = CanUseListedItem(item.Id); // 소모·설치·시간 조건에 따른 처리 가능 여부
            }
        }

        private string ItemStatusText(ItemDefinition item) // 실제 수량과 설치·배송 상태의 간결한 문구
        {
            if (!item.IsEquipment) // 하루에 소모하는 물품과 확인권의 수량 표시
            {
                return item.Id == GameItem.Groceries ? $"{campaign.GroceryDays}일분" : $"보유 {campaign.ItemCount(item.Id)}개"; // 며칠분의 식사 또는 일반 소모품의 개수
            }
            var delivery = campaign.EquipmentDeliveryDay(item.Id); // 다음 거래일 배송 예정 조회
            return campaign.HasEquipment(item.Id) ? "설치 완료" : delivery > 0 ? $"{delivery}거래일 배송" : "미보유"; // 날짜가 지난 장비와 구매 전 상태 구분
        }

        private bool CanUseListedItem(GameItem item) => item switch // 물품과 장비별 실제 사용 가능 조건
        {
            GameItem.EconomicPaper => campaign.ItemCount(item) > 0 && !campaign.TomorrowPaperHeadline.HasValue && campaign.TradingDay < campaign.LastTradingDay, // 경제지 한 개와 아직 안 읽은 다음 거래일 기사
            GameItem.ResearchReport => campaign.ItemCount(item) > 0 && !campaign.ResearchForecast(selectedIndex).HasValue && campaign.TradingDay < campaign.LastTradingDay, // 선택 종목의 일회용 전망
            GameItem.InterestDeferral => campaign.CanUseInterestDeferral, // 실제 은행 창구의 이월 상품 사용
            GameItem.Television => campaign.CanWatchTelevision, // 설치 후 해당 시각에만 볼 수 있는 TV
            GameItem.CoffeeMachine => campaign.CanUseCoffee, // 설치 이후 하루 한 번의 시간 절약
            _ => false // 냉장고·뉴스 화면에서만 소모하는 품목 제외
        };

        private void BuyItem(GameItem item) // 표시된 상품의 실제 구입 처리
        {
            var success = campaign.TryBuyItem(item); // 구매 시점의 잔고와 판매처 재검사
            var itemName = ItemCatalog.Find(item)?.Name ?? string.Empty; // 사용한 상품의 실제 한국어 이름
            var localized = MarketLocale.Text(ItemLocaleKey(item, "title"), itemName); // 완료 메시지에 표시할 선택 언어 상품명
            itemMessage.text = success ? MarketLocale.Format("ui.items.purchase_success", $"{itemName} 구매 완료", ("item", localized)) : "현재 구매할 수 없습니다."; // 같은 구매 성공과 실패의 한영 표시
        }

        private void UseItem(GameItem item) // 버튼과 일치하는 물품을 사용한 결과 표시
        {
            itemMessage.text = item switch // 동일한 재고를 여러 번 소비하지 않는 기능 선택
            {
                GameItem.EconomicPaper when campaign.TryUseEconomicPaper() => LocalizedPaperPreview(campaign.TomorrowPaperHeadline), // 경제지에서 공개한 다음 날 기사의 현재 표시 언어
                GameItem.ResearchReport when campaign.TryUseResearchReport(selectedIndex) => $"{engine.Quotes[selectedIndex].Name} · 향후 5거래일 예정 정보 {ItemDirectionText(campaign.ResearchForecast(selectedIndex)?.Direction ?? 0)}", // 현재 종목의 리포트 방향
                GameItem.InterestDeferral when campaign.TryUseInterestDeferral() => "이번 달 이자를 다음 달 고지서로 이월했습니다.", // 연체 없는 월간 이월 결과
                GameItem.Television when marketSession.RunRoomAction(campaign.TryWatchTelevision) => $"다음 거래일 시장 브리핑 · 예정 정보 {ItemDirectionText(campaign.TomorrowTvDirection ?? 0)}", // 시장 예정 정보의 방향 단서
                GameItem.CoffeeMachine when campaign.TryUseCoffee() => "다음 생활 행동을 최대 30분 단축합니다.", // 당일 다음 한 번의 행동 혜택
                _ => "현재 적용할 수 있는 효과가 없습니다." // 아직 효과를 낼 수 없는 물품 안내
            };
        }

        private static string ItemDirectionText(int direction) => direction > 0 ? "상승 쪽" : direction < 0 ? "하락 쪽" : "중립"; // 보장하지 않는 예정 정보의 추세 표시

        private void BuildMobileRows(RectTransform panel) // 실제 보유 주식을 볼 수 있는 스마트폰 매도 화면
        {
            mobileStockRows = Block(panel, "Mobile rows", 22, 72, 980, 488, RoomPanelColor).rectTransform; // 시세와 매도 조작의 공통 영역
            mobileQuotes = new Text[engine.Quotes.Count]; // 종목별 현재가와 수량 갱신 대상
            mobileSales = new Button[engine.Quotes.Count]; // 해금 종목별 시장가 매도 확인
            for (var index = 0; index < mobileQuotes.Length; index++) // 현재 거래소의 고정 종목 수만큼 표시
            {
                var selected = index; // 클릭한 행의 종목 번호 보관
                var row = Block(mobileStockRows, "Mobile stock", 0, 66 * index, 980, 59, Row).rectTransform; // 종목 시세와 허용 행동 영역
                mobileQuotes[index] = Label(row, "Mobile quote", "", 14, 0, 730, 59, 19, Foreground); // 종목명과 실제 가격·보유량
                mobileSales[index] = OrderButton(row, "Mobile sale", "매도 가능분 전량", 758, 7, 202, 45, ActiveRow, () => PreviewMobileSale(selected)); // 외출 중 체결 전에 수량과 손익 확인
            }
            mobileConfirm = OrderButton(panel, "Confirm mobile sale", "매도 확인", 818, 586, 184, 44, ActiveRow, ConfirmMobileSale); // 다시 확인한 시장가 매도만 접수
        }

        private void OpenMobileMarket() // 스마트폰이 설치된 외출에서만 장중 시세 열기
        {
            if (campaign.CanUseMobileQuotes) // 실제 장비와 플레이어 위치 확인
            {
                displayingMobileMarket = true; // 공통 패널에서 시세 화면 선택
                OpenItemScreen(itemMobileEntry, ItemShop.None); // 기존 외출 화면으로 돌아갈 선택 유지
            }
        }

        private void RefreshMobileMarket() // 계좌와 같은 실시간 외출 시세 표시
        {
            itemHeading.text = engine.IsOpen ? "스마트폰 시세·매도" : "스마트폰 시세 · 장 마감"; // 매도 가능한 시간 여부 표시
            for (var index = 0; index < mobileQuotes.Length; index++) // 실제 종목과 계좌 보유 상태 검토
            {
                var quote = engine.Quotes[index]; // 해당 종목의 최신 시장 가격
                var unlocked = account.IsStockUnlocked(index); // 현재 등급에서 볼 수 있는 종목
                mobileQuotes[index].rectTransform.parent.gameObject.SetActive(unlocked); // 미해금 종목의 정보와 주문 숨김
                mobileQuotes[index].text = $"{quote.Name} ({quote.Ticker}) · {Won(quote.Price)} · 매도 가능 {account.GetAvailableShares(index):N0}주"; // 시세와 실제 가용 보유량
                mobileSales[index].interactable = campaign.CanUseMobileQuotes && engine.IsOpen && account.GetAvailableShares(index) > 0; // 모바일의 매도 전용 제약
            }
        }

        private void PreviewMobileSale(int stockIndex) // 주문 전에 실제 수량과 예상 수령액 표시
        {
            var quantity = (int)Math.Min(int.MaxValue, account.GetAvailableShares(stockIndex)); // 현재 시장가 매도할 수 있는 수량
            var estimate = account.PreviewMarketOrder(OrderSide.Sell, stockIndex, quantity); // 기존 계좌의 비용과 거래 가능 여부 재사용
            if (estimate.Error != MarketOrderError.None) // 이미 수량이 바뀌었거나 장이 닫힌 요청 확인
            {
                return; // 주문 수량과 기존 자산 보존
            }
            mobileSaleStock = stockIndex; // 확인할 매도 종목 저장
            mobileSaleQuantity = quantity; // 플레이어가 확인할 수량을 고정
            itemMessage.text = $"{engine.Quotes[stockIndex].Name} {quantity:N0}주 · 예상 수령 {Won(estimate.CashAfter - account.Cash)} · 시장가"; // 수수료와 세금을 뺀 매도 예상 수령액
            RefreshItemScreen(); // 최종 제출을 위한 확인 버튼 표시
        }

        private void ConfirmMobileSale() // 수량을 확인한 외출 매도 요청의 최신 상태 처리
        {
            var stock = mobileSaleStock; // 현재 확인할 종목 번호
            mobileSaleStock = -1; // 더블 클릭 또는 이전 조작 재실행 방지
            var succeeded = stock >= 0 && campaign.TrySellOnMobile(stock, mobileSaleQuantity, true, out _); // 기존 시장가와 동일한 거래 원장에 매도 접수
            itemMessage.text = succeeded ? "시장가 매도 완료" : "매도 가능 수량이나 장 상태가 변경되었습니다."; // 실제 체결 여부와 실패 시 안내
            RefreshItemScreen(); // 실행 이후 매도 확인 버튼 숨김과 수량 갱신
        }
    }
}
