using System;
using UnityEngine;

/// <summary>
/// 배치 페이즈 전용 2D 드래그 컴포넌트.
///
/// ▶ 이전 버전의 문제
///   OnMouseDown/Drag/Up 은 씬에 Physics Raycaster + Collider가 모두 필요하고
///   런타임 AddComponent 환경에서 불안정하다.
///
/// ▶ 개선 방식
///   Update() 에서 직접 Input.GetMouseButtonDown/Up 을 감지.
///   마우스가 이 오브젝트의 SpriteRenderer 위에 있는지는
///   Camera.ScreenToWorldPoint → Bounds.Contains 로 판정 → Collider 불필요.
/// </summary>
public class PlacementDragger : MonoBehaviour
{
    // ── 이벤트 ───────────────────────────────────────────

    /// 마우스를 뗐을 때 발행. (row, col)
    public event Action<int, int> OnDropped;

    // ── 상태 제어 ────────────────────────────────────────

    /// false 이면 드래그 입력을 무시한다 (상대 차례에 PlacementManager가 끈다)
    public bool Interactable { get; set; } = true;

    // ── 내부 상태 ────────────────────────────────────────

    private Camera         _cam;
    private SpriteRenderer _sr;
    private Vector3        _originPos;
    private bool           _dragging;
    private Vector3        _dragOffset; // 클릭 지점과 오브젝트 중심 간의 오프셋

    // ── 초기화 ───────────────────────────────────────────

    void Awake()
    {
        _cam = Camera.main;
        _sr  = GetComponent<SpriteRenderer>();
        if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
    }

    // ── 드래그 루프 ──────────────────────────────────────

    void Update()
    {
        if (!Interactable) return;

        // ── 마우스 누름 ──────────────────────────────────
        if (Input.GetMouseButtonDown(0) && !_dragging)
        {
            var mouseWorld = GetMouseWorldPos();

            // 스프라이트 바운드 안에 마우스가 있으면 드래그 시작
            if (_sr.bounds.Contains(mouseWorld))
            {
                _originPos  = transform.position;
                _dragOffset = transform.position - mouseWorld;
                _dragging   = true;
                _sr.sortingOrder = 10;
            }
        }

        // ── 드래그 중 ────────────────────────────────────
        if (_dragging && Input.GetMouseButton(0))
        {
            var mouseWorld = GetMouseWorldPos();
            transform.position = new Vector3(
                mouseWorld.x + _dragOffset.x,
                mouseWorld.y + _dragOffset.y,
                transform.position.z);
        }

        // ── 마우스 뗌 ────────────────────────────────────
        if (_dragging && Input.GetMouseButtonUp(0))
        {
            _dragging        = false;
            _sr.sortingOrder = 1;

            var mouseWorld = GetMouseWorldPos();
            var (r, c)     = BoardRenderer.I.WorldToGrid(mouseWorld);

            if (r < 0)
            {
                // 보드 밖 → 복귀
                transform.position = _originPos;
                return;
            }

            OnDropped?.Invoke(r, c);
        }
    }

    // ── 유틸 ─────────────────────────────────────────────

    /// 직교 카메라 전용: 마우스 스크린 좌표 → 월드 좌표 (z = 오브젝트 z 평면)
    private Vector3 GetMouseWorldPos()
    {
        float distToPlane = Mathf.Abs(_cam.transform.position.z);
        var world = _cam.ScreenToWorldPoint(new Vector3(
            Input.mousePosition.x,
            Input.mousePosition.y,
            distToPlane));
        return new Vector3(world.x, world.y, transform.position.z);
    }

    /// 드롭 실패 → 원래 위치로 복귀
    public void ReturnToOrigin() => transform.position = _originPos;

    /// 드롭 성공 → 셀 중앙으로 스냅
    public void SnapTo(int r, int c)
    {
        var pos = BoardRenderer.I.GetWorldPos(r, c);
        transform.position = new Vector3(pos.x, pos.y, transform.position.z);
        _originPos = transform.position;
    }
}