using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasGroup))]
public class DraggableUI : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerDownHandler
{
    [Header("Target")]
    [SerializeField] private RectTransform targetRect; // 이동시킬 패널

    [Header("Drag Settings")]
    [Tooltip("비워두면 창 전체를 드래그할 수 있습니다. 특정 영역(타이틀 바 등)을 할당하면 해당 영역을 잡았을 때만 드래그됩니다.")]
    [SerializeField] private RectTransform dragHandleRect; // 🌟 신규: 타이틀 바 드래그 영역
    [SerializeField] private bool keepInScreen = true;
    [SerializeField] private float screenPadding = 10f; // 🌟 신규: 화면 가장자리 여백 픽셀
    [Range(0.1f, 1f)] [SerializeField] private float dragAlpha = 0.8f;

    [Header("Scale Settings")]
    [SerializeField] private float minimizedScale = 0.7f; // ScaleDown 시 비율
    [SerializeField] private float maximizedScale = 1.2f; // ScaleUp 시 비율
    
    [Header("Close & Animation Settings")]
    [SerializeField] private bool closeOnBackgroundClick = false; 
    [Tooltip("창이 열리거나 닫힐 때의 페이드 애니메이션 시간입니다. 0이면 즉시 켜지고 꺼집니다.")]
    [SerializeField] private float fadeDuration = 0.2f; // 🌟 신규: 페이드 시간

    private Canvas _canvas;
    private CanvasGroup _canvasGroup;
    private Vector2 _originalLocalPointerPosition;
    private Vector2 _originalPanelLocalPosition;
    private Vector3 _defaultScale;
    private Coroutine _fadeCoroutine; // 🌟 신규: 애니메이션 코루틴 추적용

    private void Awake()
    {
        if (targetRect == null) targetRect = GetComponent<RectTransform>();
        _canvas = GetComponentInParent<Canvas>();
        
        // 최상위 캔버스 찾기
        if (_canvas != null && _canvas.rootCanvas != null) _canvas = _canvas.rootCanvas;

        _canvasGroup = GetComponent<CanvasGroup>();
        if (_canvasGroup == null) _canvasGroup = gameObject.AddComponent<CanvasGroup>();

        _defaultScale = targetRect.localScale;

        // 🌟 [추가] 부모 배경 클릭 감지 이벤트 동적 연결
        if (closeOnBackgroundClick && targetRect.parent != null)
        {
            BackgroundClickHandler bgHandler = targetRect.parent.GetComponent<BackgroundClickHandler>();
            if (bgHandler == null) bgHandler = targetRect.parent.gameObject.AddComponent<BackgroundClickHandler>();
            
            // 이벤트 등록
            bgHandler.onBackgroundClicked += CloseUI;
        }
    }

    // 🌟 [신규 추가] UI가 활성화될 때 페이드 인 애니메이션 실행
    private void OnEnable()
    {
        if (_canvasGroup == null) _canvasGroup = GetComponent<CanvasGroup>();
        if (_canvasGroup == null) return;

        if (_fadeCoroutine != null) StopCoroutine(_fadeCoroutine);
        
        if (fadeDuration > 0f) 
            _fadeCoroutine = StartCoroutine(FadeRoutine(1f, true));
        else 
        { 
            _canvasGroup.alpha = 1f; 
            _canvasGroup.blocksRaycasts = true; 
        }
    }

    // 🌟 [수정된 메서드 전체 교체] 뒷배경 클릭 시 창이 닫히는 현상 차단 (배우 유추 조건 추가)
    public void CloseUI()
    {
        if (targetRect != null && gameObject.activeInHierarchy)
        {
            if (_fadeCoroutine != null) StopCoroutine(_fadeCoroutine);

            if (fadeDuration > 0f) 
                _fadeCoroutine = StartCoroutine(FadeRoutine(0f, false));
            else 
                targetRect.gameObject.SetActive(false);
        }
    }

