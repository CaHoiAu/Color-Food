using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Kéo bức vẽ đã chấm ra khỏi DrawingCanvas. DrawingPanel tự gắn component này lên object
/// DrawingCanvas khi chạy — không cần gắn tay.
///
/// Khi Enabled: nhấn giữ trên canvas rồi kéo → nguyên liệu được "nhấc" lên, GIỮ NGUYÊN kích
/// thước và chỗ đã cầm, bay theo tay; canvas trống hẳn. Thả trúng một trong các Targets
/// (Basket, Bin) → Dropped(target); thả chỗ khác → nguyên liệu trở về canvas.
/// DrawingCanvas cũng nhận sự kiện kéo nhưng bỏ qua vì lúc này InputEnabled = false.
/// </summary>
public class CanvasDragSource : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    /// <summary>Bật khi đã chấm xong và được phép kéo đi.</summary>
    public bool Enabled { get; set; }
    /// <summary>Các vùng thả (Basket, Bin).</summary>
    public List<RectTransform> Targets { get; } = new List<RectTransform>();

    /// <summary>Thả trúng một vùng thả (tham số = vùng đó).</summary>
    public event Action<RectTransform> Dropped;

    private RawImage _canvasImage;
    private RectTransform _ghost;
    private RectTransform _root;
    private Camera _cam;
    private Vector3 _grabOffset;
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

        // Bản sao y hệt canvas: cùng hình, cùng kích thước trên màn hình, cùng vị trí
        var src = (RectTransform)transform;
        var go = new GameObject("DragGhost", typeof(RectTransform), typeof(RawImage), typeof(CanvasGroup));
        _ghost = (RectTransform)go.transform;
        _ghost.SetParent(_root, false);
        _ghost.SetAsLastSibling();                // nằm trên mọi UI khác
        _ghost.pivot = src.pivot;
        _ghost.sizeDelta = src.rect.size;
        Vector3 rs = _root.lossyScale, ss = src.lossyScale;
        _ghost.localScale = new Vector3(ss.x / rs.x, ss.y / rs.y, 1f);
        _ghost.position = src.position;

        var img = go.GetComponent<RawImage>();
        img.texture = _canvasImage.texture;
        img.uvRect = _canvasImage.uvRect;
        img.raycastTarget = false;                // để chuột "nhìn xuyên" xuống Basket / Bin
        go.GetComponent<CanvasGroup>().blocksRaycasts = false;

        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_root, e.position, _cam, out Vector3 p))
            _grabOffset = _ghost.position - p;
        _dragging = true;
        SetCanvasVisible(false);                  // nguyên liệu đã được nhấc ra: canvas trống
    }

    public void OnDrag(PointerEventData e)
    {
        if (!_dragging || _ghost == null) return;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_root, e.position, _cam, out Vector3 p))
            _ghost.position = p + _grabOffset;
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
