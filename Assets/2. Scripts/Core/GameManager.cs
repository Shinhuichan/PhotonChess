using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 게임 전체 흐름 관리 싱글턴.
///
/// ▶ 담당 범위
///   - 페이즈 전환 (Placement → Battle → GameOver)
///   - 기물 선택 → 이동 or 공격 모드 선택 → 실행
///   - 이동=공격: 이동과 동시에 잡기
///   - 이동≠공격: 이동 or 공격 중 하나 선택 (포병·궁병·거인병)
///   - 이동→공격: 이동 후 2단계 (공성추·사슬병)
///   - 속박·결사대 버프·자객 은신
///   - 승리(황제 잡힘/공격 기물 전멸) / 무승부(150턴)
///
/// ▶ 미구현 (다음 단계)
///   - Photon 네트워크 동기화
///   - UI 연동 (UIManager)
/// </summary>
public class GameManager : SingletonBehaviour<GameManager>
{
    protected override bool IsDontDestroy() => false;

    // ── Inspector ────────────────────────────────────────

    [Header("팀 설정 (로컬 플레이어)")]
    public Team localTeam = Team.Player1;

    [Header("무승부 턴 제한")]
    public int drawTurnLimit = 150;

    // ── 상태 ─────────────────────────────────────────────

    public GamePhase Phase     { get; private set; } = GamePhase.Placement;
    public Team      TurnTeam  { get; private set; } = Team.Player1;
    public int       TurnCount { get; private set; } = 0;

    private PieceBase _selected;
    private List<MoveCalculator.MoveResult>   _currentMoves   = new();
    private List<AttackCalculator.AttackResult> _currentAttacks = new();

    // ── 행동 모드 ────────────────────────────────────────

    private enum ActionMode
    {
        None,
        Move,           // 이동 칸 표시 중
        Attack,         // 공격 칸 표시 중 (이동≠공격)
        GiantDir,       // 거인병 방향 선택 중
        SiegeRamAttack, // 공성추 2단계
        ChainBind,      // 사슬병 2단계
    }
    private ActionMode _mode = ActionMode.None;

    // 2단계 행동 데이터
    private PieceBase         _secondPiece;
    private List<(int r, int c)> _secondTargets = new();

    // 거인병 방향 선택
    private List<(int dr, int dc, string label)> _giantDirs;

    // ── 생명주기 ─────────────────────────────────────────

    protected override void Awake()
    {
        base.Awake();
        CellClickHandler.OnCellClicked += OnCellClicked;
    }

    void OnDestroy() => CellClickHandler.OnCellClicked -= OnCellClicked;

    void Start()
    {
        FogOfWarManager.I.RecalculateAll();
        BoardRenderer.I.RefreshWithFog(localTeam);
    }

    // ── 페이즈 전환 ──────────────────────────────────────

    public void StartBattle()
    {
        Phase     = GamePhase.Battle;
        TurnTeam  = Team.Player1;
        TurnCount = 0;
        FogOfWarManager.I.RecalculateAll();
        BoardRenderer.I.RefreshWithFog(localTeam);
        Debug.Log("[GameManager] 전투 페이즈 시작 — Player1 턴");
    }

    // ── 셀 클릭 처리 ─────────────────────────────────────

    private void OnCellClicked(int r, int c)
    {
        if (Phase != GamePhase.Battle) return;

        switch (_mode)
        {
            case ActionMode.SiegeRamAttack:
            case ActionMode.ChainBind:
                HandleSecondPhaseClick(r, c);
                return;

            case ActionMode.GiantDir:
                HandleGiantDirClick(r, c);
                return;

            case ActionMode.Attack:
                HandleAttackClick(r, c);
                return;

            case ActionMode.Move:
                HandleMoveClick(r, c);
                return;

            default:
                HandleIdleClick(r, c);
                return;
        }
    }

    // ── 대기 상태 클릭 ───────────────────────────────────

    private void HandleIdleClick(int r, int c)
    {
        var board = BoardManager.Instance;

        // 자기 기물 클릭 → 선택
        if (board.HasAlly(r, c, TurnTeam))
        {
            TrySelect(r, c);
            return;
        }
    }

    // ── 이동 모드 클릭 ───────────────────────────────────

