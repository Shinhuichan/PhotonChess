using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 게임 UI 전체를 제어하는 컨트롤러.
///
/// ▶ UIManager 그룹 구조 (Inspector에서 등록)
///   "AuctionPanel"
///     - text:   "CardName", "CardScore", "CardIndex",
///               "P1Points", "P1Count", "P2Points", "P2Count",
///               "CurrentBid", "BidInfo", "TurnInfo"
///     - button: "BidBtn", "PassBtn", "MinPriceBtn"
///     - input:  "BidInput"
///     - obj:    "AuctionPanel" (패널 루트), "MinPriceBtnObj"
///
///   "BattleHUD"
///     - text:   "TurnTeam", "TurnCount", "P1Points", "P2Points"
///     - obj:    "BattleHUD"
///
///   "PieceInfoPanel"
///     - text:   "PieceName", "PieceDesc", "PieceStats"
///     - image:  "PieceIcon"
///     - obj:    "PieceInfoPanel"
///
///   "GameOverPanel"
///     - text:   "ResultText", "SubText"
///     - button: "RestartBtn"
///     - obj:    "GameOverPanel"
///
/// ▶ 사용법
///   - 씬에 이 컴포넌트를 부착하면 AuctionManager·GameManager 이벤트를 구독하여 자동 갱신.
///   - UIManager Inspector에 위 그룹 이름으로 UI 요소들을 등록해야 한다.
/// </summary>
public class GameUIController : SingletonBehaviour<GameUIController>
{
    protected override bool IsDontDestroy() => false;

    // ── UIManager 그룹 이름 상수 ─────────────────────────

    private const string AUCTION    = "AuctionPanel";
    private const string HUD        = "BattleHUD";
    private const string PIECE_INFO = "PieceInfoPanel";
    private const string GAME_OVER  = "GameOverPanel";

    // ── 생명주기 ─────────────────────────────────────────

    void Start()
    {
        // 모든 패널 숨기기
        HideAll();

        // 이벤트 구독
        SubscribeAuctionEvents();
        SubscribeGameEvents();

        // 현재 페이즈에 맞게 초기 표시
        RefreshPhase();
    }

    void OnDestroy()
    {
        UnsubscribeAuctionEvents();
    }

    // ── 페이즈 전환 ──────────────────────────────────────

    void HideAll()
    {
        SetPanel(AUCTION,    false);
        SetPanel(HUD,        false);
        SetPanel(PIECE_INFO, false);
        SetPanel(GAME_OVER,  false);
    }

    void RefreshPhase()
    {
        var phase = GameManager.I?.Phase ?? GamePhase.Auction;
        switch (phase)
        {
            case GamePhase.Auction:    ShowAuctionPanel(); break;
            case GamePhase.Placement:  HideAll();          break;
            case GamePhase.Battle:     ShowBattleHUD();    break;
            case GamePhase.GameOver:   /* OnGameOver가 처리 */ break;
        }
    }

    // ══════════════════════════════════════════════════════
    //  경매 패널
    // ══════════════════════════════════════════════════════

    void SubscribeAuctionEvents()
    {
        if (AuctionManager.I == null) return;
        AuctionManager.I.OnCardRevealed      += OnCardRevealed;
        AuctionManager.I.OnBidPlaced         += OnBidPlaced;
        AuctionManager.I.OnCardWon           += OnCardWon;
        AuctionManager.I.OnCardPassed        += OnCardPassed;
        AuctionManager.I.OnPlayerEliminated  += OnPlayerEliminated;
        AuctionManager.I.OnAuctionEnded      += OnAuctionEnded;
    }

    void UnsubscribeAuctionEvents()
    {
        if (AuctionManager.I == null) return;
        AuctionManager.I.OnCardRevealed      -= OnCardRevealed;
        AuctionManager.I.OnBidPlaced         -= OnBidPlaced;
        AuctionManager.I.OnCardWon           -= OnCardWon;
        AuctionManager.I.OnCardPassed        -= OnCardPassed;
        AuctionManager.I.OnPlayerEliminated  -= OnPlayerEliminated;
        AuctionManager.I.OnAuctionEnded      -= OnAuctionEnded;
    }

