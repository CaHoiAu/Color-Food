using System.Collections.Generic;
using ColorFood.Data;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Đồng hồ ngày làm việc. Gắn vào object DayBadge.
///
///   • Vòng DayProgress giảm dần từ đầy → hết trong dayDuration giây (chiều quay do Image tự đặt:
///     Fill Method = Radial 360, bỏ tick Clockwise = ngược chiều kim đồng hồ).
///   • Hết vòng = hết ngày: dừng ra đơn, hiện bảng tổng kết (đơn đã giao / khách bỏ đi).
///   • Bấm Next Day: sang ngày kế (Day N = level N): mở khóa màu / sổ công thức, đổi
///     LevelDefinition cho DrawingPanel + OrderRail, dọn đơn, giỏ, nồi / chảo, Serving Place.
///   • Đồng hồ dừng khi popup Setting đang mở; vẫn chạy khi đang vẽ.
/// </summary>
public class DayManager : MonoBehaviour
{
    [Header("Ngày")]
    [Tooltip("Một ngày dài bao nhiêu giây (vòng DayProgress chạy hết).")]
    [Min(1f)] public float dayDuration = 180f;
    [Tooltip("Ngày bắt đầu. 0 = theo PlayerProgress.Level (ô Start Level của LevelDebug, mặc định 1).")]
    [Min(0)] public int startDay = 0;

    [Header("Level theo ngày (Day 1 = phần tử 1...)")]
    [Tooltip("Level của từng ngày. Hết danh sách thì các ngày sau dùng level cuối. " +
             "Để trống = không đổi nguyên liệu / món, chỉ mở khóa theo ngày.")]
    public List<LevelDefinition> levels = new List<LevelDefinition>();

    [Header("Giao diện (để trống = tự tìm trong DayBadge)")]
    [Tooltip("Image vòng tiến trình (Image Type = Filled). Trống = Image Filled trong DayProgress.")]
    [SerializeField] private Image progressFill;
    [Tooltip("Chữ \"Day 1\". Trống = TMP con đầu tiên của DayBadge.")]
    [SerializeField] private TMP_Text dayText;
    [SerializeField] private string dayFormat = "Day {0}";

    [Header("Tham chiếu (để trống = tự tìm trong scene)")]
    [SerializeField] private OrderRail orderRail;
    [SerializeField] private DrawingPanel drawingPanel;
    [SerializeField] private SettingPopup settingPopup;

    [Header("Bảng tổng kết (để trống = tự tạo)")]
    [Tooltip("Object gốc của bảng tổng kết (tự bật / tắt).")]
    [SerializeField] private GameObject summaryPopup;
    [SerializeField] private TMP_Text summaryText;
    [SerializeField] private Button nextDayButton;

    [Header("Sự kiện")]
    public UnityEvent<int> onDayStarted = new UnityEvent<int>();
    public UnityEvent<int> onDayEnded = new UnityEvent<int>();

    public int Day { get; private set; } = 1;
    public float Remaining { get; private set; }
    public float Remaining01 => dayDuration > 0f ? Remaining / dayDuration : 0f;
    public bool DayOver { get; private set; }
    public int Served { get; private set; }
    public int Missed { get; private set; }

    private void Awake()
    {
        if (progressFill == null) progressFill = FindProgressImage();
        if (dayText == null) dayText = GetComponentInChildren<TMP_Text>(true);
        if (orderRail == null) orderRail = FindFirstObjectByType<OrderRail>(FindObjectsInactive.Include);
        if (drawingPanel == null) drawingPanel = FindFirstObjectByType<DrawingPanel>(FindObjectsInactive.Include);
        if (settingPopup == null) settingPopup = FindFirstObjectByType<SettingPopup>(FindObjectsInactive.Include);

        if (progressFill == null)
            Debug.LogWarning("[DayManager] Không tìm thấy Image vòng tiến trình (Image Type = Filled) trong DayBadge.", this);
        else if (progressFill.type != Image.Type.Filled)
            Debug.LogWarning($"[DayManager] Image '{progressFill.name}' chưa đặt Image Type = Filled nên vòng sẽ không chạy.", progressFill);

        if (summaryPopup == null) BuildSummary();
        if (nextDayButton != null) nextDayButton.onClick.AddListener(NextDay);
        summaryPopup.SetActive(false);
    }

    private void OnEnable()
    {
        if (orderRail == null) return;
        orderRail.TicketCompleted += OnServed;
        orderRail.TicketMissed += OnMissed;
    }

    private void OnDisable()
    {
        if (orderRail == null) return;
        orderRail.TicketCompleted -= OnServed;
        orderRail.TicketMissed -= OnMissed;
    }

    private void Start()
    {
        // Start chạy sau Awake của mọi object → LevelDebug đã đặt PlayerProgress.Level
        StartDay(startDay > 0 ? startDay : PlayerProgress.Level, false);
    }

    private void Update()
    {
        if (DayOver) return;
        if (settingPopup != null && settingPopup.IsOpen) return;   // mở Setting: đồng hồ đứng
        Remaining = Mathf.Max(0f, Remaining - Time.deltaTime);
        UpdateProgress();
        if (Remaining <= 0f) EndDay();
    }

    // ------------------------------------------------------------------
    // Vòng ngày
    // ------------------------------------------------------------------

