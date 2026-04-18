using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 격자(Grid) 좌표 계산 유틸리티.
/// FogOfWarManager · MoveCalculator 등에서 공통으로 사용한다.
/// </summary>
public static class GridMath
{
    // ── 거리 ────────────────────────────────────────────

    /// 제곱 유클리드 거리 (sqrt 없음 — 범위 비교용)
    public static int Dist2(Vector2Int a, Vector2Int b)
    {
        int dx = a.x - b.x;
        int dy = a.y - b.y;
        return dx * dx + dy * dy;
    }

    /// 확장 메서드 버전
    public static int SquaredDistanceTo(this Vector2Int a, Vector2Int b)
    {
        int dx = a.x - b.x;
        int dy = a.y - b.y;
        return dx * dx + dy * dy;
    }

    /// 맨해튼 거리 (|dr| + |dc|)
    public static int Manhattan(int r1, int c1, int r2, int c2) =>
        Mathf.Abs(r1 - r2) + Mathf.Abs(c1 - c2);

    /// 체비쇼프 거리 — max(|dr|, |dc|). 8방향 1칸 범위 = 1.
    public static int Chebyshev(int r1, int c1, int r2, int c2) =>
        Mathf.Max(Mathf.Abs(r1 - r2), Mathf.Abs(c1 - c2));

    // ── 방향 판정 ────────────────────────────────────────

    /// 두 좌표가 같은 행·열·대각선 위에 있으면 true.
    /// 포병 공격 경로 검증, FoW 직선 레이 등에서 사용.
    public static bool IsAligned(int r1, int c1, int r2, int c2)
    {
        if (r1 == r2 || c1 == c2) return true;               // 직선
        return Mathf.Abs(r1 - r2) == Mathf.Abs(c1 - c2);    // 대각선
    }

    /// (fromR,fromC) → (toR,toC) 방향의 단위 벡터 (dr, dc).
    /// 정렬되지 않은 경우 (0,0) 반환.
    public static (int dr, int dc) Direction(int fromR, int fromC, int toR, int toC)
    {
        if (!IsAligned(fromR, fromC, toR, toC)) return (0, 0);
        return (System.Math.Sign(toR - fromR), System.Math.Sign(toC - fromC));
    }

    // ── 범위 열거 ────────────────────────────────────────

    /// 중심 (cr, cc)에서 반경 range 이내의 모든 칸을 반환.
    /// 거리 측정: 체비쇼프(8방향 균등) — 시야 범위 계산에 적합.
    /// includeSelf: 중심 칸 포함 여부.
    public static List<(int r, int c)> CellsInRange(
        int cr, int cc, int range, bool includeSelf = true)
    {
        var result = new List<(int, int)>();
        for (int dr = -range; dr <= range; dr++)
        for (int dc = -range; dc <= range; dc++)
        {
            if (!includeSelf && dr == 0 && dc == 0) continue;
            int nr = cr + dr;
            int nc = cc + dc;
            if (nr >= 0 && nr < BoardManager.ROWS &&
                nc >= 0 && nc < BoardManager.COLS)
                result.Add((nr, nc));
        }
        return result;
    }

    /// 중심에서 반경 range 이내 칸을 직접 순회하며 콜백 호출.
    /// List 할당 없이 처리하고 싶을 때 사용.
    public static void ForEachInRange(
        int cr, int cc, int range,
        System.Action<int, int> callback,
        bool includeSelf = true)
    {
        for (int dr = -range; dr <= range; dr++)
        for (int dc = -range; dc <= range; dc++)
        {
            if (!includeSelf && dr == 0 && dc == 0) continue;
            int nr = cr + dr;
            int nc = cc + dc;
            if (nr >= 0 && nr < BoardManager.ROWS &&
                nc >= 0 && nc < BoardManager.COLS)
                callback(nr, nc);
        }
    }

    // ── 경로 열거 ────────────────────────────────────────

    /// (fromR,fromC) → (toR,toC) 직선 경로 위의 칸들 (양 끝점 제외).
    /// 정렬되지 않은 좌표 쌍에는 빈 리스트 반환.
    public static List<(int r, int c)> CellsBetween(
        int fromR, int fromC, int toR, int toC)
    {
        var result = new List<(int, int)>();
        var (dr, dc) = Direction(fromR, fromC, toR, toC);
        if (dr == 0 && dc == 0) return result;

        int r = fromR + dr;
        int c = fromC + dc;
        while (r != toR || c != toC)
        {
            result.Add((r, c));
            r += dr;
            c += dc;
        }
        return result;
    }
}