using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Chỗ để món chờ giao (object "ServingPlace" trong Counter). Nhiều món, xếp hàng ngang.
/// Kéo món thả vào THẺ ĐƠN trên OrderRail: đúng món → hoàn thành đơn; sai → bay về.
/// Thả vào thùng rác (Bin) → vứt. KitchenScreen tự gắn component này — không cần gắn tay.
/// </summary>
public class ServingPlace : MonoBehaviour
{
    public static ServingPlace Instance { get; private set; }

    [Tooltip("Cỡ một món so với chiều cao khung.")]
    [Range(0.2f, 1f)] public float itemSize = 0.85f;
    [Tooltip("Khoảng cách giữa các món (px).")]
    public float spacing = 12f;

    [Tooltip("Để trống = tự tìm OrderRail trong scene.")]
    [SerializeField] private OrderRail orderRail;

    private readonly List<DishView> _dishes = new List<DishView>();
    private RectTransform _content;

    /// <summary>Giao đúng món cho một thẻ đơn.</summary>
    public event Action<CookedDish, OrderTicket> Delivered;

    public int Count => _dishes.Count;

    private void Awake()
    {
        Instance = this;
        if (orderRail == null) orderRail = FindFirstObjectByType<OrderRail>(FindObjectsInactive.Include);
        _content = KitchenUi.NewRect("ServingContent", transform);
        KitchenUi.Stretch(_content);
        _content.SetAsLastSibling();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        foreach (DishView v in _dishes) if (v != null) v.Dish.Dispose();
    }

    private void OnRectTransformDimensionsChange() => Layout();

    /// <summary>Đặt món lên Serving Place (món chín tap từ nồi / chảo).</summary>
    public void Add(CookedDish dish)
    {
        if (dish == null) return;
        DishView v = DishView.Create(_content, dish, Side());
        v.Dropped = OnDishDropped;
        _dishes.Add(v);
        Layout();
    }

    private bool OnDishDropped(DishView v, Vector2 screen)
    {
        if (TrashBin.IsUnder(screen))
        {
            Debug.Log($"[ServingPlace] Vứt {v.Dish.Name}.");
            Remove(v);
            return true;
        }
        OrderTicket t = orderRail != null ? orderRail.TicketUnder(screen) : null;
        if (t == null) return false;
        if (!v.Dish.Servable || t.Dish != v.Dish.Recipe)
        {
            Debug.Log($"[ServingPlace] {v.Dish.Name} không phải món của đơn này ({(t.Dish != null ? t.Dish.dishName : "?")}).");
            return false;
        }
        Debug.Log($"[ServingPlace] Giao {v.Dish.Name} — hoàn thành đơn!");
        CookedDish dish = v.Dish;
        Remove(v);
        t.Complete();
        Delivered?.Invoke(dish, t);
        return true;
    }

    /// <summary>Bỏ hết món đang chờ giao (vd sang ngày mới).</summary>
    public void Clear()
    {
        foreach (DishView v in _dishes)
        {
            if (v == null) continue;
            v.Dish.Dispose();
            Destroy(v.gameObject);
        }
        _dishes.Clear();
    }

    private void Remove(DishView v)
    {
        _dishes.Remove(v);
        v.Dish.Dispose();
        Destroy(v.gameObject);
        Layout();
    }

    private float Side() => Mathf.Max(8f, ((RectTransform)transform).rect.height * itemSize);

    /// <summary>Xếp các món thành một hàng ngang, canh giữa; thu nhỏ nếu không đủ chỗ.</summary>
    private void Layout()
    {
        if (_content == null) return;
        float side = Side();
        float width = ((RectTransform)transform).rect.width;
        int n = _dishes.Count;
        if (n == 0) return;
        if (n * side + (n - 1) * spacing > width && width > 0f)
            side = Mathf.Max(8f, (width - (n - 1) * spacing) / n);
        float total = n * side + (n - 1) * spacing;
        for (int i = 0; i < n; i++)
        {
            DishView v = _dishes[i];
            v.Refresh(side);
            v.Rect.anchoredPosition = new Vector2(-total * 0.5f + side * 0.5f + i * (side + spacing), 0f);
        }
    }
}
