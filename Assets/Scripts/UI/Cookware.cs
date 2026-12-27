using System;
using System.Collections.Generic;
using ColorFood.Data;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Nồi / chảo (Pot, Pan ở Counter → Stations). KitchenScreen tự gắn component này.
///
///   1. Kéo nguyên liệu ĐẠT từ giỏ vào → hiện BONG BÓNG cạnh nồi chứa hình các nguyên liệu
///      (bao nhiêu cũng được). Có nguyên liệu → hiện nút COOK bên dưới.
///   2. Bấm Cook → nấu cookTime giây (onCookStarted / onCookFinished để gắn animation sau;
///      tạm thời nồi lắc nhẹ và bong bóng có thanh tiến trình).
///   3. Xong → món hiện trong bong bóng: khớp công thức = món đó, không khớp = món hỏng.
///      Món có thanh đếm burnTime giây: TAP món → sang Serving Place. Hết giờ → CHÁY.
///   4. Món cháy / hỏng: kéo vào thùng rác (Bin ở Counter) để vứt, nồi mới dùng lại được.
///
/// Muốn dùng bong bóng / nút tự dựng: đặt object con tên "Bubble" (bên trong có thể có con
/// "BubbleContent") và "CookButton" (có Button) dưới Pot / Pan — code dùng chúng thay vì tự tạo.
/// </summary>
public class Cookware : MonoBehaviour
{
    public enum State { Idle, Cooking, Done }

    [Header("Thời gian")]
    [Tooltip("Thời gian nấu (giây).")]
    public float cookTime = 6f;
    [Tooltip("Món chín để trong nồi quá thời gian này (giây) thì bị cháy.")]
    public float burnTime = 10f;

    [Header("Hiệu ứng tạm (thay bằng animation sau)")]
    [Tooltip("Nồi lắc nhẹ khi đang nấu.")]
    public bool wobbleWhileCooking = true;
    public UnityEvent onCookStarted = new UnityEvent();
    public UnityEvent onCookFinished = new UnityEvent();

    private static readonly List<Cookware> _all = new List<Cookware>();

    private readonly List<DrawingPanel.BasketItem> _contents = new List<DrawingPanel.BasketItem>();
    private readonly List<RawImage> _icons = new List<RawImage>();
    private State _state = State.Idle;
    private float _timer;
    private CookedDish _dish;
    private DishView _dishView;
    private OrderRail _rail;

    private RectTransform _bubble, _bubbleContent, _bar;
    private Image _barFill;
    private Button _cookButton;
    private Quaternion _restRotation;

    public State CurrentState => _state;
    public IReadOnlyList<DrawingPanel.BasketItem> Contents => _contents;
    /// <summary>Đang nhận thêm nguyên liệu (chưa nấu, chưa có món).</summary>
    public bool CanAccept => _state == State.Idle;

    public event Action<Cookware, DrawingPanel.BasketItem> Added;
    public event Action<Cookware, CookedDish> Cooked;

    private void Awake()
    {
        _restRotation = transform.localRotation;
        _rail = FindFirstObjectByType<OrderRail>(FindObjectsInactive.Include);
        BuildUi();
        Refresh();
    }

    private void OnEnable() { if (!_all.Contains(this)) _all.Add(this); }
    private void OnDisable() => _all.Remove(this);
    private void OnRectTransformDimensionsChange() { if (_bubble != null) LayoutIcons(); }

    private void OnDestroy()
    {
        foreach (var b in _contents) if (b.Image != null) Destroy(b.Image);
        _dish?.Dispose();
    }

    // ------------------------------------------------------------------
    // Nhận nguyên liệu, nấu
    // ------------------------------------------------------------------

    public void Add(DrawingPanel.BasketItem item)
    {
        if (item == null || !CanAccept) return;
        _contents.Add(item);
        Debug.Log($"[{name}] + {(item.Ingredient != null ? item.Ingredient.DisplayNameOrId : "?")}, có {_contents.Count} nguyên liệu.");
        Added?.Invoke(this, item);
        Refresh();
    }

    /// <summary>Bắt đầu nấu (nút Cook).</summary>
    public void StartCooking()
    {
        if (_state != State.Idle || _contents.Count == 0) return;
        _state = State.Cooking;
        _timer = 0f;
        onCookStarted.Invoke();
        Refresh();
    }

    private void Update()
    {
        if (_state == State.Cooking)
        {
            _timer += Time.deltaTime;
            float p = cookTime > 0f ? _timer / cookTime : 1f;
            KitchenUi.SetBar(_barFill, p, new Color(0.25f, 0.55f, 0.95f));
            if (wobbleWhileCooking)
                transform.localRotation = _restRotation * Quaternion.Euler(0f, 0f, Mathf.Sin(_timer * 18f) * 3f);
            if (p >= 1f) FinishCooking();
        }
        else if (_state == State.Done && _dish != null && _dish.Servable)
        {
            _timer -= Time.deltaTime;
            float p = burnTime > 0f ? _timer / burnTime : 0f;
            KitchenUi.SetBar(_barFill, p, p < 0.25f ? new Color(0.85f, 0.1f, 0.1f) : p < 0.5f ? new Color(1f, 0.8f, 0f) : new Color(0.15f, 0.8f, 0.2f));
            if (_timer <= 0f)
            {
                _dish.Burnt = true;
                Debug.Log($"[{name}] {_dish.Name} bị cháy! Kéo vào thùng rác để vứt.");
                Refresh();
            }
        }
    }

