using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 이동 가능 칸(MoveResult) 계산기.
///
/// ▶ 설계 원칙
///   - FoW(시야)와 완전히 분리 — 공격 가능 여부는 FogOfWarManager가 후처리.
///   - 속박(IsBound) 체크는 GameManager가 Calculate 호출 전에 처리.
///     (속박 기물에는 Calculate 자체를 호출하지 않음)
///   - 모든 메서드는 정적(static).
///
/// ▶ v1.3 변경
///   - CalcGradMove  : 앞·좌·우 3방향 → 상하좌우 4방향 (방향 개념 폐기)
///   - CalcMilitia   : 동일하게 상하좌우 4방향
///   - CalcTwinBlade : 직선 4방향 도약 → 8방향 도약 (대각 4 추가)
///   - CalcAssassin2 : 지그재그 대각 → 킹형 8방향 1칸 (자객)
///   - CalcSiegeRam  : 신규 — 공성추 이동 (상하좌우 직선 최대 2칸)
///   - CalcChainSoldier : 신규 — 사슬병 이동 (대각 직선 최대 2칸)
/// </summary>
public static class MoveCalculator
{
    // ── 결과 타입 ────────────────────────────────────────

    public enum CellRole { MoveOnly, CanCapture }

    public readonly struct MoveResult
    {
        public readonly int      Row;
        public readonly int      Col;
        public readonly CellRole Role;

        public MoveResult(int r, int c, CellRole role)
        {
            Row  = r;
            Col  = c;
            Role = role;
        }
    }

    // ── 방향 벡터 ────────────────────────────────────────

    private static readonly (int dr, int dc)[] CardinalDirs =
        { (1,0), (-1,0), (0,1), (0,-1) };

    private static readonly (int dr, int dc)[] DiagonalDirs =
        { (1,1), (1,-1), (-1,1), (-1,-1) };

    private static readonly (int dr, int dc)[] AllDirs =
        { (1,0), (-1,0), (0,1), (0,-1), (1,1), (1,-1), (-1,1), (-1,-1) };

    // ── 공개 진입점 ──────────────────────────────────────

    /// <summary>
    /// piece가 이동 가능한 칸 목록을 반환한다.
    /// ※ 속박된 기물(piece.IsBound)은 호출 측에서 걸러야 한다.
    /// </summary>
    public static List<MoveResult> Calculate(PieceBase piece)
    {
        return piece.Id switch
        {
            PieceId.Emperor       => CalcShortRange(piece, AllDirs, 1),
            PieceId.Cavalry       => CalcLinear(piece, CardinalDirs, piece.MoveRange),
            PieceId.Giant         => CalcGiant(piece),
            PieceId.Herald        => CalcHerald(piece),
            PieceId.LancerRider   => CalcLinear(piece, DiagonalDirs, piece.MoveRange),
            PieceId.Lancer        => CalcLancer(piece),
            PieceId.Cannon        => CalcCardinalShort(piece, 1),   // 포병: 상하좌우 1칸 이동
            PieceId.Assassin      => CalcAssassin(piece),
            PieceId.Archer        => CalcCardinalShort(piece, 1),   // 궁병: 상하좌우 1칸 이동
            PieceId.TwinBlade     => CalcTwinBlade(piece),          // v1.3: 8방향 도약
            PieceId.Assassin2     => CalcAssassin2(piece),          // v1.3: 킹형 8방향
            PieceId.Kamikaze      => CalcCardinalShort(piece, 1),   // 결사대: 상하좌우 1칸
            PieceId.Militia       => CalcCardinalShort(piece, 1),   // v1.3: 상하좌우 1칸
            PieceId.Shield        => CalcCardinalShort(piece, 1),   // 방패병: 상하좌우 1칸
            PieceId.SiegeRam      => CalcSiegeRam(piece),           // v1.3 신규
            PieceId.ChainSoldier  => CalcChainSoldier(piece),       // v1.3 신규
            _                     => new List<MoveResult>()
        };
    }

    // ════════════════════════════════════════════════════
    //  1. 단거리형 — 지정 방향 배열, maxDist 칸까지
    //     황제(AllDirs, 1), 등에서 사용
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcShortRange(
        PieceBase piece, (int dr, int dc)[] dirs, int maxDist)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;

