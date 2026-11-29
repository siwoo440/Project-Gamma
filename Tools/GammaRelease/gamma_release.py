import argparse  # 배포 준비의 실행 옵션과 인자 확인
import ctypes  # Windows 로컬 프로필의 알려진 폴더 조회
import hashlib  # 빌드 파일과 설치본의 SHA-256 대조
import json  # 패키지 목록과 스모크 결과 저장
import os  # Windows 파일 연결 속성 확인
import re  # 배포 ID와 일반 파일 이름 검증
import shutil  # 확인한 격리 설치와 중단 작업 정리
import stat  # ZIP과 Windows 재분석 지점의 파일 종류 확인
import struct  # Windows PE 실행 파일의 플랫폼 판정
import subprocess  # 사용자 선택 시 설치된 플레이어 관측
import sys  # 검증의 성공과 실패 종료 코드
import uuid  # 격리 작업 폴더 이름과 Windows 폴더 ID
import zipfile  # 로컬 배포 ZIP 작성과 읽기
from datetime import datetime, timezone  # 패키지와 스모크에 기록할 UTC 시각
from pathlib import Path  # 검증한 로컬 파일 경로

ROOT = Path(__file__).resolve().parents[2] / "Builds" / "GammaRelease"  # 저장소와 분리한 패키지 검증 기준 폴더
ROOT.mkdir(parents=True, exist_ok=True)  # ZIP과 설치 검증의 표시를 기록할 작업 경로 생성
ARCHIVES = ROOT / "Artifacts"  # 배포 후보 ZIP의 로컬 보관 폴더
INSTALLS = ROOT / "Installs"  # 압축을 풀고 검증하는 설치 폴더
EVIDENCE = ROOT / "Evidence"  # 실제로 관측한 로컬 증빙 폴더
MANIFEST = "gamma-package.json"  # ZIP 내용과 빌드의 신원 목록
MARKER = "gamma-local-install.json"  # 이 도구로 설치한 폴더의 식별자
DEFAULT_DATA = ("news.json", "events.json", "event_chains.json")  # 현재 런타임의 필수 시장 데이터
DEV_PATTERN = re.compile(r"^player-connection-mode\s*=\s*Listen\s*$", re.I | re.M)  # 개발용 연결 대기 플래그


def require(condition, message):  # 잘못된 파일 접근이나 거짓 검증 단계 차단
    if not condition:  # 현재 상태와 요구하는 값 대조
        raise ValueError(message)  # 구체적인 경로와 실패 사유 출력


def now():  # 기록에 실제 현재 시각 사용
    return datetime.now(timezone.utc).isoformat(timespec="seconds")  # UTC 기록의 모호성 제거


def is_link(path):  # 일반 파일 대신 다른 폴더를 가리키는 경로 확인
    info = path.lstat()  # 참조를 따라가지 않는 로컬 파일 속성
    return stat.S_ISLNK(info.st_mode) or bool(getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)  # 심볼릭 링크와 Windows 연결 지점 확인


def valid_segment(value):  # Windows 정상 폴더·파일 이름의 한 구간 확인
    device = value.split(".")[0].upper()  # 일반 파일 이름으로 쓸 수 없는 장치명 분리
    reserved = device in ("CON", "PRN", "AUX", "NUL") or bool(re.fullmatch(r"(COM|LPT)[1-9¹²³]", device))  # Windows 장치명과 대체 스트림 혼동 방지
    return bool(value) and value not in (".", "..") and value == value.rstrip(" .") and not reserved and not re.search(r'[\\/:*?"<>|\x00-\x1f]', value)  # 루트 이동과 절대 경로 및 잘못된 문자 차단


def relative_parts(name):  # 설치 대상 ZIP 항목의 올바른 파일 경로 검사
    parts = name.split("/")  # 로컬 드라이브와 무관한 ZIP 경로 경계
    require(all(valid_segment(part) for part in parts), f"잘못된 패키지 상대 경로 {name!r}")  # 상위 폴더를 가리키거나 장치명인 경로 거절
    return parts  # 설치 폴더 안에서만 조합할 파일 이름