    /// <summary>Kết thúc ngày ngay (vd nút debug). Bình thường tự gọi khi hết vòng.</summary>
    public void EndDay()
    {
        if (DayOver) return;
        DayOver = true;
        Remaining = 0f;
        UpdateProgress();
        if (orderRail != null) orderRail.Halted = true;   // không ra đơn mới, kiên nhẫn đứng yên

        if (summaryText != null)
            summaryText.text = $"Day {Day} complete!\n\nOrders served: {Served}\nCustomers left: {Missed}";
        summaryPopup.SetActive(true);
        summaryPopup.transform.SetAsLastSibling();
        Debug.Log($"[DayManager] Hết Day {Day}: giao {Served} đơn, {Missed} khách bỏ đi.");
        onDayEnded.Invoke(Day);
    }

    /// <summary>Sang ngày kế (nút Next Day của bảng tổng kết).</summary>
    public void NextDay() => StartDay(Day + 1, true);

    /// <summary>Bắt đầu một ngày: level = ngày, vòng đầy lại. clearKitchen = dọn đơn, giỏ, nồi, món.</summary>
    public void StartDay(int day, bool clearKitchen)
    {
        Day = Mathf.Max(1, day);
        DayOver = false;
        Served = Missed = 0;
        Remaining = dayDuration;
        if (summaryPopup != null) summaryPopup.SetActive(false);

        if (clearKitchen)
        {
            if (orderRail != null) orderRail.ClearAll();
            KitchenBasket.Clear();
            Cookware.ClearAll();
            if (ServingPlace.Instance != null) ServingPlace.Instance.Clear();
        }

        PlayerProgress.SetLevel(Day);                       // mở khóa màu / sổ công thức
        LevelDefinition level = LevelOf(Day);
        if (level != null)
        {
            if (drawingPanel != null) drawingPanel.SetLevel(level);
            if (orderRail != null) orderRail.SetDishes(level.ValidRecipes);
        }
        if (orderRail != null) orderRail.Halted = false;

        if (dayText != null) dayText.text = string.Format(dayFormat, Day);
        UpdateProgress();
        Debug.Log($"[DayManager] Bắt đầu Day {Day}" + (level != null ? $" — {level.levelName}" : ""));
        onDayStarted.Invoke(Day);
    }

    private LevelDefinition LevelOf(int day)
    {
        if (levels == null) return null;
        for (int i = Mathf.Min(day, levels.Count) - 1; i >= 0; i--)   // hết danh sách → level cuối
            if (levels[i] != null) return levels[i];
        return null;
    }

    private void OnServed(OrderTicket t) { if (!DayOver) Served++; }
    private void OnMissed(OrderTicket t) { if (!DayOver) Missed++; }

    private void UpdateProgress()
    {
        if (progressFill != null) progressFill.fillAmount = Remaining01;
    }

    private Image FindProgressImage()
    {
        Transform dp = transform.Find("DayProgress");
        Transform root = dp != null ? dp : transform;
        Image first = null;
        foreach (Image img in root.GetComponentsInChildren<Image>(true))
        {
            if (img.type != Image.Type.Filled) continue;
            if (img.name == "Fill") return img;
            if (first == null) first = img;
        }
        return first;
    }

    // ------------------------------------------------------------------
    // Bảng tổng kết tự tạo (khi chưa gán Summary Popup)
    // ------------------------------------------------------------------

    private void BuildSummary()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        Transform parent = canvas != null ? canvas.rootCanvas.transform : transform;

        // nền tối phủ màn hình, chặn bấm vào bếp
        RectTransform dim = KitchenUi.NewRect("DaySummary", parent, typeof(Image));
        KitchenUi.Stretch(dim);
        dim.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        summaryPopup = dim.gameObject;

        RectTransform panel = KitchenUi.NewRect("Panel", dim, typeof(Image));
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(560f, 400f);
        panel.GetComponent<Image>().color = new Color(1f, 0.97f, 0.9f);

        RectTransform text = KitchenUi.NewRect("Text (TMP)", panel, typeof(TextMeshProUGUI));
        KitchenUi.Stretch(text, 30f, 110f, 30f, 30f);
        var tmp = text.GetComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 36;
        tmp.color = new Color(0.25f, 0.18f, 0.12f);
        tmp.raycastTarget = false;
        summaryText = tmp;

        RectTransform btn = KitchenUi.NewRect("NextDayButton", panel, typeof(Image), typeof(Button));
        btn.anchorMin = btn.anchorMax = new Vector2(0.5f, 0f);
        btn.pivot = new Vector2(0.5f, 0f);
        btn.anchoredPosition = new Vector2(0f, 30f);
        btn.sizeDelta = new Vector2(240f, 64f);
        btn.GetComponent<Image>().color = new Color(0.35f, 0.7f, 0.3f);
        RectTransform label = KitchenUi.NewRect("Text (TMP)", btn, typeof(TextMeshProUGUI));
        KitchenUi.Stretch(label);
        var lt = label.GetComponent<TextMeshProUGUI>();
        lt.text = "Next Day";
        lt.alignment = TextAlignmentOptions.Center;
        lt.fontSize = 32;
        lt.color = Color.white;
        lt.raycastTarget = false;
        nextDayButton = btn.GetComponent<Button>();
    }
}
