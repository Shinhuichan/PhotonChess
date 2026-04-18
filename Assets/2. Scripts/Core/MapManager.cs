using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맵 시스템 싱글턴.
///
/// ▶ 담당 범위
///   1. 등록된 MapData 목록에서 무작위 1개 선정
///   2. BoardManager에 벽 적용
///   3. PlacementManager에 배치 가능 칸 주입 (자유형 HashSet)
///   4. 황제 2개를 맵 고정 위치에 자동 스폰 (PieceSpawner 사용)
///
/// ▶ Script Execution Order 권장
///   BoardRenderer(-10) → MapManager(-5) → PlacementManager(0)
/// </summary>
public class MapManager : SingletonBehaviour<MapManager>
{
    protected override bool IsDontDestroy() => false;

    // ── Inspector ────────────────────────────────────────

    [Header("맵 목록 (비어있으면 빈 보드로 진행)")]
    public List<MapData> maps = new();

    [Header("황제 데이터 (PieceData ScriptableObject)")]
    public PieceData emperorData;   // ← 프리팹 없이 PieceData만 연결

    // ── 현재 맵 ──────────────────────────────────────────

    public MapData CurrentMap { get; private set; }

    // ── 생명주기 ─────────────────────────────────────────

    void Start()
    {
        SelectAndApplyMap();
        SpawnEmperors();
    }

    // ── 맵 선정 & 적용 ───────────────────────────────────

    void SelectAndApplyMap()
    {
        if (maps == null || maps.Count == 0)
        {
            Debug.Log("[MapManager] 등록된 맵 없음 — 빈 보드로 진행");
            CurrentMap = null;
            PlacementManager.SetZoneFromMap(null);
            return;
        }

        CurrentMap = maps[Random.Range(0, maps.Count)];

        BoardManager.Instance.ClearWalls();
        foreach (var cell in CurrentMap.wallCells)
            BoardManager.Instance.SetWall(cell.x, cell.y);

        PlacementManager.SetZoneFromMap(CurrentMap);

        Debug.Log($"[MapManager] 맵: {CurrentMap.mapName} | " +
                  $"벽 {CurrentMap.wallCells.Count}개 | " +
                  $"P1배치 {CurrentMap.player1PlacementCells.Count}칸 | " +
                  $"P2배치 {CurrentMap.player2PlacementCells.Count}칸");
    }

    // ── 황제 자동 스폰 ───────────────────────────────────

    void SpawnEmperors()
    {
        if (emperorData == null)
        {
            Debug.LogWarning("[MapManager] emperorData 미설정 — 황제 스폰 건너뜀");
            return;
        }

        var pos1 = CurrentMap != null ? CurrentMap.emperor1Pos : new Vector2Int(1,  7);
        var pos2 = CurrentMap != null ? CurrentMap.emperor2Pos : new Vector2Int(13, 7);

        SpawnEmperor(Team.Player1, pos1);
        SpawnEmperor(Team.Player2, pos2);
    }

    void SpawnEmperor(Team team, Vector2Int pos)
    {
        int r = pos.x, c = pos.y;
        var board = BoardManager.Instance;

        if (!board.IsInBounds(r, c) || board.IsWall(r, c))
        {
            Debug.LogWarning($"[MapManager] 황제({team}) 위치 ({r},{c}) 오류 — 스킵");
            return;
        }

        // PieceSpawner로 생성 — 프리팹 불필요
        var piece = PieceSpawner.Spawn(emperorData, team, r, c);
        piece.gameObject.name = $"Emperor_{team}";
        board.PlacePiece(piece, r, c);

        Debug.Log($"[MapManager] {team} 황제 → ({r},{c}) 자동 배치");
    }

    // ── 공성: 벽 파괴 ────────────────────────────────────

    public void DestroyWall(int r, int c)
    {
        var board = BoardManager.Instance;
        if (!board.IsWall(r, c)) return;
        board.ClearWall(r, c);
        BoardRenderer.I.SetCellColor(r, c, BoardRenderer.I.colorEmpty);
        Debug.Log($"[MapManager] 벽 파괴: ({r},{c})");
    }
}