    private void HandleMoveClick(int r, int c)
    {
        var board = BoardManager.Instance;

        // 자객 재클릭 → 은신 토글
        if (_selected != null && _selected.Id == PieceId.Assassin2
            && _selected.Row == r && _selected.Col == c)
        {
            ToggleStealth(_selected);
            ClearSelection();
            return;
        }

        // 이동 대상 칸 클릭
        var moveResult = FindMoveResult(r, c);
        if (moveResult.HasValue)
        {
            ExecuteMove(_selected, moveResult.Value);
            ClearSelection();
            return;
        }

        // 이동≠공격 기물: 공격 칸 클릭
        var atkResult = FindAttackResult(r, c);
        if (atkResult.HasValue)
        {
            ExecuteAttack(_selected, atkResult.Value);
            ClearSelection();
            return;
        }

        // 아군 재선택
        if (board.HasAlly(r, c, TurnTeam))
        {
            ClearSelection();
            TrySelect(r, c);
            return;
        }

        ClearSelection();
    }

    // ── 공격 모드 클릭 ───────────────────────────────────

    private void HandleAttackClick(int r, int c)
    {
        var board = BoardManager.Instance;

        // 공격 대상 칸 클릭
        var atk = FindAttackResult(r, c);
        if (atk.HasValue)
        {
            ExecuteAttack(_selected, atk.Value);
            ClearSelection();
            return;
        }

        // 아군 재선택
        if (board.HasAlly(r, c, TurnTeam))
        {
            ClearSelection();
            TrySelect(r, c);
            return;
        }

        ClearSelection();
    }

    // ── 기물 선택 ────────────────────────────────────────

    private void TrySelect(int r, int c)
    {
        var piece = BoardManager.Instance.GetPiece(r, c);
        if (piece == null || piece.Team != TurnTeam || !piece.CanAct) return;

        // 속박 중 이동=공격 기물: 완전 행동 불가
        if (piece.IsBound && piece.Data.attackType == AttackType.MeleeMove)
        {
            Debug.Log($"[GameManager] {piece.Data.pieceName} 속박 중 — 이동·공격 불가");
            return;
        }

        _selected = piece;
        BoardRenderer.I.SetSelected(r, c);

        // 이동≠공격 기물: 이동 또는 공격 모드 선택 UI 표시
        // (현재는 기본 이동 모드로 시작, 우클릭으로 공격 모드 전환 예정)
        // → 구현 단계에서는 이동 칸과 공격 칸을 동시에 표시하고 클릭으로 구분
        bool isSeparate = piece.Data.attackType is AttackType.Cannon
                                                 or AttackType.Ranged
                                                 or AttackType.AreaLinear;

        if (isSeparate)
        {
            ShowSeparateOptions(piece);
            return;
        }

        // 이동=공격 기물: 속박 중이면 이동 불가
        if (piece.IsBound)
        {
            _currentMoves.Clear();
            _mode = ActionMode.Move;
            Debug.Log($"[GameManager] {piece.Data.pieceName} 속박 중 — 이동 불가");
            return;
        }

        // 이동 모드
        _currentMoves = MoveCalculator.Calculate(piece);
        _currentMoves = FogOfWarManager.I.FilterByVision(TurnTeam, _currentMoves);
        _mode = ActionMode.Move;
        BoardRenderer.I.ShowMoveHighlights(_currentMoves);
    }

    /// 이동≠공격 기물: 이동 가능 칸(초록) + 공격 가능 칸(빨강) 동시 표시
    private void ShowSeparateOptions(PieceBase piece)
    {
        _currentMoves.Clear();
        _currentAttacks.Clear();

        // 속박 중이 아니면 이동 칸 표시
        if (!piece.IsBound)
        {
            _currentMoves = MoveCalculator.Calculate(piece);
            _currentMoves = FogOfWarManager.I.FilterByVision(TurnTeam, _currentMoves);
        }

        // 거인병: 공격 방향 선택 UI (별도 처리)
        if (piece.Id == PieceId.Giant)
        {
            _giantDirs = AttackCalculator.GetGiantAttackDirs();
            // 거인병 공격 방향 표시 — 전방 2열 첫 칸 하이라이트
            ShowGiantDirHighlights(piece);
            _mode = ActionMode.Move; // 이동 칸은 기본 표시
            return;
        }

        // 포병·궁병: 공격 칸 계산
        _currentAttacks = AttackCalculator.Calculate(piece);

        // 이동 칸(초록) + 공격 칸(빨강) 동시 하이라이트
        BoardRenderer.I.ShowMoveHighlights(_currentMoves);
        HighlightAttacks();
        _mode = ActionMode.Move; // 이동/공격 둘 다 처리
    }

