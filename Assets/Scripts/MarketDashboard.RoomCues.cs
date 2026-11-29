using System.Collections.Generic; // 소품 조작과 기본 표시의 연결 목록
using UnityEngine; // 원본 배치 기준의 좌표 변환
using UnityEngine.EventSystems; // 현재 키보드 선택 조회
using UnityEngine.UI; // 실제 조작에 연결된 방 소품 버튼

namespace ProjectGamma.Market // 프로젝트 감마 시장 영역
{
    public sealed partial class MarketDashboard // 원본 방 아트 위의 상호작용 인식 표시
    {
        private readonly List<(Button Button, RoomInteractionGraphic Marker)> roomInteractionMarkers = new List<(Button Button, RoomInteractionGraphic Marker)>(); // 기존 이미지 버튼 하나에 대응하는 작은 표시
        private readonly Vector3[] roomCueCorners = new Vector3[4]; // 스프라이트와 초점 표시가 공유하는 네 모서리 좌표
        private RectTransform roomCueLayer; // 원본 방과 함께 이동하며 포인터 입력을 막지 않는 표시층
        private RoomInteractionGraphic roomPointerCue; // 포인터가 가리키는 소품의 모서리 표시
        private RoomInteractionGraphic roomKeyboardCue; // 키보드로 고른 소품의 연속 테두리

        private void BuildRoomCueLayer() // 원본 아트를 바꾸지 않고 그 위에 조작 표시 영역 추가
        {
            roomCueLayer = Block(roomContent, "Room interaction cues", 0, 0, roomContent.rect.width, roomContent.rect.height, Color.clear).rectTransform; // 실제 배치 기준과 같은 상호작용 전경
            var center = new Vector2(0.5f, 0.5f); // 아트와 함께 움직일 정중앙 기준점
            roomCueLayer.anchorMin = center; // 가로세로 캔버스 중앙의 최소 앵커
            roomCueLayer.anchorMax = center; // 아트가 가진 고정 디자인 크기 유지
            roomCueLayer.pivot = center; // 소품의 중심을 얻는 위치 기준
            roomCueLayer.anchoredPosition = Vector2.zero; // 기존 방 전체와 같은 위치
            roomKeyboardCue = CreateRoomCue("Keyboard focus outline", RoomCueShape.Focus, new Color32(149, 231, 255, 255)); // 색과 선으로 구별할 키보드 선택
            roomPointerCue = CreateRoomCue("Pointer corner brackets", RoomCueShape.Pointer, new Color32(255, 217, 124, 255)); // 색과 모서리로 구별할 마우스 안내
            roomKeyboardCue.gameObject.SetActive(false); // 실제 선택이 있을 때 처음 표시
            roomPointerCue.gameObject.SetActive(false); // 실제 포인터 위치가 있을 때만 표시
        }

        private RoomInteractionGraphic CreateRoomCue(string name, RoomCueShape shape, Color32 tint) // 실제 스프라이트를 다시 그리지 않는 작은 표시 생성
        {
            var cue = Place<RoomInteractionGraphic>(roomCueLayer, name, 0, 0, 0, 0); // 원본 소품과 독립된 그래픽 요소
            var center = new Vector2(0.5f, 0.5f); // 모양과 기존 소품을 한 좌표에서 다룰 중심
            cue.rectTransform.anchorMin = center; // 표시층의 가운데 기준
            cue.rectTransform.anchorMax = center; // 거리와 폭을 함께 기록할 앵커
            cue.rectTransform.pivot = center; // 소품 중심과 정확히 맞는 표시 기준점
            cue.raycastTarget = false; // 마우스가 그대로 원본 이미지 버튼에 닿도록 적용
            cue.SetShape(shape, tint); // 기본·마우스·키보드의 실제 모양 선택
            return cue; // 매 프레임 표시할 위치와 켜짐 상태의 참조
        }

        private void AddRoomInteractionCue(Button button) // 이미 동작이 연결된 소품에 한 개의 작은 표식 등록
        {
            var marker = CreateRoomCue(button.name + " interaction marker", RoomCueShape.Marker, new Color32(250, 205, 123, 220)); // 배경에 얹는 클릭 가능 소품의 작은 사각형
            var bounds = RoomCueBounds((RectTransform)button.transform); // 원본 스프라이트가 이미 차지하는 영역
            marker.rectTransform.sizeDelta = new Vector2(10f, 10f); // 조작을 알려 주면서 작은 소품을 가리지 않는 크기
            marker.rectTransform.anchoredPosition = new Vector2(bounds.max.x - 8f, bounds.max.y - 8f); // 물건의 오른쪽 위 안쪽이 겹치지 않는 위치
            roomInteractionMarkers.Add((button, marker)); // 잠긴 소품과 가리킨 소품을 표시할 연결 목록
        }

