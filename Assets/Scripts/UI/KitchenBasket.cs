using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Giỏ nguyên liệu DÙNG CHUNG: Basket trong DrawingPanel và Basket ở Counter cùng hiện danh sách
/// này (mỗi Basket có một BasketView). Vẽ xong kéo vào giỏ → Add; kéo từ giỏ ở Counter vào
/// Pot / Pan → Remove (ảnh chuyển sang nồi / chảo).
/// </summary>
public static class KitchenBasket
{
    private static readonly List<DrawingPanel.BasketItem> _items = new List<DrawingPanel.BasketItem>();
    private static int _nextSeed = 1;

    public static IReadOnlyList<DrawingPanel.BasketItem> Items => _items;

    /// <summary>Giỏ thay đổi (thêm / bớt / xóa hết).</summary>
    public static event Action Changed;

    public static void Add(DrawingPanel.BasketItem item)
    {
        if (item == null || _items.Contains(item)) return;
        if (item.Seed == 0) item.Seed = _nextSeed++;
        _items.Add(item);
        Changed?.Invoke();
    }

    /// <summary>Lấy món ra khỏi giỏ. Ảnh KHÔNG bị xóa — nơi nhận (Pot / Pan) giữ ảnh.</summary>
    public static bool Remove(DrawingPanel.BasketItem item)
    {
        if (!_items.Remove(item)) return false;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Xóa hết giỏ (xóa luôn ảnh).</summary>
    public static void Clear()
    {
        foreach (var b in _items) if (b.Image != null) UnityEngine.Object.Destroy(b.Image);
        _items.Clear();
        Changed?.Invoke();
    }

    // Tắt Domain Reload trong Editor thì biến static không tự xóa giữa các lần Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _items.Clear();
        _nextSeed = 1;
        Changed = null;
    }
}
