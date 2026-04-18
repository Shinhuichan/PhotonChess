using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 경매 페이즈 관리 싱글턴.
///
/// ▶ 전체 흐름
///   1. StartAuction() 호출 → 카드풀 30장 생성
///   2. 동전 던지기로 첫 선 플레이어 결정
///   3. 카드 1장 공개 → 선/후 입찰 → 낙찰 or 유찰
///   4. 이탈 조건 충족 플레이어 처리
///   5. 30장 소진 or 양측 이탈 → 경매 종료
///   6. 배치 순서·전투 선공 결정 → PlacementManager.EnterPlacement()
///
/// ▶ 로컬 테스트 모드
///   isLocalTest = true 이면 양측을 같은 화면에서 조작.
///   Photon 연동 후에는 RPC로 대체한다.
///
/// ▶ 규칙 요약 (v1.3)
///   - 시작 포인트: 75pt
///   - 이탈 조건: 잔여 2pt 미만 / 12개 낙찰 / 30장 소진
///   - 선 플레이어: 낙찰 수 적은 쪽. 동일 시 최근 미낙찰 쪽.
///   - 입찰: 현재 최고가 초과만 가능. 예산 초과 시 자동 패스.
///   - 패스 처리: 선 패스 → 후는 최소가 낙찰 or 패스.
///               후 패스 → 선이 현재가로 자동 낙찰.
///               양측 패스 → 유찰.
/// </summary>
public class AuctionManager : SingletonBehaviour<AuctionManager>
{
    protected override bool IsDontDestroy() => false;

    // ── 상수 ─────────────────────────────────────────────

    public const int START_POINTS     = 75;
    public const int MIN_POINTS_TO_BID = 2;   // 잔여 2pt 미만이면 이탈
    public const int MAX_PIECES        = 12;   // 12개 낙찰 시 이탈
    public const int DECK_SIZE         = 30;   // 30장 경매 매물

    // ── Inspector ────────────────────────────────────────

    [Header("기물 데이터")]
    public PieceDataTable pieceDataTable;

    [Header("로컬 테스트 (한 화면에서 양측 조작)")]
    public bool isLocalTest = true;

    // ── 경매 상태 ────────────────────────────────────────

    public class PlayerState
    {
        public Team            Team;
        public int             Points;
        public int             WonCount;          // 낙찰 기물 수
        public int             LastWonCardIndex;  // 마지막 낙찰 카드 인덱스 (선 결정용)
        public bool            IsEliminated;      // 이탈 여부
        public List<PieceData> Hand = new();      // 획득 기물 목록
    }

    public PlayerState P1 { get; private set; }
    public PlayerState P2 { get; private set; }

    // 현재 경매 진행 상태
    public List<PieceData> Deck          { get; private set; } = new();
    public int             CardIndex     { get; private set; } = 0;  // 현재 공개 카드
    public PieceData       CurrentCard   => CardIndex < Deck.Count ? Deck[CardIndex] : null;
    public Team            FirstPlayer   { get; private set; }       // 첫 선 플레이어 (동전)
    public Team            ActiveFirst   { get; private set; }       // 현재 카드 선 플레이어

    // 현재 카드 입찰 상태
    public int  CurrentBid       { get; private set; } = 0;
    public Team CurrentBidder    { get; private set; } = Team.None;  // 현재 최고 입찰자
    public bool FirstPassed      { get; private set; } = false;      // 선이 패스했는지
    public bool AuctionRunning   { get; private set; } = false;

    // 경매 결과
    public Team FirstFinisher    { get; private set; } = Team.None;  // 먼저 이탈한 플레이어
    public Team PlacementFirst   { get; private set; } = Team.None;  // 선 배치
    public Team BattleFirst      { get; private set; } = Team.None;  // 선공

    // ── 이벤트 (UI가 구독) ───────────────────────────────

    public System.Action<PieceData>          OnCardRevealed;   // 새 카드 공개
    public System.Action<Team, int>          OnBidPlaced;      // 입찰 (팀, 금액)
    public System.Action<Team, PieceData>    OnCardWon;        // 낙찰 (팀, 카드)
    public System.Action<PieceData>          OnCardPassed;     // 유찰
    public System.Action<Team>               OnPlayerEliminated; // 이탈
    public System.Action                     OnAuctionEnded;   // 경매 종료

    // ── 생명주기 ─────────────────────────────────────────

    void Start()
    {
        // GameManager가 Placement 페이즈로 시작하면 경매부터 진행
        // 여기서 자동 시작 또는 외부 호출 대기
    }

    // ── 공개 API ─────────────────────────────────────────

