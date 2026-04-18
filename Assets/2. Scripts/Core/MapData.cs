using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵 1개의 데이터를 담는 ScriptableObject.
///
/// ▶ Unity 에디터에서 만드는 법
///   Project 패널 우클릭 → Create → Game → Map Data
///   에디터 도구로 생성한 Vector2Int 목록을 Inspector에 붙여넣기.
///
/// ▶ 좌표 규칙
///   r = 행 (0 = 보드 하단, 14 = 상단)  /  c = 열 (0 = 좌, 14 = 우)
///   보드 크기: 15 × 15
///
/// ▶ v2 변경 (12×12 → 15×15, 자유형 배치 영역)
///   - player1RowMin/Max, player2RowMin/Max 제거
///   - player1PlacementCells, player2PlacementCells 로 대체
///     → 칸 단위로 자유롭게 지정. 사각형이 아닌 형태도 가능.
/// </summary>
[CreateAssetMenu(fileName = "MapData_", menuName = "Game/Map Data")]
public class MapData : ScriptableObject
{
    [Header("맵 기본 정보")]
    public string mapName = "기본 맵";

    [Header("벽 좌표 목록 (r, c)")]
    public List<Vector2Int> wallCells = new();

    [Header("P1 배치 가능 칸 목록 (자유형)")]
    [Tooltip("에디터 도구에서 그린 뒤 복사한 Vector2Int 목록을 붙여넣으세요.")]
    public List<Vector2Int> player1PlacementCells = new();

    [Header("P2 배치 가능 칸 목록 (자유형)")]
    public List<Vector2Int> player2PlacementCells = new();

    [Header("황제 고정 배치 위치")]
    public Vector2Int emperor1Pos = new(1,  7);   // Player1 황제 (하단)
    public Vector2Int emperor2Pos = new(13, 7);   // Player2 황제 (상단)
}