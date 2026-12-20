using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Kéo bức vẽ đã chấm ra khỏi DrawingCanvas. DrawingPanel tự gắn component này lên object
/// DrawingCanvas khi chạy — không cần gắn tay.
///
/// Khi Enabled: nhấn giữ trên canvas rồi kéo → nguyên liệu được "nhấc" lên: chỉ còn phần hình
/// nguyên liệu (ContentUv), THU NHỎ mượt về cỡ một món trong giỏ (ShrinkSize) và dời về giữa
/// con trỏ; canvas trống hẳn. Thả trúng một trong các Targets (Basket, Bin) → Dropped(target);
/// thả chỗ khác → nguyên liệu trở về canvas.
/// DrawingCanvas cũng nhận sự kiện kéo nhưng bỏ qua vì lúc này InputEnabled = false.
/// </summary>
public class CanvasDragSource : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    /// <summary>Bật khi đã chấm xong và được phép kéo đi.</summary>
    public bool Enabled { get; set; }
    /// <summary>Các vùng thả (Basket, Bin).</summary>
    public List<RectTransform> Targets { get; } = new List<RectTransform>();

    /// <summary>Khung chứa hình nguyên liệu trong texture của canvas (UV 0..1). Trống = cả canvas.</summary>
    public Rect ContentUv { get; set; }
    /// <summary>Cạnh dài của hình khi đã thu nhỏ, đơn vị Canvas gốc. 0 = giữ nguyên cỡ.</summary>
    public float ShrinkSize { get; set; }
    /// <summary>Thời gian thu nhỏ (giây).</summary>
    public float ShrinkDuration { get; set; } = 0.15f;

    /// <summary>Thả trúng một vùng thả (tham số = vùng đó).</summary>
    public event Action<RectTransform> Dropped;

    private RawImage _canvasImage;
    private RectTransform _ghost;
    private RectTransform _root;
    private Camera _cam;
    private Vector3 _grabOffset;
    private Vector3 _pointer;
    private Vector2 _startSize, _endSize;
    private float _t;
    private bool _dragging;

    private void Awake()
    {
        _canvasImage = GetComponent<RawImage>();
    }

    public void OnBeginDrag(PointerEventData e)
    {
        if (!Enabled || _canvasImage == null || _canvasImage.texture == null) return;
        Canvas c = GetComponentInParent<Canvas>();
        if (c == null) return;
        Canvas root = c.rootCanvas;
        _root = (RectTransform)root.transform;
        _cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;

        // Phần hình nguyên liệu trên canvas: đổi UV nội dung → khung trong rect của canvas
        var src = (RectTransform)transform;
        Rect view = _canvasImage.uvRect;
        Rect uv = ContentUv.width > 0f && ContentUv.height > 0f ? ContentUv : view;
        Rect r = src.rect;
        float lx = r.xMin + (uv.xMin - view.xMin) / view.width * r.width;
        float ly = r.yMin + (uv.yMin - view.yMin) / view.height * r.height;
        float lw = uv.width / view.width * r.width;
        float lh = uv.height / view.height * r.height;

        var go = new GameObject("DragGhost", typeof(RectTransform), typeof(RawImage), typeof(CanvasGroup));
        _ghost = (RectTransform)go.transform;
        _ghost.SetParent(_root, false);
        _ghost.SetAsLastSibling();                // nằm trên mọi UI khác
        _ghost.pivot = new Vector2(0.5f, 0.5f);
        _ghost.localScale = Vector3.one;
        _ghost.position = src.TransformPoint(new Vector3(lx + lw * 0.5f, ly + lh * 0.5f, 0f));

        // cỡ trên màn hình, quy về đơn vị Canvas gốc
        Vector3 rs = _root.lossyScale, ss = src.lossyScale;
        _startSize = new Vector2(lw * ss.x / rs.x, lh * ss.y / rs.y);
        _endSize = _startSize;
        float longSide = Mathf.Max(_startSize.x, _startSize.y);
        if (ShrinkSize > 0f && longSide > ShrinkSize) _endSize = _startSize * (ShrinkSize / longSide);
        _ghost.sizeDelta = _startSize;

        var img = go.GetComponent<RawImage>();
        img.texture = _canvasImage.texture;
        img.uvRect = uv;
        img.raycastTarget = false;                // để chuột "nhìn xuyên" xuống Basket / Bin
        go.GetComponent<CanvasGroup>().blocksRaycasts = false;

        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_root, e.position, _cam, out Vector3 p))
        {
            _pointer = p;
            _grabOffset = _ghost.position - p;
        }
        else _pointer = _ghost.position;
        _t = 0f;
        _dragging = true;
        SetCanvasVisible(false);                  // nguyên liệu đã được nhấc ra: canvas trống
    }

    public void OnDrag(PointerEventData e)
    {
        if (!_dragging || _ghost == null) return;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_root, e.position, _cam, out Vector3 p))
            _pointer = p;
        Place();
    }

    private void Update()
    {
        if (!_dragging || _ghost == null || _t >= 1f) return;
        _t = ShrinkDuration > 0f ? Mathf.Min(1f, _t + Time.unscaledDeltaTime / ShrinkDuration) : 1f;
        Place();
    }

    /// <summary>Thu nhỏ dần và dời tâm hình về con trỏ.</summary>
    private void Place()
    {
        float k = Mathf.SmoothStep(0f, 1f, _t);
        _ghost.sizeDelta = Vector2.Lerp(_startSize, _endSize, k);
        _ghost.position = _pointer + Vector3.Lerp(_grabOffset, Vector3.zero, k);
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (!_dragging) return;
        RectTransform hit = TargetUnder(e.position);
        Cancel();
        if (hit != null) Dropped?.Invoke(hit);
    }

    /// <summary>Hủy lần kéo đang dở: nguyên liệu trở về canvas.</summary>
    public void Cancel()
    {
        _dragging = false;
        if (_ghost != null) Destroy(_ghost.gameObject);
        _ghost = null;
        SetCanvasVisible(true);
    }

    private void OnDisable() => Cancel();

    private RectTransform TargetUnder(Vector2 screen)
    {
        foreach (RectTransform t in Targets)
        {
            if (t == null || !t.gameObject.activeInHierarchy) continue;
            Canvas c = t.GetComponentInParent<Canvas>();
            Camera cam = c == null || c.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.rootCanvas.worldCamera;
            if (RectTransformUtility.RectangleContainsScreenPoint(t, screen, cam)) return t;
        }
        return null;
    }

    private void SetCanvasVisible(bool visible)
    {
        if (_canvasImage == null) return;
        Color col = _canvasImage.color;
        col.a = visible ? 1f : 0f;                // alpha 0 thay vì tắt RawImage: vẫn nhận sự kiện kéo
        _canvasImage.color = col;
    }
}
