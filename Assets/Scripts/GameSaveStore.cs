using System; // 저장 버전과 슬롯 검증
using System.IO; // 저장 파일 읽기와 원자적인 교체
using System.Security.Cryptography; // 파일 손상을 확인하는 SHA-256

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public readonly struct CampaignSaveSlot // 자동·수동·월초 저장 위치
    {
        internal string FileName { get; } // 저장 폴더 안에서만 사용되는 파일명
        public static CampaignSaveSlot Automatic => new CampaignSaveSlot("auto.gamma"); // 상시 저장에 쓸 한 슬롯
        internal static CampaignSaveSlot DemoHandoff => new CampaignSaveSlot("handoff.gamma"); // 데모 마지막 마감을 본편에 전달할 별도 슬롯

        private CampaignSaveSlot(string fileName) // 검증된 슬롯 이름으로 저장 위치 구성
        {
            FileName = fileName; // 경로가 아닌 통제된 이름만 저장
        }

        public static CampaignSaveSlot Manual(int index) // 사용자가 선택할 1번부터 3번 수동 슬롯
        {
            if (index < 1 || index > 3) // 유효한 수동 슬롯 번호 확인
            {
                throw new ArgumentOutOfRangeException(nameof(index)); // 등록되지 않은 슬롯 번호 거절
            }
            return new CampaignSaveSlot($"manual-{index}.gamma"); // 선택한 슬롯의 파일 이름 구성
        }

        public static CampaignSaveSlot MonthStart(int month) // 12개월의 월초 전용 스냅샷
        {
            if (month < 1 || month > 12) // 실제 캠페인 월의 저장 범위 확인
            {
                throw new ArgumentOutOfRangeException(nameof(month)); // 캠페인에 없는 월 번호 거절
            }
            return new CampaignSaveSlot($"month-{month:D2}.gamma"); // 사용자가 덮어쓸 수 없는 월초 파일명
        }
    }

    public sealed class GameSaveStore // 버전 검증·무결성 검사·백업 복구
    {
        private const uint Magic = 0x414d4147U; // 감마 세이브 형식의 고정 식별값
        private const int SaveVersion = 1; // 현재 세이브 파일 형식 버전
        private const int HashLength = 32; // SHA-256의 저장 바이트 수
        private readonly string directory; // 모든 슬롯을 보관할 전용 폴더

        public GameSaveStore(string directory) // Unity 개인 데이터와 검증 폴더에서 공용 저장소 생성
        {
            this.directory = Path.GetFullPath(directory); // 실제 슬롯의 공통 절대 경로 저장
        }

        internal static string CampaignDirectory(string persistentRoot, bool demoMode) => Path.Combine(persistentRoot, demoMode ? "DemoCampaignSaves" : "CampaignSaves"); // 같은 Windows 프로필에서 실행 종류별로 저장 분리

        public bool Exists(CampaignSaveSlot slot) // 아직 저장된 진행이 있는 위치 확인
        {
            var path = ResolveSlot(slot); // 허용된 슬롯의 원본 파일 경로
            return File.Exists(path) || File.Exists(path + ".bak"); // 원본 또는 복구 가능한 이전 파일 확인
        }

        public void Save(CampaignSaveSlot slot, byte[] payload, bool firstOnly = false) // 완성한 세이브를 원본 또는 월초 파일로 저장
        {
            var path = ResolveSlot(slot); // 기존 저장을 교체할 실제 경로
            if (firstOnly && Exists(slot)) // 월초에 만든 최초 스냅샷 보존
            {
                return; // 같은 달에 재진입해도 원래 시점 유지
            }
            Directory.CreateDirectory(directory); // 모든 저장 슬롯이 사용하는 폴더 확보
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp"; // 중간 저장과 동시에 실행한 파일의 고유 이름
            try // 기존 상태를 유지한 채 새 파일 저장
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) // 현재 저장의 전용 임시 파일
                using (var writer = new BinaryWriter(stream)) // 내장 자료형으로 안정적인 파일 기록
                using (var sha = SHA256.Create()) // 새 세이브의 무결성 해시 계산
                {
                    writer.Write(Magic); // 이 프로젝트의 세이브 식별값 기록
                    writer.Write(SaveVersion); // 호환 처리에 사용할 저장 버전 기록
                    writer.Write(payload.Length); // 잘린 파일을 알아보기 위한 데이터 길이
                    writer.Write(sha.ComputeHash(payload)); // 상태 전체를 확인할 해시 코드
                    writer.Write(payload); // 게임과 경제 및 진행 상태 기록
                    writer.Flush(); // 스트림 안에서 대기 중인 쓰기 완료
                    stream.Flush(flushToDisk: true); // 교체 직전 완성본을 디스크에 반영
                }
                if (File.Exists(path)) // 같은 슬롯에 이전 세이브가 있는지 확인
                {
                    if (!firstOnly) // 최초 월초 스냅샷은 동시 요청에서도 한 번만 기록
                    {
                        File.Replace(temporary, path, path + ".bak"); // 복구용 기존 파일을 보관한 뒤 완성본으로 교체
                    }
                }
                else // 이 슬롯에서 최초 저장하는 경우
                {
                    File.Move(temporary, path); // 정상 세이브만 정식 슬롯 위치에 이동
                }
            }
            finally // 쓰기나 교체가 실패한 경우에도 임시 파일 회수
            {
                File.Delete(temporary); // 이미 옮겨진 경로는 추가 작업 없이 종료
            }
        }

        public (byte[] Payload, bool Recovered) Load(CampaignSaveSlot slot) // 검증한 원본 또는 복구 파일 로드
        {
            var path = ResolveSlot(slot); // 선택 슬롯의 실제 원본 위치
            try // 현재 버전의 원본 세이브 열기
            {
                return (ReadValidFile(path), false); // 정상 파일의 캠페인 상태 반환
            }
            catch (Exception error) when ((error is IOException || error is InvalidDataException) && File.Exists(path + ".bak")) // 현재 파일 오류가 있으며 보관된 이전 세이브가 있는지 확인
            {
                return (ReadValidFile(path + ".bak"), true); // 무결성을 검증한 이전 슬롯으로 복구
            }
        }

        private string ResolveSlot(CampaignSaveSlot slot) // 검증된 슬롯 이름을 저장 폴더 안에 연결
        {
            return Path.Combine(directory, slot.FileName ?? throw new ArgumentException("올바른 저장 슬롯이 필요합니다.", nameof(slot))); // 초기화되지 않은 슬롯을 파일 작업 전에 거절
        }

        private static byte[] ReadValidFile(string path) // 본문을 게임 상태로 전달하기 전 버전과 해시 검사
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // 다른 저장의 원자적 교체와 동시에 읽을 수 있는 읽기 핸들
            using var reader = new BinaryReader(stream); // 길이와 상태 본문의 공통 읽기 방식
            using var sha = SHA256.Create(); // 본문으로 새 무결성 해시 계산
            if (reader.ReadUInt32() != Magic) // 프로젝트 세이브인지 형식 확인
            {
                throw new InvalidDataException("프로젝트 감마 세이브 형식이 아닙니다."); // 다른 파일 형식은 게임 상태로 읽지 않음
            }
            if (reader.ReadInt32() != SaveVersion) // 저장 버전의 지원 여부 확인
            {
                throw new NotSupportedException("이 저장 파일에는 현재 게임이 지원하지 않는 버전이 사용되었습니다."); // 버전 오류에서 이전 슬롯으로 덮어쓰지 않음
            }
            var length = reader.ReadInt32(); // 세이브가 기록한 상태 길이
            if (length < 0 || stream.Length - stream.Position != (long)length + HashLength) // 파일의 실제 남은 길이와 본문의 길이 비교
            {
                throw new InvalidDataException("저장 파일의 길이가 맞지 않습니다."); // 불완전하거나 덧붙은 파일의 데이터 거절
            }
            var expectedHash = reader.ReadBytes(HashLength); // 저장 시 배정한 체크섬 읽기
            var payload = reader.ReadBytes(length); // 캠페인 진행 데이터의 전체 사본
            if (payload.Length != length || !CryptographicOperations.FixedTimeEquals(expectedHash, sha.ComputeHash(payload))) // 실제로 읽은 데이터의 무결성 확인
            {
                throw new InvalidDataException("저장 파일에서 데이터 손상이 발견됐습니다."); // 손상된 본문을 게임에 적용하지 않음
            }
            return payload; // 게임 상태를 읽어도 되는 본문 전달
        }
    }
}
