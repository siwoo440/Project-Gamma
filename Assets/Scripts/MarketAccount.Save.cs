using System; // 저장 파일의 계좌 길이와 범위 검사
using System.IO; // 거래 원장 및 주문을 같은 형식으로 저장

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketAccount // 계좌의 정산·거래 원장·예약 상태 저장
    {
        internal void WriteAccountSave(BinaryWriter writer) // 거래 번호와 준비금을 포함한 계좌 상태 기록
        {
            writer.Write(Cash); // 즉시 사용 가능 현금
            writer.Write(ReservedCash); // 다음 개장 예약과 대기 주문의 준비금
            writer.Write(RealizedProfit); // 현재까지의 누적 실현 손익
            writer.Write((int)Rank); // 이미 해금하여 유지하는 등급
            writer.Write(filledOrderCount); // 최초 거래 확인 조건에 사용한 체결 건수
            writer.Write(nextReservationId); // 다음 접수에 사용할 번호의 기준값
            writer.Write(holdings.Length); // 저장 당시의 종목 수
            for (var index = 0; index < holdings.Length; index++) // 순서를 가진 계좌의 종목별 상태
            {
                writer.Write(holdings[index]); // 전체 보유 수량
                writer.Write(positionCost[index]); // 손익 산정에 쓸 남은 원가
                writer.Write(reservedShares[index]); // 매도 예약에 묶인 수량
                WriteTimestamp(writer, firstPurchases[index]); // 현재 포지션 최초 매수 시각
            }
            writer.Write(trades.Count); // 전체 거래 내역의 체결 건수
            foreach (var trade in trades) // 실제로 체결된 거래를 발생 순서대로 저장
            {
                WriteTimestamp(writer, trade.Timestamp); // 실제 체결 날짜와 분
                writer.Write((int)trade.Kind); // 즉시·예약·강제 매도 등의 체결 종류
                writer.Write((int)trade.Side); // 주문 방향 저장
                writer.Write(trade.StockIndex); // 종목 인덱스 저장
                writer.Write(trade.Quantity); // 체결된 전체 수량
                writer.Write(trade.UnitPrice); // 한 주의 실제 가격
                writer.Write(trade.Fee); // 거래의 매매 수수료
                writer.Write(trade.Tax); // 해당 매도에 실현된 세금
                writer.Write(trade.RealizedProfit); // 원가와 비용 뒤 실현 손익
                writer.Write(trade.HoldingMinutes); // 매도한 포지션의 보유 기간
            }
            writer.Write(pendingReservations.Count); // 다음 거래일에 체결할 개장 대기 건수
            foreach (var order in pendingReservations) // 접수 순서의 미체결 주문 기록
            {
                WriteReservation(writer, order); // 집계된 대기 준비금과 실제 접수 주문
            }
            writer.Write(pendingLimitOrders.Count); // 가격 조건을 기다리는 당일 지정가 주문 수
            foreach (var order in pendingLimitOrders) // 고정한 가격과 수량을 접수 순서로 저장
            {
                WriteReservation(writer, order); // 미래 틱에 보유 수량과 잔고를 그대로 이어갈 주문
            }
            writer.Write(openingFills.Count); // 최근 개장의 처리 결과 건수
            foreach (var fill in openingFills) // 마지막 시가에 확정한 각 예약 처리 결과 저장
            {
                WriteReservation(writer, fill.Order); // 시가에 처리한 원래 주문
                WriteOrderResult(writer, fill.Result); // 실제 체결 또는 거절 근거
            }
        }

        internal void ReadAccountSave(BinaryReader reader) // 새 계좌에 기존 저장 본문의 경제 상태 복구
        {
            Cash = reader.ReadInt64(); // 사용 가능 현금 복구
            ReservedCash = reader.ReadInt64(); // 주문에 묶인 준비금 복구
            RealizedProfit = reader.ReadInt64(); // 등급 산정의 실현 손익 복구
            Rank = ReadEnum<StockUnlockRank>(reader); // 해금해 둔 최고 등급 복구
            filledOrderCount = reader.ReadInt64(); // 확인창에 사용할 기존 체결 수 복구
            nextReservationId = reader.ReadInt64(); // 방금 전까지 사용한 접수 번호 복구
            if (reader.ReadInt32() != holdings.Length || Cash < 0L || ReservedCash < 0L || filledOrderCount < 0L || nextReservationId < 0L) // 계좌와 종목 수가 현재 데이터와 호환되는지 확인
            {
                throw new InvalidDataException("저장된 계좌의 현금 또는 종목 정보가 맞지 않습니다."); // 불완전한 계좌를 화면에 적용하지 않음
            }
            for (var index = 0; index < holdings.Length; index++) // 보유한 종목의 원가와 예약 대기량 복구
            {
                holdings[index] = reader.ReadInt64(); // 새 주문에 사용할 종목 실제 수량
                positionCost[index] = reader.ReadInt64(); // 수수료를 포함한 잔여 매입 원가
                reservedShares[index] = reader.ReadInt64(); // 매도할 수 없는 예약 수량 복구
                firstPurchases[index] = ReadTimestamp(reader); // 포지션을 처음 보유한 거래일과 분 복구
                if (holdings[index] < 0L || positionCost[index] < 0L || reservedShares[index] < 0L || reservedShares[index] > holdings[index]) // 예약 상황을 포함한 보유 상태 검사
                {
                    throw new InvalidDataException("저장된 보유 주식 수량 또는 원가가 맞지 않습니다."); // 다음 거래에서 음수 수량이 생기는 파일 거절
                }
            }
            var tradeCount = ReadCount(reader); // 거래 원장에 실제 저장된 체결 개수
            if (tradeCount != filledOrderCount) // 확인창과 원장이 공유하는 체결 건수 검증
            {
                throw new InvalidDataException("저장된 거래 건수와 원장 정보가 맞지 않습니다."); // 부분적으로 저장된 원장 거절
            }
            for (var index = 0; index < tradeCount; index++) // 실제 체결 기록을 원래 순서로 복구
            {
                var timestamp = ReadTimestamp(reader); // 해당 거래를 실행한 시각
                var kind = ReadEnum<MarketTradeKind>(reader); // 거래가 체결된 진입 경로
                var side = ReadEnum<OrderSide>(reader); // 실제 매수·매도 종류
                var stockIndex = ReadStockIndex(reader); // 현재 유효한 종목 번호 확인
                var quantity = reader.ReadInt32(); // 당시 주문의 전체 주식 수
                var unitPrice = reader.ReadInt32(); // 실제 체결된 당일 가격
                var fee = reader.ReadInt64(); // 단가와 수량에 적용한 수수료
                var tax = reader.ReadInt64(); // 매도 시 실현 이익의 세금
                var profit = reader.ReadInt64(); // 비용을 적용한 최종 실현 손익
                var holdingMinutes = reader.ReadInt32(); // 체결 당시의 실제 보유 기간
                var order = new MarketOrderPreview(MarketOrderError.None, unitPrice, fee: fee, tax: tax, realizedProfit: profit); // 거래 원장 생성에 필요한 가격과 비용 복구
                trades.Add(new MarketTrade(timestamp, kind, side, stockIndex, quantity, order, holdingMinutes)); // 체결을 재실행하지 않고 기록만 복원
            }
            var reservationCount = ReadCount(reader); // 저장된 미체결 예약 건수
            for (var index = 0; index < reservationCount; index++) // 기존 예약 접수 순서 복구
            {
                pendingReservations.Add(ReadReservation(reader)); // 다음 시가에 실제로 처리할 주문 복구
            }
            var limitCount = ReadCount(reader); // 주문 준비금에 포함된 당일 지정가 주문 수
            for (var index = 0; index < limitCount; index++) // 지정가 접수와 수량을 원래 순서대로 복원
            {
                pendingLimitOrders.Add(ReadReservation(reader)); // 이미 예약한 현금을 중복 차감하지 않고 대기열만 복원
            }
            var fillCount = ReadCount(reader); // 최근 개장의 처리 결과 수
            for (var index = 0; index < fillCount; index++) // 시가 체결과 취소 내역 조회 복구
            {
                var reservation = ReadReservation(reader); // 결과가 적용된 원본 예약 복구
                openingFills.Add(new OpeningOrderFill(reservation, ReadOrderResult(reader))); // 해당 개장의 결산 결과 연결
            }
        }

        private static void WriteTimestamp(BinaryWriter writer, TradeTimestamp timestamp) // 거래 시간의 날짜와 분 저장
        {
            writer.Write(timestamp.Day); // 시장의 거래일 번호
            writer.Write(timestamp.Minute); // 현재 날짜 안의 게임 시각
        }

        private static TradeTimestamp ReadTimestamp(BinaryReader reader) => new TradeTimestamp(reader.ReadInt32(), reader.ReadInt32()); // 저장한 거래일과 분 복구

        private static void WriteReservation(BinaryWriter writer, ReservedOrder order) // 기본 접수 주문의 필수 항목 저장
        {
            writer.Write(order.Id); // 같은 접수의 고유 번호
            writer.Write((int)order.Side); // 매수 또는 매도 방향
            writer.Write(order.StockIndex); // 주문이 가리키는 종목
            writer.Write(order.Quantity); // 접수한 주문의 전체 수량
            writer.Write(order.ReservedCash); // 개장에 사용할 준비금
            writer.Write(order.LimitPrice); // 0이면 개장 예약이고 양수면 지정가 조건
        }

        private ReservedOrder ReadReservation(BinaryReader reader) => new ReservedOrder(reader.ReadInt64(), ReadEnum<OrderSide>(reader), ReadStockIndex(reader), reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt32()); // 예약·지정가 주문의 접수 번호와 가격 복구

        private static void WriteOrderResult(BinaryWriter writer, MarketOrderPreview result) // 시가 결과에 필요한 모든 체결 정보 저장
        {
            writer.Write((int)result.Error); // 승인 또는 거절 결과
            writer.Write(result.UnitPrice); // 실제 체결 주당 단가
            writer.Write(result.Amount); // 최종 수량의 총 체결액
            writer.Write(result.CashAfter); // 해당 거래 처리 직후의 가용 현금
            writer.Write(result.RequiresConfirmation); // 당시 진입 조건에 적용한 확인 여부
            writer.Write(result.Fee); // 실제로 지급한 매매 수수료
            writer.Write(result.Tax); // 실현 이익에서 차감한 세금
            writer.Write(result.RealizedProfit); // 해당 주문으로 실현한 손익
            writer.Write(result.CostBasis); // 매도량에 적용한 실제 평균 원가
        }

        private static MarketOrderPreview ReadOrderResult(BinaryReader reader) => new MarketOrderPreview(ReadEnum<MarketOrderError>(reader), reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt64(), reader.ReadBoolean(), reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64()); // 실제 가격·현금·비용과 원가 복구

        private int ReadStockIndex(BinaryReader reader) // 재연결할 종목이 현재 도메인 모델에 존재하는지 확인
        {
            var index = reader.ReadInt32(); // 저장된 종목의 고정 번호
            return (uint)index < (uint)holdings.Length ? index : throw new InvalidDataException("저장 파일에 없는 종목의 거래가 있습니다."); // 유효한 종목만 거래 원장과 예약에 적용
        }

        internal static int ReadCount(BinaryReader reader) // 저장 본문에 포함된 목록 길이 검증
        {
            var count = reader.ReadInt32(); // 뒤이어 읽을 목록의 전체 항목 수
            return count >= 0 && count <= reader.BaseStream.Length - reader.BaseStream.Position ? count : throw new InvalidDataException("저장된 목록의 길이가 맞지 않습니다."); // 실제 저장 데이터보다 많은 항목 거절
        }

        internal static T ReadEnum<T>(BinaryReader reader) where T : struct, Enum // 버전에 존재하는 게임 상태 값만 복구
        {
            var value = reader.ReadInt32(); // 저장 버전에서 기록한 정수형 값
            return Enum.IsDefined(typeof(T), value) ? (T)Enum.ToObject(typeof(T), value) : throw new InvalidDataException($"저장 파일의 {typeof(T).Name} 값이 맞지 않습니다."); // 지원하는 값만 복구 상태에 적용
        }
    }
}
