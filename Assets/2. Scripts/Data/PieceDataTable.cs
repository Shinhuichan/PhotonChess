using UnityEngine;
using System.Collections.Generic;

[CreateAssetMenu(fileName = "PieceDataTable", menuName = "Game/Piece Data Table")]
public class PieceDataTable : ScriptableObject
{
    public List<PieceData> allPieces;

    // ── 캐시 ─────────────────────────────────────────────

    private Dictionary<PieceId, PieceData> _cache;

    public PieceData Get(PieceId id)
    {
        if (_cache == null) BuildCache();
        return _cache.TryGetValue(id, out var data) ? data : null;
    }

    private void BuildCache()
    {
        _cache = new Dictionary<PieceId, PieceData>();
        foreach (var p in allPieces)
            if (p != null) _cache[p.id] = p;
    }

    private void OnValidate() => _cache = null;

    // ── 경매용 API ───────────────────────────────────────

    /// 황제를 제외한 경매 가능 기물 목록
    public List<PieceData> GetAuctionPieces()
    {
        var result = new List<PieceData>();
        foreach (var p in allPieces)
            if (p != null && p.id != PieceId.Emperor) result.Add(p);
        return result;
    }

    /// 카드풀 46장을 규칙서 구성표대로 생성한다.
    /// 각 기물의 score 필드를 기준으로 카드 장수를 결정한다.
    ///
    /// 규칙서 카드 수:
    ///   거인병(1), 기마병(2), 포병(2), 전령(2), 암살병(2), 쌍검병(2),
    ///   창기병(3), 공성추(3), 사슬병(3),
    ///   창병(4), 궁병(4), 자객(4), 결사대(4), 방패병(4),
    ///   민병(6)
    public List<PieceData> BuildFullCardPool()
    {
        var pool = new List<PieceData>();

        // PieceId별 카드 장수 정의
        var cardCount = new Dictionary<PieceId, int>
        {
            { PieceId.Giant,        1 },
            { PieceId.Cavalry,      2 },
            { PieceId.Cannon,       2 },
            { PieceId.Herald,       2 },
            { PieceId.Assassin,     2 },
            { PieceId.TwinBlade,    2 },
            { PieceId.LancerRider,  3 },
            { PieceId.SiegeRam,     3 },
            { PieceId.ChainSoldier, 3 },
            { PieceId.Lancer,       4 },
            { PieceId.Archer,       4 },
            { PieceId.Assassin2,    4 },
            { PieceId.Kamikaze,     4 },
            { PieceId.Shield,       4 },
            { PieceId.Militia,      6 },
        };

        if (_cache == null) BuildCache();

        foreach (var (id, count) in cardCount)
        {
            if (!_cache.TryGetValue(id, out var data)) continue;
            for (int i = 0; i < count; i++)
                pool.Add(data);
        }

        return pool; // 총 46장
    }

    /// 전체 카드풀 46장을 셔플 후 앞에서 30장 선택.
    /// 거인병 등장 보정 적용.
    public List<PieceData> GetAuctionDeck(int deckSize = 30)
    {
        var pool = BuildFullCardPool();
        pool.Shuffle();

        var deck = pool.Count <= deckSize
            ? new List<PieceData>(pool)
            : pool.GetRange(0, deckSize);

        ApplyGiantCorrection(deck);
        return deck;
    }

    /// 거인병 등장 보정:
    /// 덱에 거인병이 있는데 포병·공성추가 하나도 없으면
    /// 비공성 기물 카드 1장을 공성 기물 카드로 교체한다.
    private void ApplyGiantCorrection(List<PieceData> deck)
    {
        bool hasGiant   = false;
        bool hasSiege   = false;

        foreach (var d in deck)
        {
            if (d.id == PieceId.Giant)                                hasGiant = true;
            if (d.id == PieceId.Cannon || d.id == PieceId.SiegeRam)  hasSiege = true;
        }

        if (!hasGiant || hasSiege) return;

        // 공성 기물 후보 (포병·공성추)
        var siegeCandidates = new List<PieceData>();
        if (_cache != null)
        {
            if (_cache.TryGetValue(PieceId.Cannon,   out var c)) siegeCandidates.Add(c);
            if (_cache.TryGetValue(PieceId.SiegeRam, out var s)) siegeCandidates.Add(s);
        }
        if (siegeCandidates.Count == 0) return;

        // 교체 대상: 비공성 기물 중 무작위 1장
        var nonSiege = new List<int>();
        for (int i = 0; i < deck.Count; i++)
            if (deck[i].id != PieceId.Giant &&
                deck[i].id != PieceId.Cannon &&
                deck[i].id != PieceId.SiegeRam)
                nonSiege.Add(i);

        if (nonSiege.Count == 0) return;

        int replaceIdx   = nonSiege[Random.Range(0, nonSiege.Count)];
        var replacement  = siegeCandidates[Random.Range(0, siegeCandidates.Count)];
        deck[replaceIdx] = replacement;

        Debug.Log($"[PieceDataTable] 거인병 보정: {deck[replaceIdx].pieceName} → {replacement.pieceName}");
    }
}