    // ── 이동 실행 ────────────────────────────────────────

    private void ExecuteMove(PieceBase piece, MoveCalculator.MoveResult move)
    {
        var board = BoardManager.Instance;
        int fromR = piece.Row, fromC = piece.Col;
        int toR   = move.Row,  toC   = move.Col;

        // 전령 교체
        if (piece.Id == PieceId.Herald && board.HasAlly(toR, toC, piece.Team))
        {
            ExecuteHeraldSwap(piece, toR, toC);
            FinishAction(piece);
            return;
        }

        // 잡기
        if (move.Role == MoveCalculator.CellRole.CanCapture)
        {
            var enemy = board.GetPiece(toR, toC);
            if (enemy != null) Capture(piece, enemy);
        }

        // 이동
        int dr = System.Math.Sign(toR - fromR);
        int dc = System.Math.Sign(toC - fromC);
        board.MovePiece(fromR, fromC, toR, toC);
        MoveWorldObject(piece.gameObject, toR, toC);
        piece.SetLastMoveDir(dr, dc);

        // 은신 해제 (자객 이동 시)
        if (piece.Id == PieceId.Assassin2 && piece.IsStealthed)
            piece.ExitStealth();

        // 쌍검병 연속행동
        if (piece.Id == PieceId.TwinBlade &&
            move.Role == MoveCalculator.CellRole.CanCapture)
        {
            piece.SetCanAct(true);
            FogOfWarManager.I.RecalculateAll();
            BoardRenderer.I.RefreshWithFog(localTeam);
            return;
        }

        // 공성추: 이동 후 2단계 공격
        if (piece.Id == PieceId.SiegeRam)
        {
            EnterSecondPhase_SiegeRam(piece);
            return;
        }

        // 사슬병: 이동 후 2단계 속박
        if (piece.Id == PieceId.ChainSoldier)
        {
            EnterSecondPhase_ChainBind(piece);
            return;
        }

        FinishAction(piece);
    }

    // ── 공격 실행 (이동≠공격) ────────────────────────────

    private void ExecuteAttack(PieceBase piece, AttackCalculator.AttackResult atk)
    {
        var board = BoardManager.Instance;

        // 벽 공격 (공성)
        if (board.IsWall(atk.Row, atk.Col))
        {
            MapManager.I.DestroyWall(atk.Row, atk.Col);
            FinishAction(piece);
            return;
        }

        var target = board.GetPiece(atk.Row, atk.Col);
        if (target != null) Capture(piece, target);

        FinishAction(piece);
    }

    // ── 거인병 방향 선택 ─────────────────────────────────

    private void ShowGiantDirHighlights(PieceBase giant)
    {
        // 4방향 대표 칸(앞면 첫 번째) 하이라이트
        var cells = new List<(int r, int c)>();
        var board = BoardManager.Instance;

        foreach (var (dr, dc, _) in _giantDirs)
        {
            int nr = giant.Row + dr;
            int nc = giant.Col + dc;
            if (board.IsInBounds(nr, nc))
                cells.Add((nr, nc));
        }

        BoardRenderer.I.ShowHighlights(cells);
        _mode = ActionMode.GiantDir;
        _secondPiece = giant;
    }

    private void HandleGiantDirClick(int r, int c)
    {
        var giant = _secondPiece;
        if (giant == null) { ClearSelection(); return; }

        // 클릭된 칸이 어느 방향인지 판별
        int dr = System.Math.Sign(r - giant.Row);
        int dc = System.Math.Sign(c - giant.Col);

        // 유효한 방향인지 확인
        bool valid = false;
        foreach (var (gdr, gdc, label) in _giantDirs)
            if (gdr == dr && gdc == dc) { valid = true; break; }

        if (!valid) { ClearSelection(); return; }

        // 해당 방향 광역 공격 실행
        var targets = AttackCalculator.CalcGiantArea(giant, dr, dc);
        foreach (var t in targets)
        {
            var target = BoardManager.Instance.GetPiece(t.Row, t.Col);
            if (target != null) Capture(giant, target);
        }

        Debug.Log($"[GameManager] 거인병 광역 공격 — {targets.Count}개 제거");
        ClearSelection();
        FinishAction(giant);
    }

