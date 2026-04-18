// ── 지형 ────────────────────────────────────────────────
public enum CellType { Empty, Wall }

// ── 팀 ──────────────────────────────────────────────────
public enum Team { None, Player1, Player2 }

// ── 이동 유형 ────────────────────────────────────────────
public enum MoveType
{
    Linear,      // 직선형        — 기마병(상하좌우), 창기병(대각), 공성추(상하좌우 최대2)
    Leap,        // 도약형        — 암살병(象형), 쌍검병(8방향 +1칸)
    Short,       // 단거리형      — 민병·방패병·결사대·전령·황제·포병·궁병 (상하좌우 1칸)
    SiegeMove,   // 이동→공격형   — 공성추·사슬병 (이동 후 공격/속박 수행)
    Giant,       // 2×2 특수      — 거인병
    DiagLinear,  // 대각 직선형   — 사슬병 이동 (대각 최대 2칸, 비도약)
}

// ── 공격 유형 ────────────────────────────────────────────
public enum AttackType
{
    None,        // 공격 불가     — 황제, 방패병, 결사대, 전령, 사슬병(속박만)
    MeleeMove,   // 이동=공격     — 기마병, 창기병, 창병, 암살병, 민병, 쌍검병, 자객
    Cannon,      // 포형          — 포병 (다리 기물 필요, 공성 가능)
    Ranged,      // 원거리        — 궁병 (직선·대각 2~3칸)
    AreaLinear,  // 방향선택 광역 — 거인병 (직선 3칸)
    Siege,       // 공성          — 공성추 (이동 후 이동 방향 1칸, 벽 파괴·거인병 제거)
    Bind,        // 속박          — 사슬병 (이동 후 직선 1~2칸, 2턴 이동 불가)
}

// ── 기물 ID ──────────────────────────────────────────────
public enum PieceId
{
    // ── v1.0 기물 ──────────────────────────────────────
    Emperor,      // 황제
    Cavalry,      // 기마병
    Giant,        // 거인병
    Herald,       // 전령
    LancerRider,  // 창기병
    Lancer,       // 창병
    Cannon,       // 포병
    Assassin,     // 암살병
    Archer,       // 궁병
    TwinBlade,    // 쌍검병
    Assassin2,    // 자객
    Kamikaze,     // 결사대
    Militia,      // 민병
    Shield,       // 방패병

    // ── v1.3 신규 기물 ─────────────────────────────────
    SiegeRam,     // 공성추 — 이동→공성 공격 (상하좌우 최대2칸 이동, 이동방향 1칸 공성)
    ChainSoldier, // 사슬병 — 이동→속박 (대각 최대2칸 이동, 직선 1~2칸 속박)
}

// ── 게임 페이즈 ──────────────────────────────────────────
public enum GamePhase
{
    Lobby,
    Auction,     // 경매
    Placement,   // 배치
    Battle,      // 전투
    GameOver
}

// ── 방향 ─────────────────────────────────────────────────
public enum DirectionType
{
    Up, Down, Left, Right,
    UpLeft, UpRight, DownLeft, DownRight
}