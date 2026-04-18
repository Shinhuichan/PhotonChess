using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 배치 페이즈 관리 싱글턴.
///
/// ▶ 전체 흐름
///   AuctionManager.EndAuction() → EnterPlacement(p1Hand, p2Hand, firstPlacer)
///   → 손패 스폰 → 드래그 배치 (firstPlacer부터 시작) → GameManager.StartBattle(battleFirst)
/// </summary>
public class PlacementManager : SingletonBehaviour<PlacementManager>
{
    protected override bool IsDontDestroy() => false;

    // ── 배치 가능 칸 집합 ────────────────────────────────

    private static readonly HashSet<Vector2Int> _p1Cells = new();
    private static readonly HashSet<Vector2Int> _p2Cells = new();

    public static IReadOnlyCollection<Vector2Int> GetPlacementCells(Team team) =>
        team == Team.Player1 ? _p1Cells : _p2Cells;

    public static void SetZoneFromMap(MapData map)
    {
        _p1Cells.Clear();
        _p2Cells.Clear();
        if (map == null) return;
        foreach (var v in map.player1PlacementCells) _p1Cells.Add(v);
        foreach (var v in map.player2PlacementCells) _p2Cells.Add(v);
    }

    // ── Inspector ────────────────────────────────────────

    [Header("기물 데이터")]
    public PieceDataTable pieceDataTable;

    [Header("임시 손패 (경매 페이즈 구현 전)")]
    [Tooltip("황제는 MapManager가 자동 배치합니다.")]
    public List<PieceData> player1Hand = new();
    public List<PieceData> player2Hand = new();

    // ── 내부 상태 ────────────────────────────────────────

    private readonly List<PieceData> _p1Remaining = new();
    private readonly List<PieceData> _p2Remaining = new();

    private struct DraggerEntry
    {
        public GameObject       Go;
        public PlacementDragger Dragger;
        public PieceBase        Piece;
        public bool             Placed;
    }
    private readonly List<DraggerEntry> _entries = new();

    private Team _currentTurn  = Team.Player1;
    private Team _battleFirst   = Team.Player1;  // 전투 선공 (경매 결과)
    private bool _p1Done;
    private bool _p2Done;

    // ── 생명주기 ─────────────────────────────────────────

    void Start()
    {
        // 임시 손패가 있으면 경매 없이 바로 시작 (테스트용)
        if (player1Hand.Count > 0 || player2Hand.Count > 0)
            StartCoroutine(StartNextFrame());
    }

    private IEnumerator StartNextFrame()
    {
        yield return null;
        EnterPlacement();
    }

    // ── 공개 API ─────────────────────────────────────────

    /// <summary>
    /// 배치 페이즈 시작.
    /// firstPlacer: 규칙서에서 "선 배치" 플레이어 (경매 나중 종료 = 선 배치).
    /// battleFirst: 전투 선공 플레이어 (경매 먼저 종료 = 선공).
    /// </summary>
    public void EnterPlacement(
        List<PieceData> p1Hand      = null,
        List<PieceData> p2Hand      = null,
        Team            firstPlacer = Team.Player1,
        Team            battleFirst = Team.Player1)
    {
        foreach (var e in _entries) if (e.Go != null) Destroy(e.Go);
        _entries.Clear();

        _p1Remaining.Clear();
        _p2Remaining.Clear();

        // 황제 자동 배치 → 손패에서 제외
        foreach (var d in (p1Hand ?? player1Hand))
            if (d.id != PieceId.Emperor) _p1Remaining.Add(d);
        foreach (var d in (p2Hand ?? player2Hand))
            if (d.id != PieceId.Emperor) _p2Remaining.Add(d);

        _p1Done      = _p1Remaining.Count == 0;
        _p2Done      = _p2Remaining.Count == 0;
        _currentTurn = firstPlacer;   // 선 배치 플레이어부터 시작
        _battleFirst  = battleFirst;

        SpawnHandPieces(Team.Player1);
        SpawnHandPieces(Team.Player2);
        RefreshInteractable();
        RefreshBoard();

        Debug.Log($"[PlacementManager] 배치 시작 — P1:{_p1Remaining.Count} P2:{_p2Remaining.Count} | 선배치:{firstPlacer} | 선공:{battleFirst}");
    }

    // ── 손패 스폰 ────────────────────────────────────────