    // ── 이동≠공격 클릭 분기 ──────────────────────────────

    // HandleMoveClick에서 이동 칸과 공격 칸 모두 처리
    // FindMoveResult가 없으면 FindAttackResult 시도

    private void HandleCombinedClick(int r, int c)
    {
        // 이동 우선
        var mv = FindMoveResult(r, c);
        if (mv.HasValue) { ExecuteMove(_selected, mv.Value); ClearSelection(); return; }

        // 공격
        var atk = FindAttackResult(r, c);
        if (atk.HasValue) { ExecuteAttack(_selected, atk.Value); ClearSelection(); return; }
    }

    // ── 전령 교체 ────────────────────────────────────────

    private void ExecuteHeraldSwap(PieceBase herald, int toR, int toC)
    {
        var board     = BoardManager.Instance;
        var swapPiece = board.GetPiece(toR, toC);
        if (swapPiece == null) return;
        int hr = herald.Row, hc = herald.Col;
        board.PlacePiece(swapPiece, hr, hc);
        board.PlacePiece(herald,    toR, toC);
        MoveWorldObject(swapPiece.gameObject, hr, hc);
        MoveWorldObject(herald.gameObject,    toR, toC);
    }

    // ── 잡기 ─────────────────────────────────────────────

    private void Capture(PieceBase attacker, PieceBase target)
    {
        if (target.Data.isInvincible) return;

        // 거인병: 공성 공격으로만 제거 가능
        if (target.Id == PieceId.Giant && attacker.Data.attackType != AttackType.Siege)
        {
            Debug.Log("[GameManager] 거인병은 공성 공격으로만 제거 가능합니다.");
            return;
        }

        var board = BoardManager.Instance;
        if (target.Id == PieceId.Giant)
            board.RemoveGiant(target.Row, target.Col);
        else
            board.RemovePiece(target.Row, target.Col);

        Destroy(target.gameObject);

        if (target.Data.isGameTarget) { TriggerGameOver(target.Team); return; }
        CheckAttackCapabilityDefeat(target.Team);
    }

    // ── 자객 은신 ────────────────────────────────────────

    private void ToggleStealth(PieceBase assassin)
    {
        if (assassin.IsStealthed) assassin.ExitStealth();
        else                      assassin.EnterStealth();
        assassin.SetCanAct(false);
        FogOfWarManager.I.RecalculateAll();
        BoardRenderer.I.RefreshWithFog(localTeam);
        EndTurn();
    }

    // ── 결사대 자폭 ──────────────────────────────────────

    public void ExecuteKamikazeSuicide(PieceBase kamikaze)
    {
        if (kamikaze.Id != PieceId.Kamikaze) return;
        var board = BoardManager.Instance;
        int[] drs = { 1,-1, 0, 0, 1, 1,-1,-1 };
        int[] dcs = { 0, 0, 1,-1, 1,-1, 1,-1 };
        PieceBase buffTarget = null;

        for (int i = 0; i < 8; i++)
        {
            int nr = kamikaze.Row + drs[i], nc = kamikaze.Col + dcs[i];
            if (!board.IsInBounds(nr, nc)) continue;
            var p = board.GetPiece(nr, nc);
            if (p != null && p.Team == kamikaze.Team && p.Id != PieceId.Emperor)
            { buffTarget = p; break; }
        }

        board.RemovePiece(kamikaze.Row, kamikaze.Col);
        Destroy(kamikaze.gameObject);
        buffTarget?.AddExtraActions(1);

        Debug.Log(buffTarget != null
            ? $"[GameManager] 결사대 자폭 → {buffTarget.Data.pieceName} 추가행동 부여"
            : "[GameManager] 결사대 자폭 — 인접 아군 없음");

        CheckAttackCapabilityDefeat(kamikaze.Team);
        FogOfWarManager.I.RecalculateAll();
        BoardRenderer.I.RefreshWithFog(localTeam);
        EndTurn();
    }

