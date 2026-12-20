using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Kéo một món từ giỏ ở Counter. Thả trúng Pot / Pan (Cookware) → món rời giỏ, vào nồi / chảo.
/// Thả chỗ khác, hoặc món CHƯA ĐẠT → bay về chỗ cũ trong giỏ.
/// BasketView tự gắn component này cho từng món.
/// </summary>
public class BasketItemDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public DrawingPanel.BasketItem Item;

    [Tooltip("Thời gian bay về giỏ khi thả trượt (giây).")]
    public float returnDuration = 0.15f;

    private RawImage _image;
    private RectTransform _ghost;
    private RectTransform _root;
    private Camera _cam;
    private Vector3 _grabOffset;
    private bool _dragging;

    private void Awake() => _image = GetComponent<RawImage>();

    public void OnBeginDrag(PointerEventData e)
    {
        if (Item == null || _image == null) return;
        Canvas c = GetComponentInParent<Canvas>();
        if (c == null) return;
        Canvas root = c.rootCanvas;
        _root = (RectTransform)root.transform;
        _cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;

        var src = (RectTransform)transform;
        var go = new GameObject("BasketDragGhost", typeof(RectTransform), typeof(RawImage));
        _ghost = (RectTransform)go.transform;
        _ghost.SetParent(_root, false);
        _ghost.SetAsLastSibling();
        _ghost.pivot = src.pivot;
        _ghost.sizeDelta = src.rect.size;
        Vector3 rs = _root.lossyScale, ss = src.lossyScale;
        _ghost.localScale = new Vector3(ss.x / rs.x, ss.y / rs.y, 1f);
        _ghost.position = src.position;
        _ghost.rotation = src.rotation;
        var img = go.GetComponent<RawImage>();
        img.texture = _image.texture;
        img.uvRect = _image.uvRect;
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
        Cookware target = Cookware.Under(e.position);
        if (target != null && Item.Passed && target.CanAccept && KitchenBasket.Remove(Item))
        {
            target.Add(Item);              // giỏ tự vẽ lại (món này biến khỏi giỏ)
            DestroyGhost();
            return;
        }
        if (target != null && !Item.Passed)
            Debug.Log($"[Basket] {(Item.Ingredient != null ? Item.Ingredient.DisplayNameOrId : "Món")} chưa đạt — không cho vào {target.name}.");
        StartCoroutine(FlyBack());
    }

    private IEnumerator FlyBack()
    {
        if (_ghost == null) { SetVisible(true); yield break; }
        Vector3 from = _ghost.position, to = transform.position;
        float t = 0f;
        while (t < returnDuration && _ghost != null)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / returnDuration);
            _ghost.position = Vector3.Lerp(from, to, k);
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

    private void SetVisible(bool visible)
    {
        if (_image == null) return;
        Color col = _image.color;
        col.a = visible ? 1f : 0f;   // alpha 0 thay vì tắt object: vẫn nhận sự kiện kéo
        _image.color = col;
    }
}