    private void FinishCooking()
    {
        transform.localRotation = _restRotation;
        IEnumerable<RecipeDefinition> recipes = _rail != null ? _rail.Dishes : null;
        _dish = CookedDish.Cook(_contents, recipes);
        _contents.Clear();
        _state = State.Done;
        _timer = burnTime;
        Debug.Log($"[{name}] Nấu xong: {_dish.Name}.");
        onCookFinished.Invoke();
        Cooked?.Invoke(this, _dish);
        Refresh();
    }

    private void OnDishTapped(DishView v)
    {
        if (_dish == null || !_dish.Servable) return;
        if (ServingPlace.Instance == null)
        {
            Debug.LogWarning($"[{name}] Không có Serving Place để đặt món.", this);
            return;
        }
        ServingPlace.Instance.Add(_dish);   // món giờ thuộc về Serving Place
        _dish = null;
        ResetToIdle();
    }

    private bool OnDishDropped(DishView v, Vector2 screen)
    {
        if (!TrashBin.IsUnder(screen)) return false;
        Debug.Log($"[{name}] Vứt {_dish.Name}.");
        _dish.Dispose();
        _dish = null;
        ResetToIdle();
        return true;
    }

    /// <summary>Đổ hết: bỏ nguyên liệu, món đang nấu / đã chín (vd sang ngày mới).</summary>
    public void Clear()
    {
        foreach (var b in _contents) if (b.Image != null) Destroy(b.Image);
        _contents.Clear();
        _dish?.Dispose();
        _dish = null;
        _timer = 0f;
        transform.localRotation = _restRotation;
        ResetToIdle();
    }

    /// <summary>Đổ hết mọi nồi / chảo trong scene.</summary>
    public static void ClearAll()
    {
        foreach (Cookware c in _all.ToArray()) if (c != null) c.Clear();
    }

    private void ResetToIdle()
    {
        _state = State.Idle;
        if (_dishView != null) Destroy(_dishView.gameObject);
        _dishView = null;
        Refresh();
    }

    // ------------------------------------------------------------------
    // Giao diện
    // ------------------------------------------------------------------

    private void Refresh()
    {
        bool hasStuff = _contents.Count > 0 || _dish != null;
        if (_bubble != null) _bubble.gameObject.SetActive(hasStuff);
        if (_cookButton != null) _cookButton.gameObject.SetActive(_state == State.Idle && _contents.Count > 0);
        if (_bar != null)
            _bar.gameObject.SetActive(_state == State.Cooking || (_state == State.Done && _dish != null && _dish.Servable));
        if (_state == State.Cooking) KitchenUi.SetBar(_barFill, 0f, new Color(0.25f, 0.55f, 0.95f));

        // nguyên liệu (khi chưa có món)
        bool showIcons = _dish == null;
        foreach (RawImage ic in _icons) if (ic != null) Destroy(ic.gameObject);
        _icons.Clear();
        if (showIcons)
            foreach (var it in _contents)
            {
                if (it.Image == null) continue;
                RectTransform rt = KitchenUi.NewRect("Ingredient", _bubbleContent, typeof(RawImage));
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                var img = rt.GetComponent<RawImage>();
                img.texture = it.Image;
                img.uvRect = it.Uv;
                img.raycastTarget = false;
                _icons.Add(img);
            }

        // món
        if (_dish != null)
        {
            if (_dishView == null)
            {
                _dishView = DishView.Create(_bubbleContent, _dish, DishSide());
                _dishView.Tapped += OnDishTapped;
                _dishView.Dropped = OnDishDropped;
            }
            else _dishView.Refresh(DishSide());
        }
        LayoutIcons();
    }

    private float DishSide()
    {
        Rect r = _bubbleContent.rect;
        return Mathf.Max(8f, Mathf.Min(r.width, r.height) * 0.95f);
    }

