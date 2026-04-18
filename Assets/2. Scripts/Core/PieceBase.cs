using UnityEngine;

/// <summary>
/// 모든 기물의 공통 기반 클래스.
/// BoardManager의 pieceMap에 등록되며, MoveCalculator·GameManager가 이 정보를 읽는다.
///
/// ▶ v1.3 추가
///   - 속박(Bind): BoundTurnsRemaining — 사슬병이 부여, 매 턴 감소
///   - 결사대 버프: ExtraActionsQueued — 결사대 자폭 시 인접 아군에 부여, 행동 시 소모
///   - 이동 방향 기억: LastMoveDir — 공성추가 공격 방향을 결정하기 위해 기록
/// </summary>
public class PieceBase : MonoBehaviour
{
    // ── 기물 정보 ────────────────────────────────────────

    public PieceData Data { get; private set; }
    public Team      Team { get; private set; }
    public int       Row  { get; private set; }
    public int       Col  { get; private set; }

    // ── 행동 상태 ────────────────────────────────────────

    /// 이번 턴 행동 가능 여부
    public bool CanAct { get; private set; } = true;

    /// 결사대 추가행동 버프 중첩 수.
    /// 행동 시작 시 1 이상이면 CanAct를 추가로 true 유지하고 1 차감.
    public int ExtraActionsQueued { get; private set; }

    // ── 속박 상태 ────────────────────────────────────────

    /// 남은 속박 턴 수. 0이면 정상. 매 자기 팀 턴 시작 시 1 감소.
    public int BoundTurnsRemaining { get; private set; }

    /// 현재 속박 중이면 true (이동 불가)
    public bool IsBound => BoundTurnsRemaining > 0;

    // ── 은신 상태 (자객 전용) ────────────────────────────

    public bool IsStealthed { get; private set; }

    // ── 이동 방향 기억 (공성추 전용) ─────────────────────

    /// 직전 이동에서 사용한 방향 (dr, dc). 공성추 공격 방향 결정에 사용.
    public (int dr, int dc) LastMoveDir { get; private set; }

    // ── 초기화 ───────────────────────────────────────────

    public void Init(PieceData data, Team team, int row, int col)
    {
        Data = data;
        Team = team;
        SetPosition(row, col);
    }

    // ── 위치 갱신 ────────────────────────────────────────

    public void SetPosition(int row, int col)
    {
        Row = row;
        Col = col;
    }

    public void SetLastMoveDir(int dr, int dc) => LastMoveDir = (dr, dc);

    // ── 행동 제어 ────────────────────────────────────────

    public void SetCanAct(bool value) => CanAct = value;

    /// 결사대 버프를 N회 추가한다 (중첩 가능)
    public void AddExtraActions(int count = 1)
        => ExtraActionsQueued += count;

    /// 행동 시작 시 GameManager가 호출.
    /// 버프가 있으면 1 소모하고 true 반환 (추가 행동 허용).
    public bool ConsumeExtraAction()
    {
        if (ExtraActionsQueued <= 0) return false;
        ExtraActionsQueued--;
        return true;
    }

    // ── 속박 제어 ────────────────────────────────────────

    /// 속박 부여 (이미 속박 중이면 2턴으로 리셋)
    public void ApplyBind(int turns = 2)
        => BoundTurnsRemaining = turns;

    /// 매 자기 팀 턴 시작 시 GameManager가 호출
    public void TickBind()
    {
        if (BoundTurnsRemaining > 0)
            BoundTurnsRemaining--;
    }

    // ── 은신 제어 ────────────────────────────────────────

    public void EnterStealth() => IsStealthed = true;
    public void ExitStealth()  => IsStealthed = false;

    // ── 편의 프로퍼티 ────────────────────────────────────

    public PieceId  Id        => Data.id;
    public MoveType MoveType  => Data.moveType;
    public int      MoveRange => Data.moveRange;  // 0 = 무제한

    /// 이동=공격 기물이 속박되면 이동·공격 모두 불가
    /// 이동≠공격 기물이 속박되면 이동만 불가 (공격은 가능)
    public bool CanMove => !IsBound;

    /// 공격 능력 보유 여부 (패배 조건 판정용)
    /// 속박 등 상태 효과는 무관 — 기물 스펙만 기준
    public bool HasAttackCapability => Data.attackType != AttackType.None
                                    && Data.attackType != AttackType.Bind;
}