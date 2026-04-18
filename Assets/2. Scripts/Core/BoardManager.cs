using UnityEngine;

/// <summary>
/// 15×15 보드의 지형(CellType)과 기물 점유(PieceBase)를 관리하는 싱글턴.
/// 순수 데이터 레이어 — 렌더링·이동 판정은 각각 BoardRenderer·MoveCalculator가 담당.
/// </summary>
public class BoardManager : MonoBehaviour
{
    public static BoardManager Instance { get; private set; }

    public const int ROWS = 15;
    public const int COLS = 15;

    private CellType[,]  cellTypes = new CellType[ROWS, COLS];
    private PieceBase[,] pieceMap  = new PieceBase[ROWS, COLS];

    // ── 초기화 ──────────────────────────────────────────

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        InitBoard();
    }

    void InitBoard()
    {
        for (int r = 0; r < ROWS; r++)
            for (int c = 0; c < COLS; c++)
                cellTypes[r, c] = CellType.Empty;
    }

    // ── 지형 접근자 ──────────────────────────────────────

    public CellType GetCell(int r, int c)  => cellTypes[r, c];
    public bool IsInBounds(int r, int c)   => r >= 0 && r < ROWS && c >= 0 && c < COLS;
    public bool IsWall(int r, int c)       => IsInBounds(r, c) && cellTypes[r, c] == CellType.Wall;

    // ── 기물 접근자 ──────────────────────────────────────

    public bool IsEmpty(int r, int c) =>
        IsInBounds(r, c) && cellTypes[r, c] == CellType.Empty && pieceMap[r, c] == null;

    public bool      HasPiece(int r, int c) => IsInBounds(r, c) && pieceMap[r, c] != null;
    public PieceBase GetPiece(int r, int c) => IsInBounds(r, c) ? pieceMap[r, c] : null;

    public Team GetTeamAt(int r, int c)
    {
        var p = GetPiece(r, c);
        return p != null ? p.Team : Team.None;
    }

    public bool HasEnemy(int r, int c, Team myTeam) =>
        HasPiece(r, c) && GetTeamAt(r, c) != myTeam;

    public bool HasAlly(int r, int c, Team myTeam) =>
        HasPiece(r, c) && GetTeamAt(r, c) == myTeam;

    // ── 지형 변경 ────────────────────────────────────────

    public void SetWall(int r, int c)
    {
        if (IsInBounds(r, c)) cellTypes[r, c] = CellType.Wall;
    }

    /// 벽 → 평지 전환 (공성 공격으로 벽 파괴 시 MapManager가 호출)
    public void ClearWall(int r, int c)
    {
        if (IsInBounds(r, c) && cellTypes[r, c] == CellType.Wall)
            cellTypes[r, c] = CellType.Empty;
    }

    /// 보드 전체 벽 제거 (MapManager가 새 맵 적용 전 호출)
    public void ClearWalls()
    {
        for (int r = 0; r < ROWS; r++)
            for (int c = 0; c < COLS; c++)
                if (cellTypes[r, c] == CellType.Wall)
                    cellTypes[r, c] = CellType.Empty;
    }

    // ── 기물 배치·제거·이동 ──────────────────────────────

    public void PlacePiece(PieceBase piece, int r, int c)
    {
        if (!IsInBounds(r, c)) return;
        pieceMap[r, c] = piece;
        piece.SetPosition(r, c);
    }

    /// 거인병 전용 — 기준 좌표(좌하단)에서 2×2 전체 등록
    public void PlaceGiant(PieceBase giant, int r, int c)
    {
        for (int dr = 0; dr < 2; dr++)
            for (int dc = 0; dc < 2; dc++)
                if (IsInBounds(r + dr, c + dc))
                    pieceMap[r + dr, c + dc] = giant;
        giant.SetPosition(r, c);
    }

    public void RemovePiece(int r, int c)
    {
        if (IsInBounds(r, c)) pieceMap[r, c] = null;
    }

    /// 거인병 전용 제거
    public void RemoveGiant(int r, int c)
    {
        for (int dr = 0; dr < 2; dr++)
            for (int dc = 0; dc < 2; dc++)
                RemovePiece(r + dr, c + dc);
    }

    public void MovePiece(int fromR, int fromC, int toR, int toC)
    {
        if (!IsInBounds(fromR, fromC) || !IsInBounds(toR, toC)) return;
        var piece = pieceMap[fromR, fromC];
        pieceMap[toR,   toC]   = piece;
        pieceMap[fromR, fromC] = null;
        piece?.SetPosition(toR, toC);
    }

    // ── 디버그 ───────────────────────────────────────────

    public void DebugPrintBoard()
    {
        var sb = new System.Text.StringBuilder();
        for (int r = ROWS - 1; r >= 0; r--)
        {
            for (int c = 0; c < COLS; c++)
            {
                if      (cellTypes[r, c] == CellType.Wall) sb.Append("■ ");
                else if (pieceMap[r, c] != null)            sb.Append("P  ");
                else                                         sb.Append("□ ");
            }
            sb.AppendLine();
        }
        Debug.Log(sb.ToString());
    }
}