    // ── 2단계: 공성추 ────────────────────────────────────

    private void EnterSecondPhase_SiegeRam(PieceBase ram)
    {
        int nr = ram.Row + ram.LastMoveDir.dr;
        int nc = ram.Col + ram.LastMoveDir.dc;
        var board = BoardManager.Instance;
        _secondTargets.Clear();

        if (board.IsInBounds(nr, nc) &&
            (board.IsWall(nr, nc) || board.HasEnemy(nr, nc, ram.Team)) &&
            FogOfWarManager.I.IsVisible(ram.Team, nr, nc))
        {
            _secondTargets.Add((nr, nc));
        }

        if (_secondTargets.Count == 0) { FinishAction(ram); return; }

        _mode = ActionMode.SiegeRamAttack;
        _secondPiece = ram;
        BoardRenderer.I.ShowHighlights(_secondTargets);
        Debug.Log("[GameManager] 공성추 — 공격 대상을 선택하세요 (다른 칸 클릭 시 건너뜀)");
    }

    // ── 2단계: 사슬병 ────────────────────────────────────

    private void EnterSecondPhase_ChainBind(PieceBase chain)
    {
        var bindTargets = MoveCalculator.CalcBindTargets(chain);
        _secondTargets.Clear();

        foreach (var (r, c) in bindTargets)
            if (FogOfWarManager.I.IsVisible(chain.Team, r, c))
                _secondTargets.Add((r, c));

        if (_secondTargets.Count == 0) { FinishAction(chain); return; }

        _mode = ActionMode.ChainBind;
        _secondPiece = chain;
        BoardRenderer.I.ShowHighlights(_secondTargets);
        Debug.Log("[GameManager] 사슬병 — 속박 대상을 선택하세요 (다른 칸 클릭 시 건너뜀)");
    }

    // ── 2단계 공통 클릭 처리 ─────────────────────────────

    private void HandleSecondPhaseClick(int r, int c)
    {
        bool isValid = false;
        foreach (var (tr, tc) in _secondTargets)
            if (tr == r && tc == c) { isValid = true; break; }

        if (_mode == ActionMode.SiegeRamAttack && isValid)
        {
            var board = BoardManager.Instance;
            if (board.IsWall(r, c))
                MapManager.I.DestroyWall(r, c);
            else
            {
                var target = board.GetPiece(r, c);
                if (target != null) Capture(_secondPiece, target);
            }
        }
        else if (_mode == ActionMode.ChainBind && isValid)
        {
            var target = BoardManager.Instance.GetPiece(r, c);
            target?.ApplyBind(2);
            Debug.Log(target != null ? $"[GameManager] {target.Data.pieceName} 속박 2턴" : "");
        }

        var piece = _secondPiece;
        _mode = ActionMode.None;
        _secondPiece = null;
        _secondTargets.Clear();
        FinishAction(piece);
    }

    // ── 행동 마무리 ──────────────────────────────────────

    private void FinishAction(PieceBase piece)
    {
        if (piece.ConsumeExtraAction())
        {
            piece.SetCanAct(true);
            FogOfWarManager.I.RecalculateAll();
            BoardRenderer.I.RefreshWithFog(localTeam);
            Debug.Log($"[GameManager] {piece.Data.pieceName} 결사대 버프 소모 — 추가 행동");
            return;
        }
        piece.SetCanAct(false);
        FogOfWarManager.I.RecalculateAll();
        BoardRenderer.I.RefreshWithFog(localTeam);
        EndTurn();
    }

    // ── 선택 해제 ────────────────────────────────────────

    private void ClearSelection()
    {
        _selected = null;
        _currentMoves.Clear();
        _currentAttacks.Clear();
        _mode = ActionMode.None;
        _secondPiece = null;
        _secondTargets.Clear();
        BoardRenderer.I.RefreshWithFog(localTeam);
    }

    // ── 턴 전환 ──────────────────────────────────────────

    private void EndTurn()
    {
        ResetActionsForTeam(TurnTeam);
        TurnTeam = TurnTeam == Team.Player1 ? Team.Player2 : Team.Player1;
        TurnCount++;
        TickBindsForTeam(TurnTeam);
        Debug.Log($"[GameManager] 턴 {TurnCount} — {TurnTeam} 턴");
        if (TurnCount >= drawTurnLimit) TriggerDraw();
    }