    /// 경매 페이즈를 시작한다.
    public void StartAuction()
    {
        P1 = new PlayerState { Team = Team.Player1, Points = START_POINTS };
        P2 = new PlayerState { Team = Team.Player2, Points = START_POINTS };

        // 카드풀 생성 (30장, 거인병 보정 포함)
        Deck = pieceDataTable.GetAuctionDeck(DECK_SIZE);
        CardIndex = 0;
        AuctionRunning = true;

        // 동전 던지기 → 첫 선 플레이어
        FirstPlayer = Random.value < 0.5f ? Team.Player1 : Team.Player2;
        ActiveFirst = FirstPlayer;

        Debug.Log($"[AuctionManager] 경매 시작 — 선 플레이어: {FirstPlayer} / 덱 {Deck.Count}장");
        RevealNextCard();
    }

    /// 현재 카드에 입찰한다.
    /// amount = -1 이면 패스.
    public void PlaceBid(Team team, int amount)
    {
        if (!AuctionRunning || CurrentCard == null) return;
        var state = GetState(team);

        // ── 패스 처리 ────────────────────────────────────
        if (amount < 0)
        {
            HandlePass(team);
            return;
        }

        // ── 유효성 검사 ──────────────────────────────────
        // 최고가 초과해야 입찰 가능
        if (amount <= CurrentBid)
        {
            Debug.Log($"[AuctionManager] 입찰 거부: {amount}pt ≤ 현재 최고가 {CurrentBid}pt");
            return;
        }
        // 최소 입찰가 이상
        if (amount < CurrentCard.score)
        {
            Debug.Log($"[AuctionManager] 입찰 거부: 최소가 {CurrentCard.score}pt 미충족");
            return;
        }
        // 예산 초과 → 자동 패스
        if (amount > state.Points)
        {
            Debug.Log($"[AuctionManager] {team} 예산 초과 — 자동 패스");
            HandlePass(team);
            return;
        }

        CurrentBid    = amount;
        CurrentBidder = team;
        OnBidPlaced?.Invoke(team, amount);

        Debug.Log($"[AuctionManager] {team} 입찰: {amount}pt");

        // 한쪽이 패스한 후 상대가 입찰하면 즉시 낙찰
        if (FirstPassed && team != GetFirst())
        {
            SettleCard(team);
            return;
        }

        // 선이 입찰 → 후 차례로 전환
        // (실제 게임은 UI 입력 대기, 여기서는 상태만 갱신)
    }

    /// 한 플레이어 이탈 후 남은 플레이어가 최소가로 낙찰받는다.
    public void TakeatMinPrice(Team team)
    {
        if (!AuctionRunning || CurrentCard == null) return;
        var state  = GetState(team);
        var oppose = GetState(Opponent(team));

        if (!oppose.IsEliminated) return; // 상대가 이탈해야만 가능
        if (state.Points < CurrentCard.score)
        {
            // 예산 부족 → 패스
            HandlePass(team);
            return;
        }

        CurrentBid    = CurrentCard.score;
        CurrentBidder = team;
        SettleCard(team);
    }

    // ── 내부 흐름 ────────────────────────────────────────

    void HandlePass(Team team)
    {
        var oppose = Opponent(team);
        var oppState = GetState(oppose);

        if (team == GetFirst())
        {
            // 선 패스
            if (oppState.IsEliminated)
            {
                // 상대도 이탈 → 양측 패스로 유찰
                PassCard();
                return;
            }
            FirstPassed = true;
            Debug.Log($"[AuctionManager] {team}(선) 패스 → {oppose}가 최소가 낙찰 or 패스 선택");
            // UI에 후 플레이어 선택 요청
        }
        else
        {
            // 후 패스
            if (CurrentBidder != Team.None && CurrentBid >= CurrentCard.score)
            {
                // 선이 이미 입찰 중 → 선이 현재가로 낙찰
                SettleCard(GetFirst());
            }
            else if (FirstPassed)
            {
                // 선도 패스, 후도 패스 → 유찰
                PassCard();
            }
            else
            {
                PassCard();
            }
        }
    }

    void SettleCard(Team winner)
    {
        var state = GetState(winner);
        state.Points   -= CurrentBid;
        state.WonCount++;
        state.LastWonCardIndex = CardIndex;
        state.Hand.Add(CurrentCard);

        OnCardWon?.Invoke(winner, CurrentCard);
        Debug.Log($"[AuctionManager] {winner} 낙찰: {CurrentCard.pieceName} ({CurrentBid}pt) → 잔여 {state.Points}pt / {state.WonCount}개");

        CheckElimination(winner);
        AdvanceCard();
    }

    void PassCard()
    {
        OnCardPassed?.Invoke(CurrentCard);
        Debug.Log($"[AuctionManager] 유찰: {CurrentCard.pieceName}");
        AdvanceCard();
    }