def record_path(base, name, suffix=""):  # 안전하게 이름 붙인 설치·검증·패키지 경로
    require(bool(re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_-]{0,63}", name)) and valid_segment(name), f"잘못된 식별자 {name!r}")  # 알 수 없는 경로 구분자가 없는 ID 확인
    base.mkdir(exist_ok=True)  # 승인된 작업 폴더만 생성
    require(base.resolve() == base and base.parent == ROOT, f"작업 루트가 격리 폴더를 벗어남 {base}")  # 상위 링크나 이름 전환의 영향을 차단
    path = base / (name + suffix)  # 지정한 ID의 실제 대상 파일
    require(path.resolve() == path, f"작업 경로가 다른 위치로 연결됨 {path}")  # 격리 범위 밖 설치와 정리 방지
    return path  # 안전한 절대 경로 반환


def collect(base, ignore_debug=False):  # 빌드와 설치에서 확인할 일반 파일 순회
    for path in sorted(base.iterdir(), key=lambda item: item.name.casefold()):  # 대소문자 차이와 무관한 정렬
        require(not is_link(path), f"연결 경로가 포함된 폴더 {path}")  # 파일 같은 이름으로 외부 폴더를 가져오는 경우 차단
        if ignore_debug and (path.name.endswith("_DoNotShip") or path.suffix.lower() in (".pdb", ".mdb")):  # 명시적인 Unity 개발 분석 폴더와 기호만 제외
            continue  # 게임 본체와 필요한 데이터 보존
        if path.is_dir():  # 조작할 수 있는 일반 디렉터리 확인
            yield from collect(path, ignore_debug)  # 하위의 실제 게임 데이터 탐색
        else:  # 일반 실행 파일과 데이터 확인
            require(path.is_file(), f"일반 파일이 아닌 항목 {path}")  # 예상치 못한 파일 종류 차단
            yield path  # 무결성 검증과 ZIP 작성 대상으로 사용


def read_object(path):  # JSON 파일의 기초 데이터 구조 읽기
    return json.loads(path.read_text(encoding="utf-8-sig"))  # BOM을 포함한 실제 UTF-8 내용 읽기


def write_new(path, value):  # 이미 수집한 증빙을 덮어쓰지 않고 새 문서 작성
    with path.open("x", encoding="utf-8", newline="\n") as output:  # 이름 충돌 시 파일 생성 거절
        json.dump(value, output, ensure_ascii=False, indent=2)  # 증빙의 실제 필드와 값 기록
        output.write("\n")  # 문서 종료 줄바꿈


def measure_stream(stream, output=None):  # 큰 게임 파일을 일정한 조각으로 나누어 해시 검증
    digest = hashlib.sha256()  # 내용 전체의 SHA-256 상태
    count = 0  # 실제로 읽은 전체 파일 크기
    for chunk in iter(lambda: stream.read(1024 * 1024), b""):  # 최대 1MiB로 나누어 메모리 사용량 제한
        count += len(chunk)  # 크기와 파일 내용을 동시에 측정
        digest.update(chunk)  # 이 부분의 실제 데이터 확인
        if output is not None:  # 검증한 바이트를 설치 또는 패키지에 적을 때 확인
            output.write(chunk)  # 같은 원본으로 새 파일 작성
    return {"bytes": count, "sha256": digest.hexdigest()}  # 파일과 확인할 크기·지문 반환


def measure(path):  # 디스크의 원본 파일 측정
    with path.open("rb") as stream:  # 현재 바이트를 직접 읽어 검증
        return measure_stream(stream)  # 스트림과 같은 크기와 SHA-256 사용


def pe_machine(path):  # Windows 실행 파일과 Unity 본체의 헤더 점검
    with path.open("rb") as stream:  # 실제 파일의 CPU 형식 확인
        header = stream.read(64)  # PE 오프셋을 담은 실행 파일 앞부분
        require(len(header) == 64 and header[:2] == b"MZ", f"유효한 Windows 파일 헤더 없음 {path.name}")  # 입력이 Windows 실행 파일인지 확인
        offset, = struct.unpack_from("<I", header, 60)  # 실행 파일 본체 헤더의 실제 위치
        stream.seek(offset)  # 구조에 명시한 PE 헤더로 이동
        pe = stream.read(6)  # PE 서명과 CPU 코드 읽기
        require(len(pe) == 6 and pe[:4] == b"PE\0\0", f"유효한 PE 헤더 없음 {path.name}")  # 잘못 위치한 문자열로 플랫폼을 결정하지 않도록 확인
        return struct.unpack("<H", pe[4:])[0]  # 실제 PE 머신 코드 반환


def inspect_player(player, extra_names, candidate):  # 현재 빌드가 Windows 데이터와 시작 리소스를 갖췄는지 조사
    require(player.is_file() and player.suffix.lower() == ".exe" and not is_link(player), "일반 Windows 플레이어 .exe가 필요합니다")  # 사용자 지정 플레이어 파일 확인
    require(pe_machine(player) == 0x8664, f"Windows x64 플레이어 필요 {player.name}")  # 기획서 대상인 Windows x64인지 검사
    data = player.parent / (player.stem + "_Data")  # Unity가 같은 실행 파일 옆에서 읽는 데이터 폴더
    stream = data / "StreamingAssets" / "Data"  # 현재 게임이 실제 시장 데이터에 접근하는 폴더
    required = [player.parent / "UnityPlayer.dll", data / "boot.config", data / "globalgamemanagers", data / "app.info"]  # Unity 플레이어와 필수 실행 데이터
    required.extend(stream / name for name in (*DEFAULT_DATA, *extra_names))  # 팩키지 검증에서 요구하는 게임 데이터 목록
    missing = [path.relative_to(player.parent).as_posix() for path in required if not path.is_file()]  # 한 번에 확인할 모든 필수 데이터 누락 항목
    require(not missing, "필수 Windows 데이터 누락 " + ", ".join(missing))  # 현재 런타임에 필요한 파일의 누락 방지
    require(pe_machine(required[0]) == 0x8664, "UnityPlayer.dll의 Windows x64 플랫폼 확인 실패")  # 실행 파일과 Unity 런타임 플랫폼 일치 확인
    app = (data / "app.info").read_text(encoding="utf-8-sig").splitlines()  # 빌드에서 실제 사용하는 회사와 제품 이름
    require(len(app) >= 2 and all(valid_segment(part) for part in app[:2]), "app.info 회사·제품 경로 오류")  # 다른 사용자 위치에 접근할 수 있는 표시값 차단
    developer = bool(DEV_PATTERN.search((data / "boot.config").read_text(encoding="utf-8-sig")))  # 개발 플레이어의 연결 대기 확인
    require(not candidate or not developer, "개발 연결 대기가 있는 빌드는 출시 후보로 분류할 수 없습니다")  # 선택한 후보 유형이 현재 플레이어와 맞는지 검사
    counts = {}  # 입력된 실제 시장 데이터의 배열 행 수
    for name in dict.fromkeys((*DEFAULT_DATA, *extra_names)):  # 현재 게임의 필수 표와 선택한 추가 표 읽기
        rows = read_object(stream / name)  # 정상적인 JSON 원본인지 확인
        require(isinstance(rows, list) and all(isinstance(row, dict) for row in rows), f"JSON 배열 표가 필요합니다 {name}")  # 잘못된 데이터 형태의 패키지 방지
        counts[name] = len(rows)  # 콘텐츠 세트를 추적할 행 개수
    return {"company": app[0], "product": app[1], "development_listener": developer, "streaming_data_rows": counts}  # 이후 설치와 프로필 검증의 실제 입력값


def package(args):  # 선택한 Windows 빌드로 로컬 ZIP과 파일 지문 생성
    path = record_path(ARCHIVES, args.id, ".zip")  # 현재 작업 폴더 안의 안전한 ZIP 생성 위치
    checksum_path = path.with_suffix(".sha256.json")  # ZIP과 함께 전달할 지문 파일 이름
    require(not path.exists() and not checksum_path.exists(), f"이미 존재하는 ZIP 또는 지문 {path.name}")  # 이전 빌드 증빙을 그대로 보존
    player = args.player.resolve()  # 사용자 지정 실제 플레이어의 절대 경로
    require(all(valid_segment(name) and name.lower().endswith(".json") for name in args.expect_data), "추가 데이터 이름은 JSON 파일 이름이어야 합니다")  # 입력한 데이터 이름이 현재 게임 폴더 안에 있도록 확인
    details = inspect_player(player, args.expect_data, args.candidate)  # 필수 파일과 CPU 및 프로필 정보 조회
    require(not args.candidate or args.fixture or all(details["streaming_data_rows"][name] > 0 for name in DEFAULT_DATA), "출시 후보의 필수 JSON 배열이 비어 있습니다")  # 구조 표본과 게임에 필요한 시장 데이터 구분
    sources = list(collect(player.parent, ignore_debug=True))  # 패키지에 넣을 실제 지원 파일 전체 목록
    initial = {file: (file.stat().st_size, file.stat().st_mtime_ns) for file in sources}  # 빌드가 패키징 중 다시 생성되는지 확인할 기록
    manifest = dict(schema=1, id=args.id, created_utc=now(), player=player.name, arch="windows-x64", fixture=args.fixture, purpose="local-validation", demo_scope="not-verified", files={}, **details)  # 배포와 런타임 검증을 분리한 기록
    temporary = ARCHIVES / (".pack-" + uuid.uuid4().hex + ".tmp")  # 처리 중 실패해도 기존 ZIP을 보존하는 임시 파일
    temporary_checksum = temporary.with_suffix(".sha256.tmp")  # 실제 ZIP과 함께 게시할 임시 지문
    try:  # 디스크에 모든 데이터와 지문이 저장될 때만 배포 후보로 표시
        with zipfile.ZipFile(temporary, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=3) as archive:  # 기존 파일의 덮어쓰기 없는 ZIP 작성
            for file in sources:  # 확인한 플레이어 데이터만 패키지에 쓰기
                name = file.relative_to(player.parent).as_posix()  # 사용자 개인 경로를 보관하지 않는 ZIP 경로
                relative_parts(name)  # 실제 추출에도 안전하게 쓸 수 있는 파일 이름 확인
                require(name.casefold() not in (MANIFEST, MARKER, "steam_appid.txt"), f"패키지 메타 또는 개발 App ID와 겹치는 파일 {name}")  # 사용하지 않을 플랫폼 개발 설정의 혼입 차단
                with file.open("rb") as source, archive.open(name, "w", force_zip64=True) as destination:  # 데이터와 동시에 확인값 기록
                    manifest["files"][name] = measure_stream(source, destination)  # 작성된 ZIP의 실제 콘텐츠를 식별할 지문
            require(sources == list(collect(player.parent, ignore_debug=True)) and all(initial[file] == (file.stat().st_size, file.stat().st_mtime_ns) for file in sources), "패키징 도중 입력 빌드가 변경됐습니다")  # 루트에서 플레이어를 재빌드하면 섞인 결과 생성 차단
            require(all(info == measure(player.parent.joinpath(*relative_parts(name))) for name, info in manifest["files"].items()), "패키징 중 원본과 ZIP 내용이 달라졌습니다")  # 작성 완료한 실제 SHA-256과 당시 빌드 재대조
            require(details == inspect_player(player, args.expect_data, args.candidate), "패키징 중 빌드의 설정이나 데이터가 달라졌습니다")  # 기록된 빌드 프로필이 아카이브와 같이 움직이는지 확인
            archive.writestr(MANIFEST, json.dumps(manifest, ensure_ascii=False, indent=2) + "\n")  # 각 단계에서 다시 확인할 레코드 포함
        report = dict(file=path.name, **measure(temporary))  # 실제 완성 시점 ZIP의 확인값
        write_new(temporary_checksum, report)  # 두 파일 모두 끝났을 때 최종 이름으로 이동
        temporary_checksum.rename(checksum_path)  # 다른 실행이 먼저 이 이름에 기록했는지 확인
        try:  # 유효 지문이 있을 때만 최종 ZIP을 이동
            temporary.rename(path)  # 정적 검증이 끝난 파일만 최종 이름으로 변경
        except OSError:  # 최종 이동 실패 시 이번에만 쓴 지문 정리
            checksum_path.unlink()  # 기존 배포본의 확인값을 덮어쓰지 않은 상태로 복구
            raise  # 실제 실패와 종료 값을 보존
    finally:  # 실패하면 격리 폴더 안의 직접 만든 임시 파일 정리
        temporary.unlink(missing_ok=True)  # 기존 ZIP과 실제 빌드 폴더에 영향 없는 정리
        temporary_checksum.unlink(missing_ok=True)  # 중간에 남은 지문 파일만 정리
    print(f"로컬 ZIP 작성 완료 {path.name} {report['sha256']}")  # 완료된 파일의 경로와 지문 출력


def check_manifest(manifest):  # 압축에 포함된 도구 메타의 구조와 파일 이름 검증
    require(manifest.get("schema") == 1 and manifest.get("arch") == "windows-x64" and manifest.get("purpose") == "local-validation", "지원하지 않는 배포 메타")  # 현재 도구가 만든 로컬 패키지 형식인지 확인
    files = manifest["files"]  # name 과 실제 지문을 저장한 목록
    require(manifest["player"] in files and "UnityPlayer.dll" in files and all(valid_segment(manifest[key]) for key in ("company", "product", "player")), "플레이어 및 프로필 메타 확인 실패")  # 기본 실행과 프로필의 위치 제한
    folded = set()  # Windows 대소문자를 구분하지 않는 파일 이름 검사
    for name, entry in files.items():  # 모든 파일 이름과 지문 구조 확인
        relative_parts(name)  # ZIP과 설치 루트 안에 머무르는 경로 검증
        key = name.casefold()  # 대소문자만 바꾼 파일의 중복을 방지
        require(key not in folded and key not in (MANIFEST, MARKER) and isinstance(entry["bytes"], int) and entry["bytes"] >= 0 and bool(re.fullmatch(r"[0-9a-f]{64}", entry["sha256"])), "중복 파일 또는 잘못된 지문 " + name)  # 설치 경로 충돌과 해시 형식 검증
        folded.add(key)  # 다음 파일과 비교용으로 현재 위치 기록


def remove_install_path(path):  # 실제 생성한 바로 아래 설치 폴더만 정리
    require(path.resolve() == path and path.parent == INSTALLS and INSTALLS.resolve() == INSTALLS and path != INSTALLS, f"제거 대상이 격리 설치 폴더를 벗어남 {path}")  # 재귀 삭제 전 실제 절대 위치 확인
    list(collect(path))  # 삭제 대상 내부에 외부로 이어지는 링크가 없는지 확인
    shutil.rmtree(path)  # 확인한 폴더의 기존 로컬 설치 파일만 제거


def install(args):  # 보관한 ZIP을 새로운 격리 경로에 풀고 한 건씩 검증
    path = record_path(INSTALLS, args.id)  # 설치 도구가 관리하는 전용 실제 경로
    require(not path.exists(), f"이미 설치된 ID {args.id}")  # 다른 설치나 사용자의 기존 폴더를 덮어쓰지 않음
    expected = read_object(args.archive.with_suffix(".sha256.json"))  # ZIP 생성에서 기록한 전송 지문
    require({"file": args.archive.name, **measure(args.archive)} == expected, "ZIP 파일과 보관된 SHA-256 불일치")  # 다른 ZIP을 압축 해제하지 않도록 먼저 확인
    temporary = INSTALLS / (".extract-" + uuid.uuid4().hex)  # 검증 전까지 실제 설치 이름에 나타나지 않는 폴더
    temporary.mkdir()  # 데이터를 풀 전용 스테이징 폴더 생성
    try:  # ZIP 항목과 실제 파일 전체를 정상 설치 전에 확인
        with zipfile.ZipFile(args.archive) as archive:  # 원본 압축 데이터에서 안전한 경로만 꺼냄
            entries = {entry.filename: entry for entry in archive.infolist()}  # 중복 이름과 예상하지 않은 내용 대조
            require(len(entries) == len(archive.infolist()) and MANIFEST in entries, "ZIP 파일 목록 중복 또는 매니페스트 누락")  # 매니페스트 이름을 다른 데이터로 바꾸는 경우 차단
            manifest = json.loads(archive.read(MANIFEST))  # 보관된 파일과 실제 설치 조건 조회
            check_manifest(manifest)  # 압축 내용의 경로와 지문 유효성 검증
            require(set(entries) == set(manifest["files"]) | {MANIFEST}, "ZIP과 매니페스트의 포함 파일 불일치")  # 등록되지 않은 파일이 빠짐없이 거절되는지 확인
            for name, info in manifest["files"].items():  # 실제 설치 대상 파일의 이름과 내용 대조
                entry = entries[name]  # 해당 파일의 압축 헤더 정보
                require(not entry.is_dir() and not stat.S_ISLNK(entry.external_attr >> 16) and entry.file_size == info["bytes"], f"일치하지 않는 파일 형식 또는 크기 {name}")  # ZIP의 특수 파일과 잘못된 크기 차단
                output = temporary.joinpath(*relative_parts(name))  # 안전한 폴더 내부 파일 경로 사용
                output.parent.mkdir(parents=True, exist_ok=True)  # 실제 게임이 읽을 하위 디렉터리 준비
                with archive.open(entry) as source, output.open("xb") as destination:  # ZIP 해제와 동시에 파일 지문 계산
                    require(measure_stream(source, destination) == info, f"설치 파일 SHA-256 불일치 {name}")  # 검증된 정확한 바이트만 스테이징에 남김
            write_new(temporary / MANIFEST, manifest)  # 설치에 포함된 파일 목록 보존
            write_new(temporary / MARKER, {"package_id": manifest["id"], "install_id": args.id, "archive_sha256": expected["sha256"], "manifest_sha256": measure(temporary / MANIFEST)["sha256"]})  # 확인한 설치만 이후 제거할 수 있는 표시
        require({"file": args.archive.name, **measure(args.archive)} == expected, "설치 도중 입력 ZIP이 교체됐습니다")  # 시작 이후 ZIP의 동일성 유지 확인
        temporary.rename(path)  # 검증이 끝난 깨끗한 폴더만 실제 설치로 바꿈
    finally:  # 실패한 스테이징은 확인한 폴더 안에서만 정리
        if temporary.exists():  # 예외 뒤에 임시 파일이 남았는지 확인
            remove_install_path(temporary)  # 실제 설치 대상과 무관한 작업 폴더 정리
    print(f"로컬 설치 확인 {args.id}")  # 직접 읽어 확인한 설치 ID 출력


def installed(path):  # 이 도구가 만든 설치와 파일 목록 확인
    require(path.is_dir() and all((path / name).is_file() and not is_link(path / name) for name in (MARKER, MANIFEST)), "확인된 로컬 설치 표시가 없습니다")  # 일반 설치 표시만 사용하여 외부 연결 파일 차단
    marker = read_object(path / MARKER)  # 아카이브와 설치 경로를 연결하는 표시
    manifest = read_object(path / MANIFEST)  # 원래 설치한 패키지의 실제 내용
    check_manifest(manifest)  # 설치 당시 지문의 구조 확인
    require(marker["package_id"] == manifest["id"] and marker["install_id"] == path.name and marker["manifest_sha256"] == measure(path / MANIFEST)["sha256"], "설치 표시 또는 패키지 매니페스트 불일치")  # 다른 경로의 폴더나 외부 수정으로 잘못 검사하는 경우 차단
    return marker, manifest  # 검증한 메타와 패키지 내용 반환


def uninstall(args):  # 테스트 설치의 패키지 파일만 포함된 폴더 제거
    path = record_path(INSTALLS, args.id)  # 요청한 설치 위치의 절대 경로
    _, manifest = installed(path)  # 이 도구가 생성한 설치인지 반드시 확인
    actual = {file.relative_to(path).as_posix() for file in collect(path)}  # 설치 뒤 사용자가 추가한 파일 확인
    require(actual <= set(manifest["files"]) | {MANIFEST, MARKER}, "설치에 패키지 외 파일이 있습니다. 사용자 파일을 옮긴 후 다시 실행하십시오")  # 게임 폴더에 직접 추가한 파일을 삭제하지 않도록 확인
    remove_install_path(path)  # 게임 설치 폴더만 정리하며 저장 위치에는 접근하지 않음
    print(f"격리 설치 제거 완료 {args.id}")  # 대상과 결과 출력


def windows_profile(company, product):  # Unity Windows 플레이어가 쓰는 프로필이 비어 있는지 확인
    require(sys.platform == "win32", "새 Windows 프로필 확인은 Windows에서만 실행할 수 있습니다")  # 다른 운영체제에서 검사했다는 기록 방지
    import winreg  # 현재 로그인 사용자의 PlayerPrefs 존재 여부만 확인
    shell = ctypes.windll.shell32  # Windows 사용자별 폴더 조회 함수
    ole = ctypes.windll.ole32  # Windows 함수가 할당한 경로의 메모리 반환
    folder = (ctypes.c_ubyte * 16).from_buffer_copy(uuid.UUID("A520A1A4-1780-4FF6-BD18-167343C5AF16").bytes_le)  # Unity Windows와 같은 FOLDERID_LocalAppDataLow의 이진 GUID
    pointer = ctypes.c_void_p()  # 반환할 Unicode 폴더명 포인터
    result = shell.SHGetKnownFolderPath(ctypes.byref(folder), 0x4000, None, ctypes.byref(pointer))  # 대상 경로 생성 없이 현재 프로필의 로컬 위치만 확인
    require(result == 0 and pointer.value, "Windows LocalLow의 실제 위치를 확인하지 못했습니다")  # 임의 위치에서 새 프로필이라고 선언하지 않음
    try:  # 실제 폴더 문자열과 Unity의 회사·제품 이름 조합
        data = Path(ctypes.wstring_at(pointer.value)) / company / product  # Unity Application.persistentDataPath의 현재 사용자 위치
    finally:  # 시스템 호출이 할당한 메모리를 반환
        ole.CoTaskMemFree(pointer)  # 다른 파일이나 레지스트리 값의 변경 없이 포인터 해제
    registry = False  # PlayerPrefs 위치에 기록이 있는지 추적
    for base in (r"Software", r"Software\AppDataLow\Software"):  # 일반 실행과 낮은 무결성 실행의 Windows 경로 확인
        try:  # 존재 여부만 검사하고 값은 읽지 않음
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, base + "\\" + company + "\\" + product):  # 현재 사용자 PlayerPrefs의 정확한 키
                registry = True  # 설치본을 실행하기 전 설정이 이미 존재함
        except FileNotFoundError:  # 해당 경로에 저장된 설정이 없는 경우
            continue  # 두 번째 Windows 경로도 동일하게 확인
    return {"persistent_location_exists": data.exists(), "campaign_saves_exist": (data / "CampaignSaves").exists(), "playerprefs_key_exists": registry}  # 개인 파일명과 설정값을 기록하지 않는 요약


