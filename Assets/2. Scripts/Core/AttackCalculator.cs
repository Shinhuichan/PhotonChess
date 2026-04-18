using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 이동≠공격 기물의 공격 가능 칸 계산기.
///
/// ▶ 대상 기물
///   - 포병  (Cannon)  : 포형 공격 — 다리 기물 너머 첫 번째 적/벽. 공성 가능.
///   - 궁병  (Archer)  : 원거리 — 직선·대각 2~3칸. 사각 1칸. 벽 차단.
///   - 거인병 (Giant)  : 방향 선택 광역 — 선택 방향 직선 3칸. 벽에서 양열 끊김.
///
/// ▶ 반환 타입 AttackResult
///   - CannonShot : 포병 공격 가능 칸 (다리 위치 포함)
///   - RangedShot : 궁병 공격 가능 칸
///   - GiantArea  : 거인병 광역 공격 가능 칸 목록 (방향별 2열)
///
/// ▶ FoW 연동
///   모든 공격은 시야 안 목표만 유효하다.
///   계산 결과에 FoW 필터링이 적용됨.
/// </summary>
public static class AttackCalculator
{
    // ── 결과 타입 ─────────────────────────────────────────

    public readonly struct AttackResult
    {
        public readonly int  Row;
        public readonly int  Col;
        public readonly bool IsSiege;     // 공성 공격 여부 (벽 파괴·거인병 제거 가능)
        public readonly int  BridgeRow;   // 포병 전용 — 다리 기물 위치 r (-1이면 해당 없음)
        public readonly int  BridgeCol;

        public AttackResult(int r, int c, bool siege = false, int br = -1, int bc = -1)
        {
            Row = r; Col = c; IsSiege = siege; BridgeRow = br; BridgeCol = bc;
        }
    }

    // ── 방향 벡터 ─────────────────────────────────────────

    private static readonly (int dr, int dc)[] CardinalDirs =
        { (1,0), (-1,0), (0,1), (0,-1) };

    private static readonly (int dr, int dc)[] AllDirs =
        { (1,0), (-1,0), (0,1), (0,-1), (1,1), (1,-1), (-1,1), (-1,-1) };

    // ── 공개 진입점 ───────────────────────────────────────

    /// piece의 공격 가능 칸 목록을 반환한다.
    /// FoW 필터링 포함.
    public static List<AttackResult> Calculate(PieceBase piece)
    {
        return piece.Id switch
        {
            PieceId.Cannon => CalcCannon(piece),
            PieceId.Archer => CalcArcher(piece),
            PieceId.Giant  => new List<AttackResult>(), // 거인병은 방향 선택 후 CalcGiantArea 호출
            _              => new List<AttackResult>()
        };
    }

    // ════════════════════════════════════════════════════
    //  포병 — 포형 공격
    //  직선 경로 위 첫 번째 기물(다리)을 넘어
    //  그 너머 첫 번째 적 기물 또는 벽을 공격.
    //  다리 기물과 목표 모두 시야 안이어야 함.
    //  벽에 의해 차단됨 (다리 이후 벽 → 공격 불가).
    //  공성 공격으로도 사용 가능 (isSiege = true).
    // ════════════════════════════════════════════════════

    public static List<AttackResult> CalcCannon(PieceBase cannon)
    {
        var results = new List<AttackResult>();
        var board   = BoardManager.Instance;
        var fow     = FogOfWarManager.I;
        int pr = cannon.Row, pc = cannon.Col;

        foreach (var (dr, dc) in CardinalDirs)
        {
            // 1단계: 다리 기물 탐색 (첫 번째 기물)
            PieceBase bridge    = null;
            int       bridgeR   = -1, bridgeC = -1;
            bool      wallFound = false;

            for (int step = 1; step < BoardManager.ROWS + BoardManager.COLS; step++)
            {
                int nr = pr + dr * step;
                int nc = pc + dc * step;
                if (!board.IsInBounds(nr, nc)) break;
                if (board.IsWall(nr, nc)) { wallFound = true; break; }

                var p = board.GetPiece(nr, nc);
                if (p != null)
                {
                    bridge  = p;
                    bridgeR = nr; bridgeC = nc;
                    break;
                }
            }

            if (bridge == null || wallFound) continue;

            // 다리가 시야 안인지 확인
            if (!fow.IsVisible(cannon.Team, bridgeR, bridgeC)) continue;

            // 2단계: 다리 너머 첫 번째 목표 탐색
            for (int step = 1; step < BoardManager.ROWS + BoardManager.COLS; step++)
            {
                int nr = bridgeR + dr * step;
                int nc = bridgeC + dc * step;
                if (!board.IsInBounds(nr, nc)) break;

                // 벽: 공성 대상이 될 수 있음
                if (board.IsWall(nr, nc))
                {
                    if (fow.IsVisible(cannon.Team, nr, nc))
                        results.Add(new AttackResult(nr, nc, siege: true, bridgeR, bridgeC));
                    break;
                }

                var p = board.GetPiece(nr, nc);
                if (p != null)
                {
                    // 아군 → 차단, 더 이상 진행 불가
                    if (p.Team == cannon.Team) break;

                    // 적 기물 → 시야 안이면 공격 가능
                    if (fow.IsVisible(cannon.Team, nr, nc))
                    {
                        bool siege = (p.Id == PieceId.Giant); // 거인병이면 공성 필요
                        results.Add(new AttackResult(nr, nc, siege, bridgeR, bridgeC));
                    }
                    break;
                }
            }
        }

        return results;
    }

    // ════════════════════════════════════════════════════
    //  궁병 — 원거리 2~3칸
    //  직선(상하좌우) + 대각 8방향, 2~3칸.
    //  1칸은 사각지대 (공격 불가).
    //  벽에 의해 차단됨.
    //  시야 안 적만 공격 가능.
    // ════════════════════════════════════════════════════