    void AdvanceCard()
    {
        CurrentBid    = 0;
        CurrentBidder = Team.None;
        FirstPassed   = false;
        CardIndex++;

        // 30장 소진 체크
        if (CardIndex >= Deck.Count)
        {
            EndAuction();
            return;
        }

        // 양측 모두 이탈
        if (P1.IsEliminated && P2.IsEliminated)
        {
            EndAuction();
            return;
        }

        RevealNextCard();
    }

    void RevealNextCard()
    {
        if (CurrentCard == null) { EndAuction(); return; }

        // 선 플레이어 결정 (낙찰 수 적은 쪽. 동일 시 최근 미낙찰 쪽)
        ActiveFirst = DetermineFirst();
        CurrentBid  = 0;

        OnCardRevealed?.Invoke(CurrentCard);
        Debug.Log($"[AuctionManager] 카드 공개 [{CardIndex+1}/{Deck.Count}]: {CurrentCard.pieceName} (최소 {CurrentCard.score}pt) — 선: {ActiveFirst}");
    }

    void CheckElimination(Team team)
    {
        var state = GetState(team);
        if (state.IsEliminated) return;

        bool pointsOut = state.Points < MIN_POINTS_TO_BID;
        bool piecesOut = state.WonCount >= MAX_PIECES;

        if (!pointsOut && !piecesOut) return;

        state.IsEliminated = true;
        if (FirstFinisher == Team.None) FirstFinisher = team;

        OnPlayerEliminated?.Invoke(team);
        Debug.Log($"[AuctionManager] {team} 이탈 — {(pointsOut ? "포인트 부족" : "12개 달성")}");
    }

    void EndAuction()
    {
        AuctionRunning = false;
        DetermineOrder();
        OnAuctionEnded?.Invoke();

        Debug.Log($"[AuctionManager] 경매 종료 — P1: {P1.Hand.Count}개/{P1.Points}pt | P2: {P2.Hand.Count}개/{P2.Points}pt");
        Debug.Log($"[AuctionManager] 선 배치: {PlacementFirst} / 선공: {BattleFirst}");

        // 배치 페이즈로 전환
        PlacementManager.I.EnterPlacement(
            p1Hand: new List<PieceData>(P1.Hand),
            p2Hand: new List<PieceData>(P2.Hand),
            firstPlacer: PlacementFirst);
    }

    // ── 선 플레이어·순서 결정 ────────────────────────────

    /// 현재 카드의 선 플레이어 결정
    Team DetermineFirst()
    {
        // 한쪽 이탈 시 남은 쪽이 선
        if (P1.IsEliminated) return Team.Player2;
        if (P2.IsEliminated) return Team.Player1;

        // 낙찰 수 적은 쪽이 선
        if (P1.WonCount != P2.WonCount)
            return P1.WonCount < P2.WonCount ? Team.Player1 : Team.Player2;

        // 동일 시: 최근 낙찰받지 않은 쪽이 선
        // (LastWonCardIndex가 낮을수록 오래된 낙찰)
        if (P1.LastWonCardIndex != P2.LastWonCardIndex)
            return P1.LastWonCardIndex < P2.LastWonCardIndex ? Team.Player1 : Team.Player2;

        // 완전 동일 → 첫 동전 던기기 결과 유지
        return FirstPlayer;
    }

    /// 경매 종료 후 배치 순서·선공 결정
    void DetermineOrder()
    {
        // 먼저 이탈한 플레이어 → 후 배치 + 선공
        // 나중 이탈(or 미이탈) → 선 배치 + 후공
        if (FirstFinisher == Team.None)
        {
            // 동시 종료 (30장 소진)
            FirstFinisher = DetermineTieBreaker();
        }

        // 먼저 종료 → 후 배치(늦게 배치), 선 공격
        PlacementFirst = Opponent(FirstFinisher); // 나중 종료가 선 배치
        BattleFirst    = FirstFinisher;           // 먼저 종료가 선 공격
    }

    /// 동시 종료 타이브레이커
    Team DetermineTieBreaker()
    {
        // 1순위: 낙찰 기물 수 더 많은 쪽 → 먼저 종료
        if (P1.WonCount != P2.WonCount)
            return P1.WonCount > P2.WonCount ? Team.Player1 : Team.Player2;

        // 2순위: 동전 던지기 선 플레이어 → 먼저 종료
        return FirstPlayer;
    }

    // ── 유틸 ─────────────────────────────────────────────

    Team      GetFirst()         => ActiveFirst;
    Team      Opponent(Team t)   => t == Team.Player1 ? Team.Player2 : Team.Player1;
    PlayerState GetState(Team t) => t == Team.Player1 ? P1 : P2;
}