    /// <summary>Xếp hình nguyên liệu thành hàng trong bong bóng, càng nhiều càng nhỏ (xuống dòng khi cần).</summary>
    private void LayoutIcons()
    {
        if (_bubbleContent == null) return;
        if (_dishView != null) { _dishView.Refresh(DishSide()); _dishView.Rect.anchoredPosition = Vector2.zero; }
        int n = _icons.Count;
        if (n == 0) return;
        Rect box = _bubbleContent.rect;
        const float gap = 6f;
        // chọn số cột cho hình to nhất mà vẫn vừa khung
        int bestCols = 1; float bestSide = 0f;
        for (int cols = 1; cols <= n; cols++)
        {
            int rows = Mathf.CeilToInt(n / (float)cols);
            float side = Mathf.Min((box.width - (cols - 1) * gap) / cols, (box.height - (rows - 1) * gap) / rows);
            if (side > bestSide) { bestSide = side; bestCols = cols; }
        }
        int rowsN = Mathf.CeilToInt(n / (float)bestCols);
        for (int i = 0; i < n; i++)
        {
            int row = i / bestCols, col = i % bestCols;
            int inRow = Mathf.Min(bestCols, n - row * bestCols);
            float rowW = inRow * bestSide + (inRow - 1) * gap;
            float x = -rowW * 0.5f + bestSide * 0.5f + col * (bestSide + gap);
            float totalH = rowsN * bestSide + (rowsN - 1) * gap;
            float y = totalH * 0.5f - bestSide * 0.5f - row * (bestSide + gap);
            RectTransform rt = _icons[i].rectTransform;
            rt.sizeDelta = KitchenUi.FitSize(_icons[i].texture, _icons[i].uvRect, bestSide);
            rt.anchoredPosition = new Vector2(x, y);
        }
    }

    private void BuildUi()
    {
        var self = (RectTransform)transform;
        Vector2 size = self.rect.size;
        if (size.x <= 0f) size = new Vector2(200f, 200f);

        // Bong bóng: góc trên-phải của nồi
        Transform b = transform.Find("Bubble");
        if (b != null) _bubble = (RectTransform)b;
        else
        {
            _bubble = KitchenUi.NewRect("Bubble", transform, typeof(Image));
            _bubble.anchorMin = _bubble.anchorMax = new Vector2(1f, 1f);
            _bubble.pivot = new Vector2(0.15f, 0.2f);
            _bubble.anchoredPosition = Vector2.zero;
            _bubble.sizeDelta = new Vector2(size.x * 0.95f, size.y * 0.5f);
            _bubble.GetComponent<Image>().color = Color.white;
            // đuôi bong bóng (ô vuông xoay 45° ở góc dưới-trái)
            RectTransform tail = KitchenUi.NewRect("Tail", _bubble, typeof(Image));
            tail.anchorMin = tail.anchorMax = new Vector2(0f, 0f);
            tail.sizeDelta = new Vector2(size.y * 0.1f, size.y * 0.1f);
            tail.anchoredPosition = new Vector2(size.y * 0.06f, 0f);
            tail.localRotation = Quaternion.Euler(0f, 0f, 45f);
            tail.GetComponent<Image>().raycastTarget = false;
            tail.SetAsFirstSibling();
        }
        _bubble.SetAsLastSibling();
        Transform bc = _bubble.Find("BubbleContent");
        if (bc != null) _bubbleContent = (RectTransform)bc;
        else
        {
            _bubbleContent = KitchenUi.NewRect("BubbleContent", _bubble);
            KitchenUi.Stretch(_bubbleContent, 10f, 18f, 10f, 8f);
        }
        _bar = KitchenUi.NewBar(_bubble, out _barFill);
        _bar.anchorMin = new Vector2(0f, 0f);
        _bar.anchorMax = new Vector2(1f, 0f);
        _bar.pivot = new Vector2(0.5f, 0f);
        _bar.offsetMin = new Vector2(10f, 5f);
        _bar.offsetMax = new Vector2(-10f, 13f);

        // Nút Cook: dưới nồi
        Transform cb = transform.Find("CookButton");
        if (cb != null) _cookButton = cb.GetComponent<Button>();
        if (_cookButton == null)
        {
            RectTransform btn = KitchenUi.NewRect("CookButton", transform, typeof(Image), typeof(Button));
            btn.anchorMin = btn.anchorMax = new Vector2(0.5f, 0f);
            btn.pivot = new Vector2(0.5f, 1f);
            btn.anchoredPosition = new Vector2(0f, -10f);
            btn.sizeDelta = new Vector2(Mathf.Max(100f, size.x * 0.45f), 44f);
            btn.GetComponent<Image>().color = Color.white;
            RectTransform label = KitchenUi.NewRect("Text (TMP)", btn, typeof(TextMeshProUGUI));
            KitchenUi.Stretch(label);
            var tmp = label.GetComponent<TextMeshProUGUI>();
            tmp.text = "Cook";
            tmp.color = Color.black;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = 28;
            tmp.raycastTarget = false;
            _cookButton = btn.GetComponent<Button>();
        }
        _cookButton.onClick.AddListener(StartCooking);
    }

    // ------------------------------------------------------------------

    /// <summary>Nồi / chảo nằm dưới điểm màn hình này (tính cả bong bóng). null nếu không có.</summary>
    public static Cookware Under(Vector2 screen)
    {
        foreach (Cookware c in _all)
        {
            if (c == null || !c.isActiveAndEnabled) continue;
            if (KitchenUi.Contains((RectTransform)c.transform, screen) ||
                (c._bubble != null && KitchenUi.Contains(c._bubble, screen))) return c;
        }
        return null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => _all.Clear();
}
