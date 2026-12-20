using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gắn lên một Basket (trong DrawingPanel hoặc ở Counter): hiện các món đang có trong
/// KitchenBasket như một đống nguyên liệu trong giỏ. Hai giỏ cùng hiện một danh sách.
/// allowDragOut = true (giỏ ở Counter): kéo được từng món ra để thả vào Pot / Pan.
/// DrawingPanel và KitchenScreen tự gắn component này — không cần gắn tay.
/// </summary>
[RequireComponent(typeof(PileView))]
public class BasketView : MonoBehaviour
{
    [Tooltip("Bật: kéo được món ra khỏi giỏ (giỏ ở Counter).")]
    public bool allowDragOut;

    private PileView _pile;
    private bool _dirty = true;

    public PileView Pile => _pile != null ? _pile : (_pile = GetComponent<PileView>());

    private void OnEnable()
    {
        KitchenBasket.Changed += MarkDirty;
        _dirty = true;
    }

    private void OnDisable() => KitchenBasket.Changed -= MarkDirty;

    private void OnRectTransformDimensionsChange() => _dirty = true;

    private void MarkDirty() => _dirty = true;

    private void LateUpdate()
    {
        if (!_dirty) return;
        _dirty = false;
        Pile.Rebuild(KitchenBasket.Items, allowDragOut, allowDragOut ? AttachDrag : null);
    }

    private void AttachDrag(RawImage img, DrawingPanel.BasketItem item)
    {
        var drag = img.gameObject.AddComponent<BasketItemDrag>();
        drag.Item = item;
    }
}