    // 🌟 [신규 추가] 투명도 조절 및 터치 방어 코루틴
    private System.Collections.IEnumerator FadeRoutine(float targetAlpha, bool isOpening)
    {
        // 닫히는 중일 때는 버튼 클릭을 즉시 막고, 열리는 중일 때는 애니메이션이 끝나기 전까지 막습니다.
        _canvasGroup.blocksRaycasts = false; 

        float startAlpha = _canvasGroup.alpha;
        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            _canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / fadeDuration);
            yield return null;
        }

        _canvasGroup.alpha = targetAlpha;
        
        if (isOpening) 
        {
            _canvasGroup.blocksRaycasts = true; // 다 열리면 클릭 허용
        }
        else 
        {
            targetRect.gameObject.SetActive(false); // 다 닫히면 오브젝트 비활성화
            _canvasGroup.blocksRaycasts = true; // 나중에 다시 열릴 때를 위해 원복
        }
    }

    // 🌟 [신규 추가] 클릭한 곳이 드래그 가능한 영역인지 판별
    private bool IsPointerValidForDrag(PointerEventData eventData)
    {
        // 핸들이 아예 할당되지 않았거나 비활성화 상태면 창 전체 드래그 허용
        if (dragHandleRect == null || !dragHandleRect.gameObject.activeInHierarchy) return true;
        
        // 할당되어 있다면 클릭한 위치가 핸들 영역 내부인지 검사
        return RectTransformUtility.RectangleContainsScreenPoint(dragHandleRect, eventData.position, eventData.pressEventCamera);
    }

    // 🌟 [이하 기존 드래그 이벤트 메서드 전체 교체] (IsPointerValidForDrag 방어 코드 추가)
    public void OnPointerDown(PointerEventData eventData)
    {
        if (!IsPointerValidForDrag(eventData)) return; // 영역 밖 클릭 무시
        targetRect.SetAsLastSibling();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (!IsPointerValidForDrag(eventData)) return;

        _canvasGroup.alpha = dragAlpha;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            targetRect.parent as RectTransform,
            eventData.position,
            eventData.pressEventCamera,
            out _originalLocalPointerPosition);
        _originalPanelLocalPosition = targetRect.localPosition;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!IsPointerValidForDrag(eventData)) return;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            targetRect.parent as RectTransform,
            eventData.position,
            eventData.pressEventCamera,
            out Vector2 localPointerPosition))
        {
            // 🌟 [버그 수정] Vector2 간의 연산으로 명확히 지정하여 모호성 에러 해결
            Vector2 offsetToOriginal = localPointerPosition - _originalLocalPointerPosition;
            
            // 기존의 Z축 값을 유지하면서 X, Y 값만 더하여 Vector3로 안전하게 할당
            targetRect.localPosition = new Vector3(
                _originalPanelLocalPosition.x + offsetToOriginal.x, 
                _originalPanelLocalPosition.y + offsetToOriginal.y, 
                targetRect.localPosition.z
            );
        }

        if (keepInScreen) ClampToWindow();
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!IsPointerValidForDrag(eventData)) return;

        _canvasGroup.alpha = 1f;
        if (keepInScreen) ClampToWindow();
    }

    // =========================================================
    // 🌟 [기능 복구] Scale 관련 함수들
    // =========================================================

    public void ScaleDown()
    {
        targetRect.localScale = _defaultScale * minimizedScale;
        if (keepInScreen) ClampToWindow(); // 크기가 변했으니 위치 재조정
    }

    public void ScaleUp()
    {
        targetRect.localScale = _defaultScale * maximizedScale;
        if (keepInScreen) ClampToWindow();
    }

    public void ScaleReset()
    {
        targetRect.localScale = _defaultScale;
        if (keepInScreen) ClampToWindow();
    }

    // =========================================================

    // 🌟 [수정된 메서드 전체 교체] 패딩(여백) 적용하여 화면에 가두기
    private void ClampToWindow()
    {
        RectTransform parentRect = targetRect.parent as RectTransform;
        if (parentRect == null) return;

        Vector2 size = targetRect.rect.size;
        Vector2 pivot = targetRect.pivot;
        Vector3 currentScale = targetRect.localScale;
        
        Rect parentBounds = parentRect.rect;
        Vector2 pos = targetRect.anchoredPosition;

        float effectiveWidth = size.x * currentScale.x;
        float effectiveHeight = size.y * currentScale.y;

        // 🌟 패딩(screenPadding) 값 적용하여 영역 제한
        float minX = parentBounds.xMin + (effectiveWidth * pivot.x) + screenPadding;
        float maxX = parentBounds.xMax - (effectiveWidth * (1 - pivot.x)) - screenPadding;
        float minY = parentBounds.yMin + (effectiveHeight * pivot.y) + screenPadding;
        float maxY = parentBounds.yMax - (effectiveHeight * (1 - pivot.y)) - screenPadding;

        pos.x = Mathf.Clamp(pos.x, minX, maxX);
        pos.y = Mathf.Clamp(pos.y, minY, maxY);

        targetRect.anchoredPosition = pos;
    }
}

// 🌟 [추가] 배경 클릭 감지용 헬퍼 클래스
public class BackgroundClickHandler : MonoBehaviour, IPointerClickHandler
{
    public System.Action onBackgroundClicked;

    public void OnPointerClick(PointerEventData eventData)
    {
        // 클릭된 대상이 정확히 부모 오브젝트(배경) 자신일 때만 실행 (팝업 내부 클릭 시 무시)
        if (eventData.pointerPress == gameObject)
        {
            onBackgroundClicked?.Invoke();
        }
    }
}