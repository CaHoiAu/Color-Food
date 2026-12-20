using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Hình một món đã nấu: TAP được (Tapped) và KÉO được. Thả xuống → Dropped(view, điểm màn hình):
/// trả true = nơi thả đã nhận món; false = món bay về chỗ cũ.
/// Kéo thì không tính là tap (EventSystem tự bỏ click khi đã kéo).
/// </summary>
[RequireComponent(typeof(RawImage))]
public class DishView : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public CookedDish Dish { get; private set; }
    public event Action<DishView> Tapped;
    public Func<DishView, Vector2, bool> Dropped;

    public float returnDuration = 0.15f;

    private RawImage _image;
    private RectTransform _ghost;
    private RectTransform _root;
    private Camera _cam;
    private Vector3 _grabOffset;
    private bool _dragging;

    public RectTransform Rect => (RectTransform)transform;

    public static DishView Create(Transform parent, CookedDish dish, float side)
    {
        RectTransform rt = KitchenUi.NewRect("Dish_" + dish.Name, parent, typeof(RawImage), typeof(DishView));
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        var v = rt.GetComponent<DishView>();
        v.Dish = dish;
        v.Refresh(side);
        return v;
    }

    private void Awake() => _image = GetComponent<RawImage>();

    /// <summary>Vẽ lại hình (sau khi món bị cháy...). side = cạnh ô chứa.</summary>
    public void Refresh(float side)
    {
        if (_image == null) _image = GetComponent<RawImage>();
        _image.texture = Dish.Texture;
        _image.uvRect = Dish.Uv;
        Color c = Dish.Tint;
        c.a = _dragging ? 0f : 1f;
        _image.color = c;
        Rect.sizeDelta = KitchenUi.FitSize(Dish.Texture, Dish.Uv, side);
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (!e.dragging) Tapped?.Invoke(this);
    }

    public void OnBeginDrag(PointerEventData e)
    {
        Canvas c = GetComponentInParent<Canvas>();
        if (c == null) return;
        Canvas root = c.rootCanvas;
        _root = (RectTransform)root.transform;
        _cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;

        _ghost = KitchenUi.NewRect("DishDragGhost", _root, typeof(RawImage));
        _ghost.SetAsLastSibling();
        _ghost.pivot = Rect.pivot;
        _ghost.sizeDelta = Rect.rect.size;
        Vector3 rs = _root.lossyScale, ss = Rect.lossyScale;
        _ghost.localScale = new Vector3(ss.x / rs.x, ss.y / rs.y, 1f);
        _ghost.position = Rect.position;
        var img = _ghost.GetComponent<RawImage>();
        img.texture = _image.texture;
        img.uvRect = _image.uvRect;
        img.color = Dish.Tint;
        img.raycastTarget = false;

        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_root, e.position, _cam, out Vector3 p))
            _grabOffset = _ghost.position - p;
        _dragging = true;
        SetVisible(false);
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
        _dragging = false;
        bool taken = Dropped != null && Dropped(this, e.position);
        if (taken) { DestroyGhost(); return; }   // nơi nhận tự xóa / dời view này
        if (isActiveAndEnabled) StartCoroutine(FlyBack());
        else { DestroyGhost(); SetVisible(true); }
    }

    private IEnumerator FlyBack()
    {
        if (_ghost == null) { SetVisible(true); yield break; }
        Vector3 from = _ghost.position;
        float t = 0f;
        while (t < returnDuration && _ghost != null)
        {
            t += Time.unscaledDeltaTime;
            _ghost.position = Vector3.Lerp(from, Rect.position, Mathf.SmoothStep(0f, 1f, t / returnDuration));
            yield return null;
        }
        DestroyGhost();
        SetVisible(true);
    }

    private void DestroyGhost()
    {
        if (_ghost != null) Destroy(_ghost.gameObject);
        _ghost = null;
    }

    private void OnDisable()
    {
        _dragging = false;
        DestroyGhost();
        SetVisible(true);
    }

    private void OnDestroy() => DestroyGhost();

    private void SetVisible(bool visible)
    {
        if (_image == null) return;
        Color col = _image.color;
        col.a = visible ? 1f : 0f;
        _image.color = col;
    }
}