        foreach (var (dr, dc) in dirs)
        {
            for (int step = 1; step <= maxDist; step++)
            {
                int nr = r + dr * step;
                int nc = c + dc * step;

                if (!board.IsInBounds(nr, nc) || board.IsWall(nr, nc)) break;
                if (board.HasAlly(nr, nc, piece.Team)) break;

                if (board.HasEnemy(nr, nc, piece.Team))
                {
                    results.Add(new MoveResult(nr, nc, CellRole.CanCapture));
                    break;
                }
                results.Add(new MoveResult(nr, nc, CellRole.MoveOnly));
            }
        }
        return results;
    }

    // ════════════════════════════════════════════════════
    //  2. 상하좌우 단거리형 — v1.3 기준 단거리형 기물 공통
    //     포병·궁병·결사대·방패병·민병 (상하좌우 maxDist칸)
    //
    //  ▶ v1.3 변경: 졸형(앞·좌·우) → 상하좌우 4방향 (방향 개념 폐기)
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcCardinalShort(PieceBase piece, int maxDist)
        => CalcShortRange(piece, CardinalDirs, maxDist);

    // ════════════════════════════════════════════════════
    //  3. 직선형 — 기마병(상하좌우), 창기병(대각)
    //     경로 위 기물·벽에서 직전 정지
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcLinear(
        PieceBase piece, (int dr, int dc)[] dirs, int maxDist)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;
        int limit   = maxDist > 0 ? maxDist : BoardManager.ROWS + BoardManager.COLS;

        foreach (var (dr, dc) in dirs)
        {
            for (int step = 1; step <= limit; step++)
            {
                int nr = r + dr * step;
                int nc = c + dc * step;

                if (!board.IsInBounds(nr, nc) || board.IsWall(nr, nc)) break;
                if (board.HasAlly(nr, nc, piece.Team)) break;

                if (board.HasEnemy(nr, nc, piece.Team))
                {
                    results.Add(new MoveResult(nr, nc, CellRole.CanCapture));
                    break;
                }
                results.Add(new MoveResult(nr, nc, CellRole.MoveOnly));
            }
        }
        return results;
    }

    // ════════════════════════════════════════════════════
    //  4. 창병 (Lancer) — L자 비도약형
    //     직선 2칸 + 직각 1칸. 경로 막히면 전체 불가.
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcLancer(PieceBase piece)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;

        (int sdr, int sdc, int tdr, int tdc)[] patterns =
        {
            ( 1, 0,  0,  1), ( 1, 0,  0, -1),
            (-1, 0,  0,  1), (-1, 0,  0, -1),
            ( 0, 1,  1,  0), ( 0, 1, -1,  0),
            ( 0,-1,  1,  0), ( 0,-1, -1,  0),
        };

        foreach (var (sdr, sdc, tdr, tdc) in patterns)
        {
            int mid1r = r + sdr,     mid1c = c + sdc;
            int mid2r = r + sdr * 2, mid2c = c + sdc * 2;

            if (!board.IsInBounds(mid1r, mid1c) || board.IsWall(mid1r, mid1c)) continue;
            if (board.HasPiece(mid1r, mid1c)) continue;
            if (!board.IsInBounds(mid2r, mid2c) || board.IsWall(mid2r, mid2c)) continue;
            if (board.HasPiece(mid2r, mid2c)) continue;

            int nr = mid2r + tdr, nc = mid2c + tdc;
            if (!board.IsInBounds(nr, nc) || board.IsWall(nr, nc)) continue;
            if (board.HasAlly(nr, nc, piece.Team)) continue;

            results.Add(board.HasEnemy(nr, nc, piece.Team)
                ? new MoveResult(nr, nc, CellRole.CanCapture)
                : new MoveResult(nr, nc, CellRole.MoveOnly));
        }
        return results;
    }

    // ════════════════════════════════════════════════════
    //  5. 암살병 (Assassin) — 도약형, 장기 象형
    //     직선 2칸 + 대각 1칸. 중간 칸 무시.
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcAssassin(PieceBase piece)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;

        (int dr, int dc)[] leapOffsets =
        {
            ( 2,  1), ( 2, -1), (-2,  1), (-2, -1),
            ( 1,  2), ( 1, -2), (-1,  2), (-1, -2),
        };

        foreach (var (dr, dc) in leapOffsets)
        {
            int nr = r + dr, nc = c + dc;
            if (!board.IsInBounds(nr, nc) || board.IsWall(nr, nc)) continue;
            if (board.HasAlly(nr, nc, piece.Team)) continue;

            results.Add(board.HasEnemy(nr, nc, piece.Team)
                ? new MoveResult(nr, nc, CellRole.CanCapture)
                : new MoveResult(nr, nc, CellRole.MoveOnly));
        }
        return results;
    }

    // ════════════════════════════════════════════════════
    //  6. 쌍검병 (TwinBlade) — 도약형, 8방향 +1칸
    //
    //  ▶ v1.3 변경: 직선 4방향 → 직선+대각 8방향 도약
    //    각 방향으로 1칸 건너뛰고 +1칸 착지.
    //    거리 1(인접) 칸은 착지 불가 — 사각지대.
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcTwinBlade(PieceBase piece)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;

        // 직선 4방향 + 대각 4방향 = 8방향, 각 +1칸 도약(거리 2)
        foreach (var (dr, dc) in AllDirs)
        {
            int nr = r + dr * 2;
            int nc = c + dc * 2;

            if (!board.IsInBounds(nr, nc) || board.IsWall(nr, nc)) continue;
            if (board.HasAlly(nr, nc, piece.Team)) continue;

            results.Add(board.HasEnemy(nr, nc, piece.Team)
                ? new MoveResult(nr, nc, CellRole.CanCapture)
                : new MoveResult(nr, nc, CellRole.MoveOnly));
        }
        return results;
    }

    // ════════════════════════════════════════════════════
    //  7. 자객 (Assassin2) — 킹형 8방향 1칸
    //
    //  ▶ v1.3 변경: 지그재그 대각 비도약형 → 인접 8방향 1칸
    //    시야는 1칸 유지 (규칙서 확정값).
    //    은신 중에는 이동 가능, 공격 불가 (GameManager가 처리).
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcAssassin2(PieceBase piece)
        => CalcShortRange(piece, AllDirs, 1);

    // ════════════════════════════════════════════════════
    //  8. 거인병 (Giant) — 2×2 특수
    //     상하좌우 1칸. 이동 방향 앞면 2칸 모두 비어야 이동 가능.
    //     기준 좌표 = 좌하단.
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcGiant(PieceBase piece)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;

        var directions = new[]
        {
            // (newBaseR, newBaseC, front1R, front1C, front2R, front2C)
            (r+1, c,   r+2, c,   r+2, c+1),  // 위
            (r-1, c,   r-1, c,   r-1, c+1),  // 아래
            (r,   c+1, r,   c+2, r+1, c+2),  // 우
            (r,   c-1, r,   c-1, r+1, c-1),  // 좌
        };

        foreach (var (nbr, nbc, f1r, f1c, f2r, f2c) in directions)
        {
            bool canMove = true;
            for (int dr = 0; dr < 2 && canMove; dr++)
            for (int dc = 0; dc < 2 && canMove; dc++)
                if (!board.IsInBounds(nbr+dr, nbc+dc) || board.IsWall(nbr+dr, nbc+dc))
                    canMove = false;

            if (!canMove) continue;
            if (!IsClearForGiant(board, f1r, f1c, piece)) continue;
            if (!IsClearForGiant(board, f2r, f2c, piece)) continue;

            results.Add(new MoveResult(nbr, nbc, CellRole.MoveOnly));
        }
        return results;
    }

    private static bool IsClearForGiant(BoardManager board, int r, int c, PieceBase giant)
    {
        if (!board.IsInBounds(r, c) || board.IsWall(r, c)) return false;
        var p = board.GetPiece(r, c);
        return p == null || p == giant;
    }

    // ════════════════════════════════════════════════════
    //  9. 전령 (Herald) — 교체형
    //     인접 8방향 아군 기물과 위치 교체.
    //     MoveOnly로 반환, GameManager가 교체 로직 수행.
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcHerald(PieceBase piece)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;

        foreach (var (dr, dc) in AllDirs)
        {
            int nr = r + dr, nc = c + dc;
            if (!board.IsInBounds(nr, nc)) continue;
            if (board.HasAlly(nr, nc, piece.Team))
                results.Add(new MoveResult(nr, nc, CellRole.MoveOnly));
        }
        return results;
    }

    // ════════════════════════════════════════════════════
    //  10. 공성추 (SiegeRam) — v1.3 신규, 이동→공격 유형
    //      이동: 상하좌우 직선 최대 2칸 (비도약, 경로 막히면 직전 정지)
    //
    //  ※ 공격(공성) 칸은 이동 후 GameManager가 별도로 계산.
    //     여기서는 이동 가능 칸만 반환.
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcSiegeRam(PieceBase piece)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;

        foreach (var (dr, dc) in CardinalDirs)
        {
            for (int step = 1; step <= 2; step++)
            {
                int nr = r + dr * step;
                int nc = c + dc * step;

                if (!board.IsInBounds(nr, nc) || board.IsWall(nr, nc)) break;
                if (board.HasAlly(nr, nc, piece.Team)) break;

                if (board.HasEnemy(nr, nc, piece.Team))
                {
                    results.Add(new MoveResult(nr, nc, CellRole.CanCapture));
                    break;
                }
                results.Add(new MoveResult(nr, nc, CellRole.MoveOnly));
            }
        }
        return results;
    }

    // ════════════════════════════════════════════════════
    //  11. 사슬병 (ChainSoldier) — v1.3 신규, 이동→속박 유형
    //      이동: 대각 직선 최대 2칸 (비도약, 경로 막히면 직전 정지)
    //
    //  ※ 속박 대상 칸은 이동 후 GameManager가 별도로 계산.
    //     여기서는 이동 가능 칸만 반환.
    // ════════════════════════════════════════════════════

    private static List<MoveResult> CalcChainSoldier(PieceBase piece)
    {
        var results = new List<MoveResult>();
        var board   = BoardManager.Instance;
        int r = piece.Row, c = piece.Col;

        foreach (var (dr, dc) in DiagonalDirs)
        {
            for (int step = 1; step <= 2; step++)
            {
                int nr = r + dr * step;
                int nc = c + dc * step;

                if (!board.IsInBounds(nr, nc) || board.IsWall(nr, nc)) break;
                if (board.HasAlly(nr, nc, piece.Team)) break;

                // 사슬병은 공격 없음 — 적이 있어도 이동 불가 (막힘)
                if (board.HasEnemy(nr, nc, piece.Team)) break;

                results.Add(new MoveResult(nr, nc, CellRole.MoveOnly));
            }
        }
        return results;
    }

    // ════════════════════════════════════════════════════
    //  유틸 — 직선 경로 차단 여부 (포병 공격 경로 등에 사용)
    // ════════════════════════════════════════════════════

    /// fromR/C → toR/C 직선 경로에 벽 또는 기물이 있으면 true.
    /// firstPiece: 경로 위 첫 번째 기물 (없으면 null).
    public static bool IsPathBlocked(
        int fromR, int fromC, int toR, int toC,
        Team myTeam, out PieceBase firstPiece)
    {
        firstPiece = null;
        var board  = BoardManager.Instance;

        int dr = System.Math.Sign(toR - fromR);
        int dc = System.Math.Sign(toC - fromC);
        int r  = fromR + dr;
        int c  = fromC + dc;

        while (r != toR || c != toC)
        {
            if (board.IsWall(r, c)) return true;
            if (board.HasPiece(r, c))
            {
                firstPiece = board.GetPiece(r, c);
                return true;
            }
            r += dr;
            c += dc;
        }
        return false;
    }

    /// 속박 가능 칸 반환 — 사슬병이 이동 후 직선(상하좌우) 1~2칸에서 계산.
    public static List<(int r, int c)> CalcBindTargets(PieceBase chainSoldier)
    {
        var results = new List<(int, int)>();
        var board   = BoardManager.Instance;
        int r = chainSoldier.Row, c = chainSoldier.Col;

        foreach (var (dr, dc) in CardinalDirs)
        {
            for (int step = 1; step <= 2; step++)
            {
                int nr = r + dr * step;
                int nc = c + dc * step;

                if (!board.IsInBounds(nr, nc) || board.IsWall(nr, nc)) break;

                if (board.HasEnemy(nr, nc, chainSoldier.Team))
                {
                    results.Add((nr, nc));
                    break; // 첫 번째 적만 속박 가능
                }

                if (board.HasAlly(nr, nc, chainSoldier.Team)) break;
            }
        }
        return results;
    }
}