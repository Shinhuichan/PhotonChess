using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 시야(Fog of War) 관리 싱글턴.
///
/// ▶ 설계 원칙
///   - 시야는 이동과 무관 — 오직 공격 가능 여부만 결정한다.
///   - 진영 공유: 아군 기물 중 하나라도 밝힌 칸은 전 아군이 공격 가능.
///   - 벽은 시야를 차단한다.
///   - 거리 측정: 체비쇼프(8방향 균등) — GridMath.ForEachInRange 활용.
/// </summary>
public class FogOfWarManager : SingletonBehaviour<FogOfWarManager>
{
    protected override bool IsDontDestroy() => false;

    // ── 내부 상태 ────────────────────────────────────────

    private readonly Dictionary<Team, bool[,]> _visMap = new()
    {
        { Team.Player1, new bool[BoardManager.ROWS, BoardManager.COLS] },
        { Team.Player2, new bool[BoardManager.ROWS, BoardManager.COLS] },
    };

    // ── 공개 API ─────────────────────────────────────────

    public void Recalculate(Team team)
    {
        if (!_visMap.TryGetValue(team, out var map)) return;

        for (int r = 0; r < BoardManager.ROWS; r++)
        for (int c = 0; c < BoardManager.COLS; c++)
            map[r, c] = false;

        var board = BoardManager.Instance;
        for (int r = 0; r < BoardManager.ROWS; r++)
        for (int c = 0; c < BoardManager.COLS; c++)
        {
            var piece = board.GetPiece(r, c);
            if (piece == null || piece.Team != team) continue;
            if (piece.Id == PieceId.Giant && (piece.Row != r || piece.Col != c)) continue;

            AddVision(map, r, c, piece.Data.visionRange);
        }
    }

    public void RecalculateAll()
    {
        Recalculate(Team.Player1);
        Recalculate(Team.Player2);
    }

    public bool IsVisible(Team team, int r, int c)
    {
        if (!_visMap.TryGetValue(team, out var map)) return false;
        if (!BoardManager.Instance.IsInBounds(r, c)) return false;
        return map[r, c];
    }

    public bool[,] GetVisibilityMap(Team team) =>
        _visMap.TryGetValue(team, out var map) ? map : null;

    public List<MoveCalculator.MoveResult> FilterByVision(
        Team team, List<MoveCalculator.MoveResult> moves)
    {
        var filtered = new List<MoveCalculator.MoveResult>(moves.Count);
        foreach (var m in moves)
        {
            if (m.Role == MoveCalculator.CellRole.CanCapture && !IsVisible(team, m.Row, m.Col))
                filtered.Add(new MoveCalculator.MoveResult(m.Row, m.Col, MoveCalculator.CellRole.MoveOnly));
            else
                filtered.Add(m);
        }
        return filtered;
    }

    // ── 내부 계산 ────────────────────────────────────────

    private void AddVision(bool[,] map, int pr, int pc, int range)
    {
        var board = BoardManager.Instance;

        GridMath.ForEachInRange(pr, pc, range, (nr, nc) =>
        {
            if (nr == pr && nc == pc) { map[nr, nc] = true; return; }
            if (board.IsWall(nr, nc)) return;
            if (HasWallBetween(pr, pc, nr, nc)) return;
            map[nr, nc] = true;
        });
    }

    /// <summary>
    /// (fromR,fromC) → (toR,toC) 경로 위에 벽이 있으면 true.
    ///
    /// ▶ 버그 수정 핵심
    ///   이전 구현: dr/dc 부호만으로 체비쇼프 스텝 → (2,1) 같은 경사 방향에서
    ///   r,c가 toR,toC에 절대 도달하지 못하는 무한루프 발생.
    ///
    ///   수정 방식: Bresenham 직선 근사.
    ///   격자 두 점 사이를 실수 직선으로 연결하고,
    ///   직선 위 각 격자 칸 중심을 순서대로 샘플링해서 벽을 검사한다.
    ///   dr=dc 인 대각선, dr=0/dc=0 인 직선, 그 외 경사 모두 올바르게 처리된다.
    /// </summary>
    private static bool HasWallBetween(int fromR, int fromC, int toR, int toC)
    {
        var board = BoardManager.Instance;

        int steps = Mathf.Max(Mathf.Abs(toR - fromR), Mathf.Abs(toC - fromC));
        if (steps <= 1) return false; // 인접 칸 — 경로 칸 없음

        for (int i = 1; i < steps; i++)
        {
            // 실수 직선 위 샘플 → 반올림으로 격자 좌표 획득
            float t  = (float)i / steps;
            int   nr = Mathf.RoundToInt(Mathf.Lerp(fromR, toR, t));
            int   nc = Mathf.RoundToInt(Mathf.Lerp(fromC, toC, t));

            if (board.IsWall(nr, nc)) return true;
        }
        return false;
    }
}