def smoke(args):  # 실제 플레이어 실행 전후에 독립 로컬 증빙 수집
    path = record_path(INSTALLS, args.id)  # 확인을 수행할 설치 폴더
    evidence = record_path(EVIDENCE, args.evidence, ".json")  # 상태를 기록할 새 JSON 증빙
    require(not evidence.exists(), "이미 존재하는 스모크 증빙 ID")  # 앞선 검증을 덮어쓰지 않도록 검사
    marker, manifest = installed(path)  # 최초의 ZIP과 설치된 메타를 확인
    profile = windows_profile(manifest["company"], manifest["product"]) if args.fresh else None  # 요청한 경우에만 새 Windows 계정 여부 확인
    require(not args.fresh or not any(profile.values()), f"현재 계정은 해당 제품의 새 프로필 상태가 아닙니다 {profile}")  # 기존 사용자 저장 파일 및 설정에 접근하거나 삭제하지 않고 새 계정 요구
    actual = {file.relative_to(path).as_posix() for file in collect(path)}  # 실행 폴더의 추가 파일과 외부 연결 여부 확인
    require(actual == set(manifest["files"]) | {MANIFEST, MARKER}, "설치 파일 목록이 패키지와 다릅니다")  # 기록에 없는 플러그인이나 파일이 설치에 섞인 경우 실행 차단
    for name, expected in manifest["files"].items():  # 설치 무결성을 아카이브와 다시 대조
        file = path.joinpath(*relative_parts(name))  # 현재 설치 폴더 내부의 실제 파일
        require(file.is_file() and file.resolve().is_relative_to(path) and not is_link(file) and measure(file) == expected, "설치 파일 불일치 " + name)  # 변경되거나 이탈한 파일 실행 차단
    report = dict(date_utc=now(), install_id=args.id, package_id=manifest["id"], archive_sha256=marker["archive_sha256"], fixture=manifest["fixture"], payload_files=len(manifest["files"]), static_integrity="matched", profile=profile, launch="not_requested", ui="not_observed", demo_day_21="not_observed", save_handoff="not_observed")  # 바이트 확인과 실제 화면 관측을 분리한 결과
    if args.launch:  # 사용자가 실행을 명시한 경우에만 Windows 플레이어 열기
        require(sys.platform == "win32" and not manifest["fixture"] and 1 <= args.seconds <= 60, "실제 Windows 후보와 1~60초 관측 시간이 필요합니다")  # 테스트 fixture 실행과 무제한 대기 방지
        log = evidence.with_suffix(".player.log")  # 게임 설치 폴더 밖에 보관하는 플레이어 로그
        require(not log.exists(), "기존 플레이어 로그를 덮어쓸 수 없습니다")  # 같은 이름의 실제 실행 증빙 보존
        try:  # 부모 앱의 Unity 에디터와 무관한 설치 플레이어의 동작 확인
            process = subprocess.Popen([str(path / manifest["player"]), "-logFile", str(log)], cwd=path)  # 사용자가 직접 화면을 볼 수 있는 실행
            report["pid"] = process.pid  # 관측한 Windows 플레이어 프로세스
            try:  # 사용하기 전 종료하거나 지정한 관측시간 동안 살아 있는지 확인
                report["exit_code"] = process.wait(timeout=args.seconds)  # 실제 문제가 있는 초기 종료 코드 보존
                report["launch"] = "exited_during_observation"  # 창을 보았다고 주장하지 않고 실제 프로세스 결과 기록
            except subprocess.TimeoutExpired:  # 관측 창 동안 플레이어가 실행 중인 경우
                report["launch"] = "alive_after_observation"  # 플레이어가 살아 있다는 사실만 기록
        except OSError as error:  # 파일 실행권한이나 Windows 로드에서 실패한 경우
            report["launch"] = "start_failed"  # 사용자에게 실제 실행 실패 증빙으로 전달
            report["start_error"] = str(error)  # OS가 반환한 구체적인 원인 기록
        report["log"] = log.name if log.is_file() else None  # 실제 생성된 로그가 있을 때만 링크 기록
    write_new(evidence, report)  # 로컬 진단의 원본 증빙 저장
    print(f"스모크 증빙 저장 {evidence.name} / 실행 {report['launch']}")  # 실제 진행된 검증 범위 출력
    return 1 if report["launch"] in ("exited_during_observation", "start_failed") else 0  # 자동화에서 스타트업 종료나 실행 실패 감지


