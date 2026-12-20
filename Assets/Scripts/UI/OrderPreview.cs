using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Hiện ĐƠN CŨ NHẤT trên OrderRail ngay trong màn vẽ (object OrderImage của DrawingPanel).
/// DrawingPanel tự gắn component này lên child tên "OrderImage" — không cần gắn tay.
///
/// • Sinh một bản sao OrderTicket prefab bên trong OrderImage, co vừa khung (giữ tỉ lệ).
/// • Bản sao chạy thanh kiên nhẫn ĐỒNG BỘ với thẻ thật trên rail (không tự đếm giờ).
/// • Thẻ thật hết kiên nhẫn (hoặc bị xóa) → tự chuyển sang thẻ kế tiếp trên rail.
/// • Bấm bản sao → mở DishPopup như bấm thẻ trên rail.
/// • Rail chưa có thẻ nào → giữ nguyên hình đang gán cho OrderImage.
/// </summary>
public class OrderPreview : MonoBehaviour
{
    [Tooltip("Để trống = tự tìm OrderRail trong scene.")]
    [SerializeField] private OrderRail orderRail;
    [Tooltip("Khoảng chừa quanh thẻ bên trong khung OrderImage (px).")]
    [SerializeField] private float padding = 0f;

    private OrderTicket _source;   // thẻ thật trên rail đang được hiện
    private OrderTicket _mirror;   // bản sao trong OrderImage
    private Image _ownImage;       // hình gốc của OrderImage (hiện khi không có đơn)

    private void Awake()
    {
        _ownImage = GetComponent<Image>();
        if (orderRail == null) orderRail = FindFirstObjectByType<OrderRail>(FindObjectsInactive.Include);
        if (orderRail == null) Debug.LogWarning("[OrderPreview] Không tìm thấy OrderRail trong scene.", this);
    }

    private void OnEnable() => Sync();

    private void LateUpdate() => Sync();

    private void Sync()
    {
        OrderTicket oldest = orderRail != null ? orderRail.Oldest : null;
        if (oldest != _source) Show(oldest);
        if (_mirror != null) Fit();
    }

    private void Show(OrderTicket source)
    {
        _source = source;
        if (_mirror != null) Destroy(_mirror.gameObject);
        _mirror = null;

        if (source != null && orderRail.TicketPrefab != null)
        {
            _mirror = Instantiate(orderRail.TicketPrefab, transform);
            _mirror.name = "OrderPreviewTicket";
            _mirror.Mirror(source);
            _mirror.Clicked += _ => orderRail.ShowDish(_source);
            RectTransform r = _mirror.Rect;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = Vector2.zero;
            Fit();
        }
        if (_ownImage != null) _ownImage.enabled = _mirror == null;   // có đơn → ẩn hình gốc
    }

    /// <summary>Co bản sao vừa khung OrderImage, giữ tỉ lệ.</summary>
    private void Fit()
    {
        Rect box = ((RectTransform)transform).rect;
        Rect t = _mirror.Rect.rect;
        if (t.width <= 0f || t.height <= 0f) return;
        float s = Mathf.Min((box.width - 2f * padding) / t.width, (box.height - 2f * padding) / t.height);
        if (s > 0f) _mirror.Rect.localScale = new Vector3(s, s, 1f);
    }
}