    void ShowAuctionPanel()
    {
        SetPanel(AUCTION, true);
        SetPanel(HUD,     false);

        // 버튼 연결
        var ui = UIManager.I;
        ui.TrySetOnClick(AUCTION, "BidBtn",      OnClickBid);
        ui.TrySetOnClick(AUCTION, "PassBtn",     OnClickPass);
        ui.TrySetOnClick(AUCTION, "MinPriceBtn", OnClickMinPrice);

        RefreshAuctionUI();
    }

    void RefreshAuctionUI()
    {
        if (AuctionManager.I == null) return;
        var am = AuctionManager.I;
        var ui = UIManager.I;

        // 포인트·낙찰 수
        ui.TrySetText(AUCTION, "P1Points", $"{am.P1.Points}pt");
        ui.TrySetText(AUCTION, "P2Points", $"{am.P2.Points}pt");
        ui.TrySetText(AUCTION, "P1Count",  $"{am.P1.WonCount}개");
        ui.TrySetText(AUCTION, "P2Count",  $"{am.P2.WonCount}개");

        // 현재 카드
        var card = am.CurrentCard;
        if (card != null)
        {
            ui.TrySetText(AUCTION, "CardName",  card.pieceName);
            ui.TrySetText(AUCTION, "CardScore", $"최소 {card.score}pt");
            ui.TrySetText(AUCTION, "CardIndex",
                $"[{am.CardIndex + 1}/{AuctionManager.DECK_SIZE}]");
        }

        // 현재 입찰가
        ui.TrySetText(AUCTION, "CurrentBid",
            am.CurrentBid > 0 ? $"현재가 {am.CurrentBid}pt" : "입찰 없음");

        // 선 플레이어 표시
        ui.TrySetText(AUCTION, "TurnInfo", $"선: {am.ActiveFirst}");

        // 이탈한 플레이어 버튼 처리
        bool p1Out = am.P1.IsEliminated;
        bool p2Out = am.P2.IsEliminated;

        // 최소가 낙찰 버튼: 상대가 이탈했을 때만 표시
        bool showMinPrice = (p1Out || p2Out) && !(p1Out && p2Out);
        ui.TrySetActive(AUCTION, "MinPriceBtnObj", showMinPrice);
    }

    // ── 경매 이벤트 콜백 ─────────────────────────────────

    void OnCardRevealed(PieceData card)
    {
        UIManager.I.ShowToast($"새 카드: {card.pieceName} (최소 {card.score}pt)");
        RefreshAuctionUI();
    }

    void OnBidPlaced(Team team, int amount)
    {
        UIManager.I.TrySetText(AUCTION, "BidInfo", $"{team} {amount}pt 입찰");
        RefreshAuctionUI();
    }

    void OnCardWon(Team team, PieceData card)
    {
        UIManager.I.ShowToast($"{team} 낙찰: {card.pieceName}");
        RefreshAuctionUI();
    }

    void OnCardPassed(PieceData card)
    {
        UIManager.I.ShowToast($"유찰: {card.pieceName}");
        RefreshAuctionUI();
    }

    void OnPlayerEliminated(Team team)
    {
        UIManager.I.ShowToast($"{team} 경매 이탈");
        RefreshAuctionUI();
    }

    void OnAuctionEnded()
    {
        UIManager.I.ShowToast("경매 종료 → 배치 페이즈");
        SetPanel(AUCTION, false);
    }

    // ── 경매 버튼 콜백 ───────────────────────────────────

    void OnClickBid()
    {
        if (AuctionManager.I == null) return;
        var ui = UIManager.I;

        // 입력 필드에서 금액 읽기
        long amount = ui.GetInputValueInt(AUCTION, "BidInput");
        if (amount <= 0)
        {
            ui.ShowToast("입찰 금액을 입력하세요");
            return;
        }

        // 로컬 테스트: 현재 선 플레이어로 입찰
        AuctionManager.I.PlaceBid(AuctionManager.I.ActiveFirst, (int)amount);
    }

