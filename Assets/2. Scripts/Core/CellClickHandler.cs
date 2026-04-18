using System;
using UnityEngine;

/// <summary>
/// 셀 클릭 이벤트 브로커.
///
/// ▶ 변경 이유
///   기존: OnMouseDown 안에서 GameManager를 직접 호출 → 강결합
///   개선: 정적 Action 이벤트를 발행 → GameManager가 구독
///         GameManager가 없어도 컴파일·실행 가능, 테스트 용이
///
/// ▶ 사용법
///   // 구독 (GameManager.Awake 등)
///   CellClickHandler.OnCellClicked += HandleCellClick;
///
///   // 해제 (GameManager.OnDestroy 등)
///   CellClickHandler.OnCellClicked -= HandleCellClick;
/// </summary>
public class CellClickHandler : MonoBehaviour
{
    // ── 정적 이벤트 ─────────────────────────────────────

    /// 어떤 셀이든 클릭되면 (row, col) 을 전달한다.
    public static event Action<int, int> OnCellClicked;

    // ── 인스턴스 데이터 ──────────────────────────────────

    public int Row { get; private set; }
    public int Col { get; private set; }

    public void Init(int r, int c)
    {
        Row = r;
        Col = c;
    }

    // ── 입력 처리 ────────────────────────────────────────

    void OnMouseDown()
    {
#if UNITY_EDITOR
        Debug.Log($"셀 클릭: ({Row}, {Col}) — {BoardManager.Instance.GetCell(Row, Col)}");
#endif
        OnCellClicked?.Invoke(Row, Col);
    }
}