    void SpawnHandPieces(Team team)
    {
        var hand = team == Team.Player1 ? _p1Remaining : _p2Remaining;
        if (hand.Count == 0) return;

        float step  = BoardRenderer.I.cellSize + BoardRenderer.I.cellGap;
        float baseX = team == Team.Player1
            ? -(BoardManager.COLS * step * 0.5f) - step * 1.5f
            :  (BoardManager.COLS * step * 0.5f) + step * 0.5f;

        for (int i = 0; i < hand.Count; i++)
        {
            var   data = hand[i];
            float y    = (i - (hand.Count - 1) * 0.5f) * step;

            var piece = PieceSpawner.Spawn(data, team, -1, -1);
            var go    = piece.gameObject;
            go.name   = $"Hand_{team}_{data.id}_{i}";
            go.transform.position = new Vector3(baseX, y, -0.1f);

            var dragger = go.AddComponent<PlacementDragger>();
            var cp = piece; var cd = dragger;
            dragger.OnDropped += (r, c) => OnPieceDropped(cp, cd, r, c);

            _entries.Add(new DraggerEntry { Go = go, Dragger = dragger, Piece = piece, Placed = false });
        }

        Debug.Log($"[PlacementManager] {team} 손패 {hand.Count}개 스폰");
    }

    // ── 드롭 처리 ────────────────────────────────────────

    void OnPieceDropped(PieceBase piece, PlacementDragger dragger, int r, int c)
    {
        if (piece.Team != _currentTurn) { dragger.ReturnToOrigin(); return; }

        if (!IsInZone(r, c, piece.Team))
        {
            dragger.ReturnToOrigin();
            Debug.Log($"[PlacementManager] ({r},{c})은 {piece.Team} 배치 영역이 아닙니다.");
            return;
        }

        var board = BoardManager.Instance;

        if (piece.Id == PieceId.Giant)
        {
            if (!CanPlaceGiant(r, c, piece.Team))
            {
                dragger.ReturnToOrigin();
                Debug.Log($"[PlacementManager] 거인병 배치 불가 ({r},{c})");
                return;
            }
            board.PlaceGiant(piece, r, c);
        }
        else
        {
            if (!board.IsEmpty(r, c))
            {
                dragger.ReturnToOrigin();
                Debug.Log($"[PlacementManager] ({r},{c}) 이미 점유됨");
                return;
            }
            board.PlacePiece(piece, r, c);
        }

        PieceSpawner.MoveToCell(piece, r, c);
        dragger.Interactable = false;
        RemoveFromHand(piece.Team, piece.Data);

        for (int idx = 0; idx < _entries.Count; idx++)
        {
            if (_entries[idx].Dragger == dragger)
            {
                var e = _entries[idx]; e.Placed = true; _entries[idx] = e; break;
            }
        }

        Debug.Log($"[PlacementManager] {piece.Team} {piece.Data.pieceName} → ({r},{c})");
        CheckDone();
        RefreshBoard();
    }

    // ── 완료 & 턴 교대 ───────────────────────────────────

    void CheckDone()
    {
        _p1Done = _p1Remaining.Count == 0;
        _p2Done = _p2Remaining.Count == 0;

        if (_p1Done && _p2Done)
        {
            Debug.Log("[PlacementManager] 배치 완료 → 전투 페이즈");
            for (int i = 0; i < _entries.Count; i++)
            {
                var d = _entries[i].Dragger;
                if (d != null) Destroy(d);
            }
            _entries.Clear();
            GameManager.I.StartBattle(_battleFirst);  // 선공 정보 전달
            return;
        }

        if (_currentTurn == Team.Player1)
            _currentTurn = _p2Done ? Team.Player1 : Team.Player2;
        else
            _currentTurn = _p1Done ? Team.Player2 : Team.Player1;

        RefreshInteractable();
        Debug.Log($"[PlacementManager] 배치 턴: {_currentTurn}");
    }

    // ── 상호작용 제어 ────────────────────────────────────

    void RefreshInteractable()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (e.Go == null || e.Dragger == null || e.Placed) continue;
            e.Dragger.Interactable = (e.Piece.Team == _currentTurn);
        }
    }

    // ── 진영 검증 ────────────────────────────────────────

    public static bool IsInZone(int r, int c, Team team)
    {
        if (!BoardManager.Instance.IsInBounds(r, c)) return false;
        if (BoardManager.Instance.IsWall(r, c))      return false;
        var cells = team == Team.Player1 ? _p1Cells : _p2Cells;
        if (cells.Count == 0) return true;
        return cells.Contains(new Vector2Int(r, c));
    }

    bool CanPlaceGiant(int r, int c, Team team)
    {
        var board = BoardManager.Instance;
        for (int dr = 0; dr < 2; dr++)
        for (int dc = 0; dc < 2; dc++)
        {
            int nr = r + dr, nc = c + dc;
            if (!IsInZone(nr, nc, team)) return false;
            if (!board.IsEmpty(nr, nc))  return false;
        }
        return true;
    }

    void RemoveFromHand(Team team, PieceData data)
        => (team == Team.Player1 ? _p1Remaining : _p2Remaining).Remove(data);

    // ── 보드 렌더 갱신 ───────────────────────────────────

    void RefreshBoard()
    {
        FogOfWarManager.I.RecalculateAll();
        BoardRenderer.I.RefreshWithFog(GameManager.I.localTeam);
        BoardRenderer.I.ShowPlacementZone(_currentTurn);
    }
}