    private void ResetActionsForTeam(Team team)
    {
        var board = BoardManager.Instance;
        for (int r = 0; r < BoardManager.ROWS; r++)
        for (int c = 0; c < BoardManager.COLS; c++)
        {
            var p = board.GetPiece(r, c);
            if (p != null && p.Team == team && p.Row == r && p.Col == c)
                p.SetCanAct(true);
        }
    }

    private void TickBindsForTeam(Team team)
    {
        var board = BoardManager.Instance;
        for (int r = 0; r < BoardManager.ROWS; r++)
        for (int c = 0; c < BoardManager.COLS; c++)
        {
            var p = board.GetPiece(r, c);
            if (p != null && p.Team == team && p.Row == r && p.Col == c)
                p.TickBind();
        }
    }

    // ── 승리·무승부 ──────────────────────────────────────

    private void TriggerGameOver(Team loser)
    {
        Phase = GamePhase.GameOver;
        Team winner = loser == Team.Player1 ? Team.Player2 : Team.Player1;
        Debug.Log($"[GameManager] 게임 종료 — 승자: {winner} (황제 잡힘)");
        GameUIController.I?.ShowGameOver(winner);
    }

    private void CheckAttackCapabilityDefeat(Team team)
    {
        if (Phase == GamePhase.GameOver) return;
        var board = BoardManager.Instance;
        for (int r = 0; r < BoardManager.ROWS; r++)
        for (int c = 0; c < BoardManager.COLS; c++)
        {
            var p = board.GetPiece(r, c);
            if (p != null && p.Team == team && p.Row == r && p.Col == c
                && p.HasAttackCapability) return;
        }
        Phase = GamePhase.GameOver;
        Team winner = team == Team.Player1 ? Team.Player2 : Team.Player1;
        Debug.Log($"[GameManager] 게임 종료 — 승자: {winner} ({team} 공격 기물 전멸)");
        GameUIController.I?.ShowGameOver(winner);
    }

    private void TriggerDraw()
    {
        Phase = GamePhase.GameOver;
        Debug.Log($"[GameManager] {drawTurnLimit}턴 초과 — 무승부");
        GameUIController.I?.ShowDraw();
    }

    // ── 하이라이트 유틸 ──────────────────────────────────

    private void HighlightAttacks()
    {
        foreach (var atk in _currentAttacks)
            BoardRenderer.I.SetCellColor(atk.Row, atk.Col, BoardRenderer.I.colorCapture);
    }

    // ── 검색 유틸 ────────────────────────────────────────

    private MoveCalculator.MoveResult? FindMoveResult(int r, int c)
    {
        foreach (var m in _currentMoves)
            if (m.Row == r && m.Col == c) return m;
        return null;
    }

    private AttackCalculator.AttackResult? FindAttackResult(int r, int c)
    {
        foreach (var a in _currentAttacks)
            if (a.Row == r && a.Col == c) return a;
        return null;
    }

    private static void MoveWorldObject(GameObject obj, int r, int c)
    {
        if (obj == null) return;
        var piece = obj.GetComponent<PieceBase>();
        if (piece != null) PieceSpawner.MoveToCell(piece, r, c);
        else
        {
            var wp = BoardRenderer.I.GetWorldPos(r, c);
            obj.transform.position = new Vector3(wp.x, wp.y, obj.transform.position.z);
        }
    }

    // ── 페이즈 전환 ──────────────────────────────────────
 
    /// PlacementManager가 배치 완료 후 호출.
    /// firstAttacker: 경매에서 먼저 이탈한 팀 (규칙서: 선공).
    /// 기본값 Player1 → 테스트 시 경매 없이도 동작.
    public void StartBattle(Team firstAttacker = Team.Player1)
    {
        Phase     = GamePhase.Battle;
        TurnTeam  = firstAttacker;
        TurnCount = 0;
        FogOfWarManager.I.RecalculateAll();
        BoardRenderer.I.RefreshWithFog(localTeam);
        Debug.Log($"[GameManager] 전투 페이즈 시작 — {firstAttacker} 선공");
    }
}