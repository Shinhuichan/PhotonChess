using UnityEngine;

/// <summary>
/// 기물 GameObject 생성 전담 정적 유틸리티.
///
/// ▶ 스케일 계산 원리
///   스프라이트의 월드 크기 = 픽셀 너비 / PPU (Pixels Per Unit)
///   따라서 원하는 월드 크기(cellSize)에 맞추려면:
///     scale = cellSize / (픽셀 너비 / PPU)
///           = cellSize * PPU / 픽셀 너비
///
///   이 방식은 PPU가 얼마든, 이미지가 몇 픽셀이든
///   항상 정확히 1칸 크기에 맞게 들어간다.
///
/// ▶ 거인병
///   2×2 칸 크기 = cellSize * 2 + cellGap 으로 계산.
/// </summary>
public static class PieceSpawner
{
    private static readonly Color ColorP1 = new Color(0.30f, 0.75f, 0.40f);
    private static readonly Color ColorP2 = new Color(0.85f, 0.30f, 0.30f);

    // ── 공개 API ─────────────────────────────────────────

    public static PieceBase Spawn(
        PieceData data,
        Team      team,
        int       row,
        int       col,
        Transform parent = null)
    {
        var go = new GameObject($"Piece_{team}_{data.id}");
        if (parent != null) go.transform.SetParent(parent, false);

        // ── SpriteRenderer ────────────────────────────────
        var sr = go.AddComponent<SpriteRenderer>();

        if (data.icon != null)
        {
            sr.sprite = data.icon;
            sr.color  = Color.white;
        }
        else
        {
            sr.sprite = GetWhiteSquare();
            sr.color  = team == Team.Player1 ? ColorP1 : ColorP2;
        }

        sr.sortingOrder = 1;

        // ── 스케일 계산 ───────────────────────────────────
        float cellSize = BoardRenderer.I.cellSize;
        float cellGap  = BoardRenderer.I.cellGap;

        if (data.isGiantPiece)
        {
            float targetSize = cellSize * 2f + cellGap;
            go.transform.localScale = Vector3.one * CalcScale(sr.sprite, targetSize);
        }
        else
        {
            go.transform.localScale = Vector3.one * CalcScale(sr.sprite, cellSize);
        }

        // ── PieceBase ─────────────────────────────────────
        var piece = go.AddComponent<PieceBase>();
        piece.Init(data, team, row, col);

        // ── 월드 위치 설정 ────────────────────────────────
        if (row >= 0 && col >= 0)
            PlaceAt(go, data, row, col);

        return piece;
    }

    public static void MoveToCell(PieceBase piece, int r, int c)
    {
        if (piece == null) return;
        PlaceAt(piece.gameObject, piece.Data, r, c);
    }

    // ── 내부 계산 ────────────────────────────────────────

    /// <summary>
    /// 스프라이트를 targetWorldSize(월드 유닛)에 정확히 맞추는 localScale 값 반환.
    ///
    /// sprite가 null(흰 사각형 fallback)이면 PPU=1, 픽셀=1이므로
    /// worldSize = 1 → scale = targetWorldSize 가 되어 기존과 동일하게 동작.
    /// </summary>
    private static float CalcScale(Sprite sprite, float targetWorldSize)
    {
        if (sprite == null) return targetWorldSize;

        // 스프라이트 월드 크기 = 픽셀 너비 / PPU
        // 정사각형이 아닌 경우 너비 기준으로 맞춤 (높이가 더 크면 초과됨)
        // → 양쪽 모두 셀 안에 들어오도록 min(width, height) 기준 사용
        float ppu         = sprite.pixelsPerUnit;
        float spriteW     = sprite.rect.width  / ppu;
        float spriteH     = sprite.rect.height / ppu;
        float spriteSize  = Mathf.Max(spriteW, spriteH); // 가장 큰 쪽 기준

        if (spriteSize <= 0f) return targetWorldSize;

        return targetWorldSize / spriteSize;
    }

    private static void PlaceAt(GameObject go, PieceData data, int r, int c)
    {
        float cellSize = BoardRenderer.I.cellSize;
        float cellGap  = BoardRenderer.I.cellGap;
        var   wp       = BoardRenderer.I.GetWorldPos(r, c);

        if (data.isGiantPiece)
        {
            float step = cellSize + cellGap;
            wp += new Vector3(step * 0.5f, step * 0.5f, 0f);
        }

        go.transform.position = new Vector3(wp.x, wp.y, -0.1f);
    }

    // ── 흰 사각형 fallback ───────────────────────────────

    private static Sprite _whiteSquare;

    private static Sprite GetWhiteSquare()
    {
        if (_whiteSquare != null) return _whiteSquare;
        var tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        // PPU=1, 크기=1px → 월드 크기 1유닛 → CalcScale이 정확히 cellSize 반환
        _whiteSquare = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return _whiteSquare;
    }
}