    void OnClickPass()
    {
        AuctionManager.I?.PlaceBid(AuctionManager.I.ActiveFirst, -1);
    }

    void OnClickMinPrice()
    {
        if (AuctionManager.I == null) return;
        var am = AuctionManager.I;
        // 남은 플레이어가 최소가 낙찰
        Team remaining = am.P1.IsEliminated ? Team.Player2 : Team.Player1;
        am.TakeatMinPrice(remaining);
    }

    // ══════════════════════════════════════════════════════
    //  전투 HUD
    // ══════════════════════════════════════════════════════

    void SubscribeGameEvents()
    {
        // GameManager 이벤트는 직접 폴링 (Update) 또는 이벤트 추가 예정
        // 현재는 Update에서 주기적으로 갱신
    }

    void ShowBattleHUD()
    {
        SetPanel(HUD,        true);
        SetPanel(AUCTION,    false);
        SetPanel(GAME_OVER,  false);
        RefreshBattleHUD();
    }

    void RefreshBattleHUD()
    {
        if (GameManager.I == null) return;
        var gm = GameManager.I;
        var ui = UIManager.I;

        ui.TrySetText(HUD, "TurnTeam",  $"{gm.TurnTeam} 턴");
        ui.TrySetText(HUD, "TurnCount", $"턴 {gm.TurnCount} / {gm.drawTurnLimit}");
    }

    // ══════════════════════════════════════════════════════
    //  기물 정보 패널
    // ══════════════════════════════════════════════════════

    /// 기물 클릭 시 외부에서 호출
    public void ShowPieceInfo(PieceBase piece)
    {
        if (piece == null) { HidePieceInfo(); return; }
        var ui   = UIManager.I;
        var data = piece.Data;

        SetPanel(PIECE_INFO, true);
        ui.TrySetText(PIECE_INFO, "PieceName", data.pieceName);
        ui.TrySetText(PIECE_INFO, "PieceDesc", data.description);
        ui.TrySetText(PIECE_INFO, "PieceStats",
            $"시야 {data.visionRange}칸\n" +
            $"이동 {data.moveType}\n" +
            $"공격 {data.attackType}" +
            (piece.IsBound ? $"\n[속박 {piece.BoundTurnsRemaining}턴]" : "") +
            (piece.ExtraActionsQueued > 0 ? $"\n[추가행동 x{piece.ExtraActionsQueued}]" : "") +
            (piece.IsStealthed ? "\n[은신 중]" : ""));

        if (data.icon != null)
            ui.TrySetSprite(PIECE_INFO, "PieceIcon", data.icon);
    }

    public void HidePieceInfo() => SetPanel(PIECE_INFO, false);

    // ══════════════════════════════════════════════════════
    //  게임오버 패널
    // ══════════════════════════════════════════════════════

    public void ShowGameOver(Team winner)
    {
        HideAll();
        SetPanel(GAME_OVER, true);

        var ui = UIManager.I;
        ui.TrySetText(GAME_OVER, "ResultText", $"{winner} 승리!");
        ui.TrySetText(GAME_OVER, "SubText",    "게임이 종료되었습니다.");
        ui.TrySetOnClick(GAME_OVER, "RestartBtn", OnClickRestart);
    }

    public void ShowDraw()
    {
        HideAll();
        SetPanel(GAME_OVER, true);

        var ui = UIManager.I;
        ui.TrySetText(GAME_OVER, "ResultText", "무승부");
        ui.TrySetText(GAME_OVER, "SubText",    $"{GameManager.I.drawTurnLimit}턴 초과");
        ui.TrySetOnClick(GAME_OVER, "RestartBtn", OnClickRestart);
    }

    void OnClickRestart()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }

    // ══════════════════════════════════════════════════════
    //  Update — 전투 HUD 주기 갱신
    // ══════════════════════════════════════════════════════

    void Update()
    {
        if (GameManager.I != null && GameManager.I.Phase == GamePhase.Battle)
            RefreshBattleHUD();
    }

    // ── 유틸 ─────────────────────────────────────────────

    void SetPanel(string group, bool active) =>
        UIManager.I?.TrySetActive(group, group, active);
}