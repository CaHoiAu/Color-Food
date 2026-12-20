using System.Collections.Generic;
using ColorFood.Data;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Một món đã nấu xong (nằm trong bong bóng của nồi / chảo, hoặc trên Serving Place).
/// Recipe = null → MÓN HỎNG (nguyên liệu không khớp công thức nào): chỉ vứt được.
/// Burnt → để quá giờ trong nồi: chỉ vứt được.
/// </summary>
public class CookedDish
{
    public RecipeDefinition Recipe;
    public bool Burnt;
    public Texture Texture;
    public Rect Uv = new Rect(0, 0, 1, 1);
    /// <summary>Texture thuộc về món này (xóa khi món bị vứt / giao xong).</summary>
    public Texture2D Owned;

    public bool Ruined => Recipe == null;
    /// <summary>Giao cho khách được (đúng công thức, chưa cháy).</summary>
    public bool Servable => !Ruined && !Burnt;
    public string Name => Ruined ? "Món hỏng" : Recipe.dishName;

    /// <summary>Màu phủ lên hình: cháy = nâu đen, hỏng = xám nâu.</summary>
    public Color Tint => Burnt ? new Color(0.30f, 0.22f, 0.18f) : Ruined ? new Color(0.55f, 0.50f, 0.45f) : Color.white;

    public void Dispose()
    {
        if (Owned != null) Object.Destroy(Owned);
        Owned = null;
        Texture = null;
    }

    /// <summary>
    /// Nấu: nguyên liệu khớp ĐÚNG danh sách nguyên liệu của một công thức (không thừa, không
    /// thiếu, không cần đúng thứ tự) → món đó; không khớp → món hỏng. Ảnh nguyên liệu bị xóa
    /// (món hỏng giữ lại ảnh nguyên liệu đầu tiên làm hình).
    /// </summary>
    public static CookedDish Cook(List<DrawingPanel.BasketItem> items, IEnumerable<RecipeDefinition> recipes)
    {
        var dish = new CookedDish { Recipe = Match(items, recipes) };
        if (dish.Recipe != null && dish.Recipe.dishImage != null)
        {
            Sprite sp = dish.Recipe.dishImage;
            dish.Texture = sp.texture;
            Rect r;
            try { r = sp.textureRect; }          // sprite đóng gói "tight" trong atlas không có textureRect
            catch { r = sp.rect; }
            dish.Uv = new Rect(r.x / sp.texture.width, r.y / sp.texture.height,
                               r.width / sp.texture.width, r.height / sp.texture.height);
        }
        DrawingPanel.BasketItem keep = null;
        if (dish.Texture == null)
            foreach (var it in items) if (it.Image != null) { keep = it; break; }
        if (keep != null) { dish.Texture = keep.Image; dish.Owned = keep.Image; dish.Uv = keep.Uv; }
        foreach (var it in items)
            if (it != keep && it.Image != null) Object.Destroy(it.Image);
        return dish;
    }

    private static RecipeDefinition Match(List<DrawingPanel.BasketItem> items, IEnumerable<RecipeDefinition> recipes)
    {
        if (recipes == null || items.Count == 0) return null;
        var have = new Dictionary<IngredientTemplate, int>();
        foreach (var it in items)
        {
            if (it.Ingredient == null) return null;
            have.TryGetValue(it.Ingredient, out int n);
            have[it.Ingredient] = n + 1;
        }
        foreach (RecipeDefinition r in recipes)
        {
            if (r == null || r.ingredients == null || r.ingredients.Count != items.Count) continue;
            var need = new Dictionary<IngredientTemplate, int>();
            bool bad = false;
            foreach (IngredientTemplate t in r.ingredients)
            {
                if (t == null) { bad = true; break; }
                need.TryGetValue(t, out int n);
                need[t] = n + 1;
            }
            if (bad || need.Count != have.Count) continue;
            bool same = true;
            foreach (var kv in need)
                if (!have.TryGetValue(kv.Key, out int n) || n != kv.Value) { same = false; break; }
            if (same) return r;
        }
        return null;
    }
}

/// <summary>Vài hàm dựng UI lúc chạy, dùng chung cho nồi / chảo, Serving Place.</summary>
public static class KitchenUi
{
    public static RectTransform NewRect(string name, Transform parent, params System.Type[] components)
    {
        var types = new System.Type[components.Length + 1];
        types[0] = typeof(RectTransform);
        components.CopyTo(types, 1);
        var go = new GameObject(name, types);
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    public static void Stretch(RectTransform rt, float left = 0, float bottom = 0, float right = 0, float top = 0)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    /// <summary>Cỡ vừa ô vuông cạnh side mà giữ đúng tỉ lệ phần hình (texture × uv).</summary>
    public static Vector2 FitSize(Texture tex, Rect uv, float side)
    {
        if (tex == null) return new Vector2(side, side);
        float w = tex.width * uv.width, h = tex.height * uv.height;
        if (w <= 0f || h <= 0f) return new Vector2(side, side);
        return w >= h ? new Vector2(side, side * h / w) : new Vector2(side * w / h, side);
    }

    public static bool Contains(RectTransform rt, Vector2 screen)
    {
        if (rt == null || !rt.gameObject.activeInHierarchy) return false;
        Canvas c = rt.GetComponentInParent<Canvas>();
        Camera cam = c == null || c.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.rootCanvas.worldCamera;
        return RectTransformUtility.RectangleContainsScreenPoint(rt, screen, cam);
    }

    /// <summary>Thanh tiến trình đơn giản (nền + phần đầy co theo chiều ngang, không cần sprite).</summary>
    public static RectTransform NewBar(Transform parent, out Image fill)
    {
        RectTransform bg = NewRect("Bar", parent, typeof(Image));
        bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);
        bg.GetComponent<Image>().raycastTarget = false;
        RectTransform f = NewRect("Fill", bg, typeof(Image));
        Stretch(f);
        fill = f.GetComponent<Image>();
        fill.raycastTarget = false;
        return bg;
    }

    public static void SetBar(Image fill, float value, Color color)
    {
        if (fill == null) return;
        var rt = fill.rectTransform;
        rt.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        fill.color = color;
    }
}
