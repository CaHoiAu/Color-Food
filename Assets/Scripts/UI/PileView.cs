using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Hiện một ĐỐNG nguyên liệu bên trong một khung UI (giỏ, nồi, chảo): mỗi món là một hình nhỏ
/// đặt lệch nhau, hơi xoay, chồng lên nhau (món mới nằm trên). Vị trí lấy ngẫu nhiên theo
/// Seed của món nên luôn cố định — rebuild không làm các món nhảy chỗ.
/// </summary>
public class PileView : MonoBehaviour
{
    [Tooltip("Cỡ một món so với cạnh ngắn của khung (0.45 = 45%).")]
    [Range(0.1f, 1f)] public float itemSize = 0.45f;
    [Tooltip("Lề trong khung (tỉ lệ cạnh), để món không tràn ra mép.")]
    [Range(0f, 0.4f)] public float padding = 0.08f;
    [Tooltip("Xoay ngẫu nhiên tối đa (độ).")]
    [Range(0f, 45f)] public float maxRotation = 15f;
    [Tooltip("Chỉ rải món trong phần dưới của khung (1 = cả khung, 0.6 = 60% phía dưới) — như nằm trong lòng giỏ.")]
    [Range(0.2f, 1f)] public float fillHeight = 0.75f;

    private RectTransform _content;
    private readonly List<RawImage> _views = new List<RawImage>();

    public RectTransform Rect => (RectTransform)transform;

    /// <summary>Cạnh một món, đơn vị local của khung.</summary>
    public float ItemSide
    {
        get { Rect r = Rect.rect; return Mathf.Min(r.width, r.height) * itemSize; }
    }

    /// <summary>Vẽ lại đống theo danh sách. onCreated: gắn thêm component cho từng hình (vd kéo được).</summary>
    public void Rebuild(IReadOnlyList<DrawingPanel.BasketItem> items, bool raycast,
                        System.Action<RawImage, DrawingPanel.BasketItem> onCreated = null)
    {
        EnsureContent();
        foreach (RawImage v in _views) if (v != null) Destroy(v.gameObject);
        _views.Clear();
        if (items == null) return;

        Rect box = _content.rect;
        float side = ItemSide;
        float padX = box.width * padding, padY = box.height * padding;
        float minX = box.xMin + padX + side * 0.5f, maxX = box.xMax - padX - side * 0.5f;
        float minY = box.yMin + padY + side * 0.5f;
        float maxY = Mathf.Max(minY, box.yMin + box.height * fillHeight - side * 0.5f);
        if (maxX < minX) minX = maxX = box.center.x;

        for (int i = 0; i < items.Count; i++)
        {
            DrawingPanel.BasketItem it = items[i];
            if (it == null || it.Image == null) continue;
            var rnd = new System.Random(it.Seed * 7919 + 17);
            var go = new GameObject("Item_" + (it.Ingredient != null ? it.Ingredient.name : i.ToString()),
                                    typeof(RectTransform), typeof(RawImage));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_content, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(side, side);
            rt.anchoredPosition = new Vector2(
                Mathf.Lerp(minX, maxX, (float)rnd.NextDouble()),
                Mathf.Lerp(minY, maxY, (float)rnd.NextDouble()));
            rt.localRotation = Quaternion.Euler(0f, 0f, ((float)rnd.NextDouble() * 2f - 1f) * maxRotation);

            var img = go.GetComponent<RawImage>();
            img.texture = it.Image;
            img.uvRect = it.Uv;
            img.raycastTarget = raycast;
            _views.Add(img);
            onCreated?.Invoke(img, it);
        }
    }

    private void EnsureContent()
    {
        if (_content != null) return;
        var go = new GameObject("PileContent", typeof(RectTransform));
        _content = (RectTransform)go.transform;
        _content.SetParent(transform, false);
        _content.anchorMin = Vector2.zero;
        _content.anchorMax = Vector2.one;
        _content.offsetMin = _content.offsetMax = Vector2.zero;
        _content.SetAsLastSibling();   // nằm trên hình giỏ / nồi
    }
}
