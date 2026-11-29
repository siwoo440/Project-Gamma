using System; // 읽기 전용 장소 목록과 시간 범위 계산
using System.Collections.Generic; // 읽기 전용 장소 목록 형식

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public enum OutingPlace // 방에서 출발할 수 있는 장소
    {
        Bank, // 은행 창구
        ConvenienceStore, // 편의점 매장
        Bookstore, // 서점 매장
        ElectronicsStore // 전자상가 매장
    }

    public enum OutingError // 출발을 막는 일정 조건
    {
        None, // 방문 가능 일정
        UnknownPlace, // 목록에 없는 장소
        InvalidDeparture, // 하루 범위 밖의 출발 시각
        ArrivalAfterMidnight, // 자동 취침 경계에 걸리는 도착 시각
        ClosedAtArrival, // 도착 시각에 닫혀 있는 장소
        NotEnoughOpeningTime // 영업시간보다 늦는 용무 종료
    }

    public sealed class OutingPlaceInfo // 장소마다 정해진 영업시간과 체류 시간
    {
        public OutingPlace Id { get; } // 장소 식별자
        public string Name { get; } // 화면에 표시할 장소 이름
        public int OpeningMinute { get; } // 자정부터 센 개점 시각
        public int ClosingMinute { get; } // 자정부터 센 폐점 시각
        public int StayMinutes { get; } // 도착 후 용무에 쓰는 최소 시간
        public int PlannedMinutes => OutingCatalog.TravelMinutes * 2 + StayMinutes; // 왕복 이동과 체류의 합계
        public bool IsOpenAllDay => OpeningMinute == 0 && ClosingMinute == OutingCatalog.EndOfDayMinute; // 하루 종일 영업 여부

        internal OutingPlaceInfo(OutingPlace id, string name, int openingMinute, int closingMinute, int stayMinutes) // 확정된 장소 시간표 구성
        {
            Id = id; // 방문 장소 식별자 저장
            Name = name; // 방문 장소 표시 이름 저장
            OpeningMinute = openingMinute; // 입장 가능한 첫 시각 저장
            ClosingMinute = closingMinute; // 입장 불가 시작 시각 저장
            StayMinutes = stayMinutes; // 장소 안에서 쓰는 시간 저장
        }

        public bool IsOpenAt(int minute) => minute >= OpeningMinute && minute < ClosingMinute; // 개점 포함 및 폐점 제외 확인
    }

    public readonly struct OutingPlan // 특정 출발 시각에서 계산한 왕복 일정
    {
        public OutingPlaceInfo Place { get; } // 일정의 목적지
        public OutingError Error { get; } // 일정 검증 결과
        public int DepartureMinute { get; } // 방에서 출발하는 시각
        public int ArrivalMinute => DepartureMinute + OutingCatalog.TravelMinutes; // 편도 이동을 마치는 시각
        public int VisitEndMinute => ArrivalMinute + (Place?.StayMinutes ?? 0); // 최소 체류를 마치는 시각
        public int ReturnMinute => VisitEndMinute + OutingCatalog.TravelMinutes; // 방에 돌아오는 예정 시각
        public bool CanStart => Place != null && Error == OutingError.None; // 방문을 시작할 수 있는 일정
        public bool TriggersLateWake => CanStart && ReturnMinute >= OutingCatalog.EndOfDayMinute; // 자정 자동 취침과 늦잠 발생 여부
        public bool IncludesMarketClose => CanStart && DepartureMinute < MarketEngine.ClosingMinute && ReturnMinute >= MarketEngine.ClosingMinute; // 외출과 당일 장 마감의 겹침 여부
        public int TradingMinutesAway => CanStart ? Math.Max(0, Math.Min(ReturnMinute, MarketEngine.ClosingMinute) - Math.Max(DepartureMinute, MarketEngine.OpeningMinute)) : 0; // 매매 기회를 놓치는 장중 시간

        internal OutingPlan(OutingPlaceInfo place, int departureMinute, OutingError error) // 장소와 검사 결과로 일정 구성
        {
            Place = place; // 목적지 정보 저장
            DepartureMinute = departureMinute; // 일정 계산용 출발 시각 저장
            Error = error; // 방문 검증 결과 저장
        }
    }

    public static class OutingCatalog // 기획서의 외출 목적지와 일정 규칙
    {
        public const int TravelMinutes = 30; // 방과 장소 사이의 편도 소요 시간
        public const int EndOfDayMinute = 24 * 60; // 현재 거래일의 자정 경계

        public static IReadOnlyList<OutingPlaceInfo> Places { get; } = Array.AsReadOnly(new[] // 방에서 볼 수 있는 네 장소의 고정 목록
        {
            new OutingPlaceInfo(OutingPlace.Bank, "은행", 9 * 60, 16 * 60, 60), // 09시부터 16시까지의 창구 업무
            new OutingPlaceInfo(OutingPlace.ConvenienceStore, "편의점", 0, EndOfDayMinute, 0), // 별도 체류 없는 24시간 장보기
            new OutingPlaceInfo(OutingPlace.Bookstore, "서점", 10 * 60, 20 * 60, 60), // 10시부터 20시까지의 서점 방문
            new OutingPlaceInfo(OutingPlace.ElectronicsStore, "전자상가", 10 * 60, 19 * 60, 120) // 10시부터 19시까지의 장비 방문
        });

        public static OutingPlan Preview(OutingPlace place, int departureMinute) // 도착과 체류가 가능한지 미리 검사
        {
            var index = (int)place; // 장소 정보 조회용 번호
            if (index < 0 || index >= Places.Count) // 목록 밖의 장소 번호 검사
            {
                return new OutingPlan(null, 0, OutingError.UnknownPlace); // 유효한 목적지가 없는 일정
            }
            var destination = Places[index]; // 요청한 목적지의 영업시간과 체류 시간
            if (departureMinute < 0 || departureMinute >= EndOfDayMinute) // 정상적인 하루의 출발 시각 검사
            {
                return new OutingPlan(destination, 0, OutingError.InvalidDeparture); // 범위를 벗어난 출발 시각 거절
            }
            var arrivalMinute = departureMinute + TravelMinutes; // 출발 후 30분에 도착하는 일정
            if (arrivalMinute >= EndOfDayMinute) // 강제 취침 전 도착 가능 여부 확인
            {
                return new OutingPlan(destination, departureMinute, OutingError.ArrivalAfterMidnight); // 자정에 도착할 수 없는 일정 거절
            }
            if (!destination.IsOpenAt(arrivalMinute)) // 장소 도착 시 영업 여부 확인
            {
                return new OutingPlan(destination, departureMinute, OutingError.ClosedAtArrival); // 개점 전 또는 폐점 후 도착 거절
            }
            var error = arrivalMinute + destination.StayMinutes > destination.ClosingMinute ? OutingError.NotEnoughOpeningTime : OutingError.None; // 폐점 전에 용무를 마칠 수 있는지 확인
            return new OutingPlan(destination, departureMinute, error); // 진입 및 귀가 시각이 담긴 일정 반환
        }
    }
}
