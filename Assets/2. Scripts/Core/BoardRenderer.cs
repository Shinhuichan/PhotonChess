using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 15×15 보드 렌더링 담당.
///
/// ▶ 색상 우선순위 (높을수록 위에 그려짐)
///   Selected > Capture > Move > Placement > FoW > Empty/Wall
/// </summary>
public class BoardRenderer : SingletonBehaviour<BoardRenderer>
{
    protected override bool IsDontDestroy() => false;

    // ── Inspector ────────────────────────────────────────

    [Header("셀 설정")]
    public GameObject cellPrefab;
    public float cellSize = 1.0f;
    public float cellGap  = 0.05f;

    [Header("기본 색상")]
    public Color colorEmpty     = new Color(0.93f, 0.91f, 0.84f);
    public Color colorWall      = new Color(0.27f, 0.27f, 0.25f);

    [Header("하이라이트 색상")]
    public Color colorSelected  = new Color(0.47f, 0.62f, 0.93f);
    public Color colorMove      = new Color(0.38f, 0.78f, 0.56f);
    public Color colorCapture   = new Color(0.88f, 0.35f, 0.35f);
    public Color colorPlacement = new Color(0.95f, 0.85f, 0.40f);

    [Header("FoW 색상")]
    public Color colorFog   = new Color(0.10f, 0.10f, 0.12f, 0.75f);
    public Color colorEnemy = new Color(0.90f, 0.55f, 0.20f);

    // ── 내부 상태 ────────────────────────────────────────

    // ROWS/COLS가 const이므로 배열 선언은 런타임에 동적으로 처리
    private GameObject[,]     cellObjects;
    private SpriteRenderer[,] cellRenderers;
    private readonly List<(int r, int c)> _highlighted = new();

    // ── 초기화 ──────────────────────────────────────────

    void Start()
    {
        cellObjects   = new GameObject[BoardManager.ROWS, BoardManager.COLS];
        cellRenderers = new SpriteRenderer[BoardManager.ROWS, BoardManager.COLS];
        GenerateBoard();
        RefreshColors();
    }

    void GenerateBoard()
    {
        float step    = cellSize + cellGap;
        float offsetX = -(BoardManager.COLS - 1) * step * 0.5f;
        float offsetY = -(BoardManager.ROWS - 1) * step * 0.5f;

        for (int r = 0; r < BoardManager.ROWS; r++)
        for (int c = 0; c < BoardManager.COLS; c++)
        {
            float x = offsetX + c * step;
            float y = offsetY + r * step;

            var cell = Instantiate(cellPrefab,
                new Vector3(x, y, 0f), Quaternion.identity, transform);
            cell.name = $"Cell_{r}_{c}";
            cell.transform.localScale = Vector3.one * cellSize;

            var handler = cell.AddComponent<CellClickHandler>();
            handler.Init(r, c);

            cellObjects[r, c]   = cell;
            cellRenderers[r, c] = cell.GetComponent<SpriteRenderer>();
        }
    }

    // ── 기본 색상 ────────────────────────────────────────

    public void RefreshColors()
    {
        var board = BoardManager.Instance;
        for (int r = 0; r < BoardManager.ROWS; r++)
        for (int c = 0; c < BoardManager.COLS; c++)
            SetCellColor(r, c, board.IsWall(r, c) ? colorWall : colorEmpty);
    }

    public void SetCellColor(int r, int c, Color color)
    {
        if (cellRenderers[r, c] != null)
            cellRenderers[r, c].color = color;
    }

    // ── FoW 레이어 ───────────────────────────────────────

    public void ApplyFogLayer(Team localTeam)
    {
        var fow   = FogOfWarManager.I;
        var board = BoardManager.Instance;
        for (int r = 0; r < BoardManager.ROWS; r++)
        for (int c = 0; c < BoardManager.COLS; c++)
        {
            if (board.IsWall(r, c)) continue;
            if (!fow.IsVisible(localTeam, r, c))
                SetCellColor(r, c, colorFog);
        }
    }

    public void RefreshWithFog(Team localTeam)
    {
        RefreshColors();
        ApplyFogLayer(localTeam);
    }

    // ── 하이라이트 ───────────────────────────────────────

    public void ShowMoveHighlights(List<MoveCalculator.MoveResult> moves)
    {
        ClearHighlights();
        foreach (var m in moves)
        {
            SetCellColor(m.Row, m.Col,
                m.Role == MoveCalculator.CellRole.CanCapture ? colorCapture : colorMove);
            _highlighted.Add((m.Row, m.Col));
        }
    }

    /// 배치 가능 진영 영역 표시 — HashSet 기반 자유형 지원
    public void ShowPlacementZone(Team team)
    {
        ClearHighlights();
        var zone = PlacementManager.GetPlacementCells(team);
        var board = BoardManager.Instance;

        foreach (var v in zone)
        {
            int r = v.x, c = v.y;
            if (board.IsEmpty(r, c))
            {
                SetCellColor(r, c, colorPlacement);
                _highlighted.Add((r, c));
            }
        }
    }

    public void ShowHighlights(List<(int r, int c)> cells)
    {
        ClearHighlights();
        foreach (var (r, c) in cells)
        {
            SetCellColor(r, c, colorMove);
            _highlighted.Add((r, c));
        }
    }

    public void ClearHighlights()
    {
        var board = BoardManager.Instance;
        foreach (var (r, c) in _highlighted)
            SetCellColor(r, c, board.IsWall(r, c) ? colorWall : colorEmpty);
        _highlighted.Clear();
    }

    public void SetSelected(int r, int c) => SetCellColor(r, c, colorSelected);

    // ── 월드 좌표 변환 ───────────────────────────────────

    public Vector3 GetWorldPos(int r, int c)
    {
        float step    = cellSize + cellGap;
        float offsetX = -(BoardManager.COLS - 1) * step * 0.5f;
        float offsetY = -(BoardManager.ROWS - 1) * step * 0.5f;
        return new Vector3(offsetX + c * step, offsetY + r * step, 0f);
    }

    public (int r, int c) WorldToGrid(Vector3 worldPos)
    {
        float step    = cellSize + cellGap;
        float offsetX = -(BoardManager.COLS - 1) * step * 0.5f;
        float offsetY = -(BoardManager.ROWS - 1) * step * 0.5f;

        int c = Mathf.RoundToInt((worldPos.x - offsetX) / step);
        int r = Mathf.RoundToInt((worldPos.y - offsetY) / step);

        if (!BoardManager.Instance.IsInBounds(r, c)) return (-1, -1);
        return (r, c);
    }
}