def main():  # 모든 동작을 사용자 명령과 명확하게 연결
    cli = argparse.ArgumentParser(description="Project Gamma 오프라인 Windows 패키지와 검증")  # 오프라인 작업 도구의 도움말
    commands = cli.add_subparsers(required=True, dest="command")  # 하나의 동작만 명시해서 실행
    pack = commands.add_parser("package", help="고정한 Windows 플레이어 ZIP과 SHA-256 작성")  # ZIP 생성 명령 설명
    pack.add_argument("player", type=Path)  # 입력할 Windows 실행 파일의 경로
    pack.add_argument("id")  # 로컬 ZIP의 안정적인 이름
    pack.add_argument("--expect-data", action="append", default=[])  # 포함돼야 할 추가 런타임 JSON 이름
    pack.add_argument("--candidate", action="store_true")  # 개발 연결 대기 플래그가 있는 빌드를 제외하고 후보 검사
    pack.add_argument("--fixture", action="store_true")  # 구조 검사 전용 후보를 절대 실행하지 않도록 표시
    pack.set_defaults(action=package)  # 이 명령을 패키징 함수에 연결
    add = commands.add_parser("install", help="깨끗한 로컬 폴더에 새 검증 설치")  # 설치 명령 설명
    add.add_argument("archive", type=Path)  # 이미 만든 ZIP 경로
    add.add_argument("id")  # 설치 폴더 ID
    add.set_defaults(action=install)  # 사용자 지정 설치 명령 연결
    test = commands.add_parser("smoke", help="파일 검증 및 선택한 경우 실제 플레이어 관측")  # 스모크 명령 설명
    test.add_argument("id")  # 읽을 설치 폴더 ID
    test.add_argument("evidence")  # 생성할 증빙의 새 ID
    test.add_argument("--fresh", action="store_true")  # 기존 제품 저장·설정이 없는 Windows 사용자에서만 확인
    test.add_argument("--launch", action="store_true")  # 옵트인으로 현재 플레이어 창 실제 실행
    test.add_argument("--seconds", type=int, default=10)  # Windows 프로세스가 살아있는지 관측할 시간
    test.set_defaults(action=smoke)  # 검증 동작에 명령 연결
    remove = commands.add_parser("uninstall", help="도구로 만든 설치 폴더를 제거하고 저장·설정 유지")  # 일반 제거 동작 설명
    remove.add_argument("id")  # 사용자가 명시한 설치 폴더 ID
    remove.set_defaults(action=uninstall)  # 정리 동작에 명령 연결
    args = cli.parse_args()  # 사용자 요청과 자료형 변환
    try:  # 사용자에게 검수 가능한 결과와 종료코드 전달
        return args.action(args) or 0  # 연결한 명령 호출과 정상 완료 코드
    except (OSError, ValueError, KeyError, zipfile.BadZipFile) as error:  # 경로·메타·압축이나 실제 데이터 오류 처리
        print(f"실패 {error}", file=sys.stderr)  # 자동화에 표시할 원인 전달
        return 1  # 실제 실패를 종료 코드에 반영


if __name__ == "__main__":  # 독립 실행시에만 로컬 파일을 처리
    raise SystemExit(main())  # 검증 결과를 호출 프로그램과 전산 도구에 전달