        private Bounds RoomCueBounds(RectTransform target) // 현재 원본 소품의 실제 모서리를 설명 표시의 좌표로 변환
        {
            target.GetWorldCorners(roomCueCorners); // 포인터가 들어오는 원본의 네 모서리 획득
            var local = roomCueLayer.InverseTransformPoint(roomCueCorners[0]); // 캔버스 배율을 제거한 기준 모서리
            var result = new Bounds(local, Vector3.zero); // 시작점의 빈 사각형 크기
            for (var index = 1; index < roomCueCorners.Length; index++) // 기울거나 이동한 나머지 세 모서리 순회
            {
                result.Encapsulate(roomCueLayer.InverseTransformPoint(roomCueCorners[index])); // 전체 실제 이미지가 속하는 축 정렬 영역
            }
            return result; // 사용 가능한 소품의 위·아래·좌우 계산 결과
        }

        private void LateUpdate() // 화면 전환과 현재 선택 처리 이후 원래 아트 위의 표시 갱신
        {
            RefreshEffectAudio(); // 방과 투자 화면에서 모두 실제 프레임의 효과음 처리
            RefreshMusicAudio(); // 화면 전환과 공개된 장의 배경음 처리
            if (roomCueLayer == null) // 방이 없는 씬도 같은 대시보드를 사용하는지 확인
            {
                return; // 투자 전용 화면에서는 방 표시 접근 생략
            }
            var visible = showingRoom && roomControlsInput.interactable && (saveOverlay == null || !saveOverlay.gameObject.activeSelf); // 방 소품을 조작할 수 있는 전경 화면 확인
            SetRoomCueVisible(roomCueLayer.gameObject, visible); // 다른 화면에서 조작할 수 있는 것처럼 보이는 표시 숨김
            if (!visible) // 화면이 닫힌 동안 선택과 좌표 갱신이 필요한지 확인
            {
                return; // 가려진 배경의 정점과 위치를 다시 그리지 않음
            }
            var focus = RoomInteractionTarget(EventSystem.current?.currentSelectedGameObject); // 실제 방에서 초점이 잡힌 이미지 버튼
            var pointer = RoomInteractionTarget(roomHoveredObject); // 실제 클릭 가능한 포인터 위치의 이미지 버튼
            DrawRoomOutline(roomKeyboardCue, focus, 4f); // 확실히 구분되는 연속 키보드 윤곽
            DrawRoomOutline(roomPointerCue, pointer == focus ? null : pointer, 1.5f); // 같은 소품이면 더 선명한 키보드 테두리 우선
            foreach (var entry in roomInteractionMarkers) // 조작하지 않는 다른 소품의 작은 위치 표시
            {
                var button = entry.Button; // 이미 원본 소품에서 생성한 실제 클릭 영역
                SetRoomCueVisible(entry.Marker.gameObject, button.IsInteractable() && button != focus && button != pointer); // 비활성 및 활성 윤곽과 중복되는 표식 숨김
            }
        }

        private Button RoomInteractionTarget(GameObject source) // UI의 현재 선택을 기존 방 소품으로 제한
        {
            var button = source != null && roomObjectHints.ContainsKey(source) ? source.GetComponent<Button>() : null; // 모달과 HUD가 아닌 실제 등록 이미지 검사
            return button != null && button.IsInteractable() ? button : null; // 사용할 수 있는 원래 소품만 강조
        }

        private void DrawRoomOutline(RoomInteractionGraphic cue, Button target, float padding) // 현재 대상의 실제 클릭 위치에 맞춘 윤곽
        {
            SetRoomCueVisible(cue.gameObject, target != null); // 포인터 또는 초점이 떠났을 때 안내 숨김
            if (target == null) // 이미 보이지 않는 표시의 위치 갱신 여부
            {
                return; // 다음 유효한 선택까지 이전 정점 유지
            }
            var bounds = RoomCueBounds((RectTransform)target.transform); // 소품의 실제 포인터 클릭 사각형
            cue.rectTransform.anchoredPosition = bounds.center; // 화면 비율과 원본 배치에 일치하는 중심
            cue.rectTransform.sizeDelta = (Vector2)bounds.size + Vector2.one * (padding * 2f); // 원본 안의 텍스트 대신 바깥쪽 여백에 조작 윤곽
        }

        private static void SetRoomCueVisible(GameObject cue, bool visible) // 실제 표시 상태가 바뀔 때만 그래픽 전환
        {
            if (cue.activeSelf != visible) // 프레임마다 같은 표시를 다시 활성화하지 않도록 확인
            {
                cue.SetActive(visible); // 실제 사용 가능 소품의 표시 상태 적용
            }
        }
    }
}
