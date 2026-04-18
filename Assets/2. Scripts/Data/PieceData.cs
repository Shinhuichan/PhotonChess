using UnityEngine;

[CreateAssetMenu(fileName = "PieceData_", menuName = "Game/Piece Data")]
public class PieceData : ScriptableObject
{
    [Header("기본 정보")]
    public PieceId id;
    public string pieceName;
    [TextArea(2, 4)]
    public string description;
    public Sprite icon;

    [Header("경매 & 시야")]
    public int score;         // 경매 점수 (황제 = 0)
    public int visionRange;   // 시야 범위 (칸)

    [Header("이동")]
    public MoveType moveType;
    public int moveRange;     // 최대 이동 거리 (Linear일 때 사용, 0 = 무제한)
    public bool isFixed;      // true = 이동 불가 (설치형)

    [Header("공격")]
    public AttackType attackType;
    public int attackRangeMin; // 최소 공격 거리 (궁병 = 2)
    public int attackRangeMax; // 최대 공격 거리 (포병 = 6)

    [Header("특수 능력")]
    public bool isInvincible;     // 방패병 — 잡힐 수 없음
    public bool isStealth;        // 자객 — 은신 가능
    public bool hasChainAction;   // 쌍검병 — 잡으면 추가행동
    public bool isSuicideSupport; // 결사대 — 자폭으로 아군 추가행동
    public bool isGiantPiece;     // 거인병 — 2×2 점유
    public bool isGameTarget;     // 황제 — 잡히면 패배

    [Header("크기 (거인병 전용)")]
    public Vector2Int size = Vector2Int.one; // 일반=1,1 / 거인병=2,2
}