    public static List<AttackResult> CalcArcher(PieceBase archer)
    {
        var results = new List<AttackResult>();
        var board   = BoardManager.Instance;
        var fow     = FogOfWarManager.I;
        int pr = archer.Row, pc = archer.Col;

        foreach (var (dr, dc) in AllDirs)
        {
            for (int step = 1; step <= archer.Data.attackRangeMax; step++)
            {
                int nr = pr + dr * step;
                int nc = pc + dc * step;
                if (!board.IsInBounds(nr, nc)) break;
                if (board.IsWall(nr, nc))      break; // 벽 차단

                // 1칸은 사각지대 — 통과만, 공격 불가
                if (step < archer.Data.attackRangeMin)
                {
                    // 기물이 있으면 그 뒤 칸도 막힘
                    if (board.HasPiece(nr, nc)) break;
                    continue;
                }

                var p = board.GetPiece(nr, nc);
                if (p == null) continue;                         // 빈 칸 — 계속 탐색
                if (p.Team == archer.Team) break;                // 아군 — 차단
                if (!fow.IsVisible(archer.Team, nr, nc)) break;  // 시야 밖 — 차단

                results.Add(new AttackResult(nr, nc));
                break; // 첫 번째 적에서 정지
            }
        }

        return results;
    }

    // ════════════════════════════════════════════════════
    //  거인병 — 방향 선택 광역 (방향 1개 선택 후 호출)
    //  선택 방향으로 직선 3칸, 2열(기준 좌표 기준 옆 1칸) 동시.
    //  벽에 먼저 닿으면 양열 모두 해당 거리에서 끊김.
    //  아군·방패병은 제외.
    //  시야 안 적만 공격 가능.
    //
    //  거인병 기준 좌표 = 좌하단 (Row, Col).
    //  방향에 따른 2열 정의:
    //    위(dr=1) : (Row+dr, Col) / (Row+dr, Col+1)
    //    아래     : (Row+dr, Col) / (Row+dr, Col+1)
    //    우(dc=1) : (Row, Col+dc) / (Row+1, Col+dc)
    //    좌       : (Row, Col+dc) / (Row+1, Col+dc)
    // ════════════════════════════════════════════════════

    public static List<AttackResult> CalcGiantArea(PieceBase giant, int dirDr, int dirDc)
    {
        var results = new List<AttackResult>();
        var board   = BoardManager.Instance;
        var fow     = FogOfWarManager.I;
        int br = giant.Row, bc = giant.Col; // 좌하단 기준

        // 방향에 따른 2열 시작 좌표 (거인병 앞면)
        // 위/아래: 열 방향으로 2칸 (c, c+1)
        // 좌/우  : 행 방향으로 2칸 (r, r+1)
        (int r0, int c0, int r1, int c1) = GetGiantFrontCols(br, bc, dirDr, dirDc);

        bool col0Blocked = false;
        bool col1Blocked = false;

        for (int step = 1; step <= 3; step++)
        {
            int nr0 = r0 + dirDr * step, nc0 = c0 + dirDc * step;
            int nr1 = r1 + dirDr * step, nc1 = c1 + dirDc * step;

            // 열 0 처리
            if (!col0Blocked)
            {
                if (!board.IsInBounds(nr0, nc0) || board.IsWall(nr0, nc0))
                    col0Blocked = true;
                else
                {
                    var p = board.GetPiece(nr0, nc0);
                    if (p != null && p.Team != giant.Team
                        && !p.Data.isInvincible
                        && fow.IsVisible(giant.Team, nr0, nc0))
                        results.Add(new AttackResult(nr0, nc0));
                }
            }

            // 열 1 처리
            if (!col1Blocked)
            {
                if (!board.IsInBounds(nr1, nc1) || board.IsWall(nr1, nc1))
                    col1Blocked = true;
                else
                {
                    var p = board.GetPiece(nr1, nc1);
                    if (p != null && p.Team != giant.Team
                        && !p.Data.isInvincible
                        && fow.IsVisible(giant.Team, nr1, nc1))
                        results.Add(new AttackResult(nr1, nc1));
                }
            }

            if (col0Blocked && col1Blocked) break;
        }

        return results;
    }

    /// 거인병 방향에 따른 2열 시작 좌표를 반환한다.
    /// 거인병은 2×2를 점유하므로 방향에 따라 앞면 2칸이 달라진다.
    private static (int r0, int c0, int r1, int c1) GetGiantFrontCols(
        int br, int bc, int dr, int dc)
    {
        // 위(dr=1,dc=0): 앞면 = (br, bc) / (br, bc+1) → 각각 위로 step
        // 아래(dr=-1)  : 앞면 = (br, bc) / (br, bc+1) → 각각 아래로 step
        // 우(dc=1)     : 앞면 = (br, bc) / (br+1, bc) → 각각 우로 step
        // 좌(dc=-1)    : 앞면 = (br, bc) / (br+1, bc) → 각각 좌로 step

        if (dc == 0) // 상·하
            return (br, bc, br, bc + 1);
        else         // 좌·우
            return (br, bc, br + 1, bc);
    }

    // ── 거인병 공격 가능 방향 목록 ───────────────────────

    /// 거인병이 공격할 수 있는 방향들을 반환.
    /// 이동과 같은 턴 불가이므로 CanAct=false인 경우는 GameManager가 걸러야 한다.
    public static List<(int dr, int dc, string label)> GetGiantAttackDirs()
    {
        return new List<(int, int, string)>
        {
            ( 1, 0, "위"),
            (-1, 0, "아래"),
            ( 0, 1, "우"),
            ( 0,-1, "좌"),
        };
    }
}