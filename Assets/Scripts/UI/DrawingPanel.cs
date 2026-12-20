using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ColorFood.Data;
using ColorFood.Drawing;
using ColorFood.Recognition;

/// <summary>
/// Màn vẽ trong bếp (DrawingPanel của scene Kitchen): làm giống phần vẽ của GameLoop ở SampleScene.
///
///   • Vẽ bằng SÁP MÀU (dùng cho cả viền lẫn tô), màu lấy từ Color Palette.
///   • Undo / Redo từng nét. BrushSize (Size20…Size50) = cỡ sáp.
///   • Submit → chấm (SketchScorer, chỉ so với nguyên liệu của level) → bảng kết quả.
///     Nguyên liệu VẪN NẰM TRÊN CANVAS:
///       ĐẠT  → bức vẽ thành DẠNG HOÀN THIỆN (không còn nét sáp).
///       CHƯA → giữ nguyên nét sáp.
///     Từ lúc này KHÔNG vẽ / Undo / Redo được nữa. Người chơi chỉ có thể KÉO nguyên liệu
///     (giữ nguyên kích thước) và thả vào:
///       Basket → cho vào giỏ (chưa đạt cũng được = giữ bài đó), canvas sạch để vẽ tiếp.
///       Bin    → vứt đi, canvas sạch để vẽ lại.
///     Thả chỗ khác → nguyên liệu trở về canvas. Bin chỉ để thả vào, không bấm được.
///   • Nguyên liệu trong giỏ: danh sách Basket + sự kiện AddedToBasket, để bước nấu dùng.
///
/// ĐỀ BÀI: SetTarget(nguyên liệu) nếu biết người chơi đang vẽ gì (vd chọn từ đơn hàng).
/// Chưa có đề (null) → tự nhận ra nguyên liệu giống nhất trong level.
///
/// CÁCH GẮN: thêm component này vào DrawingPanel. Các ô để trống được tự tìm theo TÊN object
/// con: DrawingCanvas, Color Palette, UndoButton, RedoButton, SubmitButton, BrushSize, Basket, Bin.
/// Object chưa có Button (Size20…) được tự thêm Button khi chạy.
/// Kéo palette_default vào ô Palette và Level1 vào ô Level.
/// Bảng kết quả: gán Result Panel (+ chữ, nút) nếu đã dựng UI; để trống thì hiện bảng tạm (IMGUI).
/// </summary>
public class DrawingPanel : MonoBehaviour
{
    public class BasketItem
    {
        public IngredientTemplate Ingredient;
        public SketchResult Result;
        public bool Passed;
        public Texture2D Image;    // dạng hoàn thiện nếu đạt, nét sáp nếu chưa đạt
        public Rect Uv;            // khung chứa hình trong Image (cho hình thu nhỏ)
        public int Seed;           // vị trí / góc xoay cố định khi nằm trong giỏ, nồi (KitchenBasket gán)
    }

    [Header("Tham chiếu (để trống = tự tìm theo tên)")]
    [SerializeField] private DrawingCanvas canvas;
    [SerializeField] private ColorPalette colorPalette;
    [SerializeField] private Button undoButton;
    [SerializeField] private Button redoButton;
    [SerializeField] private Button submitButton;
    [Tooltip("Các nút cỡ bút theo thứ tự nhỏ → lớn. Trống = các con của object BrushSize.")]
    [SerializeField] private List<Button> brushButtons = new List<Button>();
    [Tooltip("Thả nguyên liệu đã chấm vào đây = cho vào giỏ. Trống = object con tên Basket.")]
    [SerializeField] private RectTransform basket;
    [Tooltip("Thả nguyên liệu đã chấm vào đây = vứt đi. Trống = object con tên Bin.")]
    [SerializeField] private RectTransform bin;

    [Header("Vẽ")]
    [Tooltip("Palette chấm điểm (palette_default). Gán cho canvas và Color Palette nếu chúng để trống.")]
    [SerializeField] private ColorPaletteAsset palette;
    [Tooltip("Bán kính sáp (pixel trên canvas 512) ứng với từng nút cỡ bút.")]
    [SerializeField] private int[] brushRadii = { 6, 9, 12, 16 };
    [SerializeField] private int defaultBrush = 1;
    [SerializeField] private float selectedBrushScale = 1.2f;

    [Header("Chấm điểm")]
    [Tooltip("Level hiện tại: bức vẽ chỉ được so với nguyên liệu của level này.")]
    [SerializeField] private LevelDefinition level;
    [Tooltip("Dùng khi chưa gán Level.")]
    [SerializeField] private List<IngredientTemplate> ingredients = new List<IngredientTemplate>();
    [SerializeField, Range(0f, 1f)] private float passThreshold = OrderRules.DefaultPass;

    [Header("Bảng kết quả (tùy chọn — trống = bảng tạm IMGUI)")]
    [SerializeField] private GameObject resultPanel;
    [SerializeField] private TMP_Text resultTitle;
    [SerializeField] private TMP_Text resultBody;
    [Tooltip("Lời nhắc kéo vào giỏ / thùng rác (tùy chọn).")]
    [SerializeField] private TMP_Text resultHint;

    /// <summary>Gọi khi một nguyên liệu được cho vào giỏ.</summary>
    public event Action<BasketItem> AddedToBasket;

    /// <summary>Giỏ dùng chung với Basket ở Counter (xem KitchenBasket).</summary>
    public IReadOnlyList<BasketItem> Basket => KitchenBasket.Items;
    public IngredientTemplate Target { get; private set; }
    public bool IsJudging => _result != null;

    private List<IngredientTemplate> _pool = new List<IngredientTemplate>();
    private int _brush = -1;

    // bài đang chấm
    private SketchResult _result;
    private IngredientTemplate _judged;
    private bool _passed;
    private Texture2D _shown;        // hình đang nằm trên canvas để kéo: dạng hoàn thiện / nét sáp
    private Rect _shownUv;
    private CanvasDragSource _drag;
    private List<string> _feedback = new List<string>();
    private string _message = "";
    private float _messageUntil;

    private ColorPaletteAsset Palette => canvas != null ? canvas.Palette : palette;

    // ------------------------------------------------------------------
    // Khởi tạo
    // ------------------------------------------------------------------

    private void Awake()
    {
        if (canvas == null) canvas = GetComponentInChildren<DrawingCanvas>(true);
        if (colorPalette == null) colorPalette = GetComponentInChildren<ColorPalette>(true);
        if (undoButton == null) undoButton = FindButton("UndoButton");
        if (redoButton == null) redoButton = FindButton("RedoButton");
        if (submitButton == null) submitButton = FindButton("SubmitButton");
        if (basket == null) basket = FindChild(transform, "Basket") as RectTransform;
        if (bin == null) bin = FindChild(transform, "Bin") as RectTransform;
        // OrderImage hiện đơn cũ nhất trên OrderRail
        Transform orderImage = FindChild(transform, "OrderImage");
        if (orderImage != null && orderImage.GetComponent<OrderPreview>() == null)
            orderImage.gameObject.AddComponent<OrderPreview>();
        if (brushButtons.Count == 0)
        {
            Transform sizes = FindChild(transform, "BrushSize");
            if (sizes != null)
                foreach (Transform c in sizes) brushButtons.Add(EnsureButton(c.gameObject));
        }

        if (canvas == null)
        {
            Debug.LogError("[DrawingPanel] Không tìm thấy DrawingCanvas trong panel.", this);
            enabled = false;
            return;
        }

        if (canvas.Palette == null && palette != null) canvas.SetPalette(palette);
        if (colorPalette != null && colorPalette.PaletteAsset == null && Palette != null)
            colorPalette.SetPaletteAsset(Palette);
        if (Palette == null)
            Debug.LogError("[DrawingPanel] Chưa có palette: kéo palette_default vào ô Palette (hoặc vào DrawingCanvas).", this);

        if (undoButton != null) undoButton.onClick.AddListener(Undo);
        if (redoButton != null) redoButton.onClick.AddListener(Redo);
        if (submitButton != null) submitButton.onClick.AddListener(Submit);
        for (int i = 0; i < brushButtons.Count; i++)
        {
            int index = i;
            if (brushButtons[i] != null) brushButtons[i].onClick.AddListener(() => SetBrush(index));
        }

        _drag = canvas.GetComponent<CanvasDragSource>();
        if (_drag == null) _drag = canvas.gameObject.AddComponent<CanvasDragSource>();
        if (basket != null)
        {
            _drag.Targets.Add(basket);
            // giỏ hiện các món đang có (chung với giỏ ở Counter)
            if (basket.GetComponent<BasketView>() == null) basket.gameObject.AddComponent<BasketView>();
        }
        if (bin != null) _drag.Targets.Add(bin);
        _drag.Dropped += OnDropped;
        if (basket == null)
            Debug.LogWarning("[DrawingPanel] Không tìm thấy Basket — gán ô Basket để kéo nguyên liệu vào giỏ.", this);
        if (bin == null)
            Debug.LogWarning("[DrawingPanel] Không tìm thấy Bin — gán ô Bin để kéo nguyên liệu vào thùng rác.", this);
        if (colorPalette != null) colorPalette.ColorIdSelected += OnColorSelected;
        canvas.Changed += RefreshButtons;

        BuildPool();
        canvas.SetTool(DrawingCanvas.Tool.Crayon);
        SetBrush(Mathf.Clamp(defaultBrush, 0, Mathf.Max(0, brushRadii.Length - 1)));
        ShowResultPanel(false);
    }

    private void OnDestroy()
    {
        if (colorPalette != null) colorPalette.ColorIdSelected -= OnColorSelected;
        if (canvas != null) canvas.Changed -= RefreshButtons;
        if (_drag != null) _drag.Dropped -= OnDropped;
        if (_shown != null) Destroy(_shown);
    }

    private void OnDisable()
    {
        if (_drag != null) _drag.Cancel();
    }

    private void OnEnable()
    {
        if (canvas == null) return;
        canvas.SetTool(DrawingCanvas.Tool.Crayon);
        canvas.InputEnabled = _result == null;
        RefreshButtons();
    }

    private void Update()
    {
        // Color Palette dựng ô màu trong OnEnable của nó → chọn màu đầu tiên khi các ô đã có
        if (colorPalette != null && colorPalette.SelectedColorId < 0) colorPalette.SelectFirstUnlocked();

        if (_result != null) return;
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                    Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
        if (ctrl && Input.GetKeyDown(KeyCode.Z)) Undo();
        if (ctrl && Input.GetKeyDown(KeyCode.Y)) Redo();
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Submit();
    }

    private void BuildPool()
    {
        _pool = level != null ? level.Pool() : new List<IngredientTemplate>();
        foreach (var t in ingredients)
            if (t != null && !_pool.Contains(t) && t.GetSketchShapes().Count > 0) _pool.Add(t);
    }

    // ------------------------------------------------------------------
    // API (gắn được vào nút / gọi từ script khác)
    // ------------------------------------------------------------------

    /// <summary>Đổi level (vd khi qua màn): bức vẽ chỉ được so với nguyên liệu của level này.</summary>
    public void SetLevel(LevelDefinition l)
    {
        level = l;
        BuildPool();
    }

    /// <summary>Đề bài: người chơi đang vẽ nguyên liệu này. null = tự nhận ra trong level.</summary>
    public void SetTarget(IngredientTemplate ingredient) => Target = ingredient;

    public void Undo()
    {
        if (_result != null) return;
        canvas.Undo();
    }

    public void Redo()
    {
        if (_result != null) return;
        canvas.Redo();
    }

    public void ClearCanvas()
    {
        if (_result != null) return;
        canvas.Clear();
    }

    public void SetBrush(int index)
    {
        if (brushRadii == null || index < 0 || index >= brushRadii.Length) return;
        _brush = index;
        canvas.SetCrayonRadius(brushRadii[index]);
        canvas.SetTool(DrawingCanvas.Tool.Crayon);
        for (int i = 0; i < brushButtons.Count; i++)
            if (brushButtons[i] != null)
                brushButtons[i].transform.localScale = Vector3.one * (i == index ? selectedBrushScale : 1f);
    }

    private void OnColorSelected(int id)
    {
        if (id < 0) return;
        canvas.SetColor(id);
        canvas.SetTool(DrawingCanvas.Tool.Crayon);
    }

    // ------------------------------------------------------------------
    // Chấm điểm
    // ------------------------------------------------------------------

    public void Submit()
    {
        if (_result != null || Palette == null) return;
        if (canvas.IsEmpty) { Flash("Draw something first!"); return; }

        IngredientTemplate target = Target;
        SketchResult r = null;
        if (target != null)
        {
            r = canvas.ScoreSketch(target, _pool);
        }
        else
        {
            // Chưa có đề: thử từng nguyên liệu của level, lấy cái điểm cao nhất
            foreach (var t in _pool)
            {
                SketchResult tr = canvas.ScoreSketch(t, _pool);
                if (tr != null && (r == null || tr.Total > r.Total)) { r = tr; target = t; }
            }
        }
        if (r == null || target == null)
        {
            Flash(_pool.Count == 0 && Target == null ? "No ingredients in this level." : "Draw something first!");
            if (_pool.Count == 0) Debug.LogWarning("[DrawingPanel] Chưa có nguyên liệu nào để so: gán Level hoặc Ingredients.", this);
            return;
        }

        _result = r;
        _judged = target;
        _passed = r.Total >= passThreshold;
        _feedback = OrderRules.Feedback(r, Palette.Table, target.DisplayNameOrId, passThreshold);

        ColorSketch sketch = canvas.BuildSketch();
        _shownUv = SketchRender.ContentUv(sketch);
        if (_passed)
        {
            // Đạt: bức vẽ thành dạng hoàn thiện ngay trên canvas
            _shown = SketchRender.Finished(SketchCleaner.Clean(sketch), Palette, target);
            canvas.ShowOverride(_shown);
        }
        else _shown = canvas.CaptureTexture();   // chưa đạt: giữ nguyên nét sáp
        canvas.InputEnabled = false;

        // Nguyên liệu nằm trên canvas, chờ người chơi kéo vào giỏ. Nhấc lên thì thu nhỏ còn
        // đúng cỡ một món trong giỏ.
        _drag.ContentUv = _shownUv;
        _drag.ShrinkSize = BasketItemSizeInRoot();
        _drag.Enabled = true;

        Debug.Log($"[DrawingPanel] {target.DisplayNameOrId}{(Target == null ? " (tự nhận)" : "")}: {r.Total:P0} " +
                  $"{(_passed ? "ĐẠT" : "CHƯA ĐẠT")}\n{r.Report}");
        ShowResultPanel(true);
        RefreshButtons();
    }

    private void OnDropped(RectTransform target)
    {
        if (target == basket) AddToBasket();
        else if (target == bin) Discard();
    }

    /// <summary>Vứt nguyên liệu vừa chấm (thả vào Bin): canvas sạch để vẽ lại.</summary>
    public void Discard()
    {
        if (_result == null) return;
        Debug.Log($"[DrawingPanel] Vứt {_judged.DisplayNameOrId} ({(_passed ? "đạt" : "chưa đạt")}).");
        EndJudging();
    }

    /// <summary>
    /// Cho nguyên liệu đang nằm trên canvas vào giỏ — gọi khi người chơi thả nó vào Basket.
    /// Chưa đạt vẫn cho vào được (giữ bài đó; món sẽ không đạt khi nấu).
    /// </summary>
    public void AddToBasket()
    {
        if (_result == null) return;
        var item = new BasketItem
        {
            Ingredient = _judged,
            Result = _result,
            Passed = _passed,
            Image = _shown,
            Uv = _shownUv
        };
        _shown = null;   // ảnh giờ thuộc về giỏ
        KitchenBasket.Add(item);
        Debug.Log($"[DrawingPanel] Giỏ: +{_judged.DisplayNameOrId} ({(_passed ? "đạt" : "chưa đạt")}), có {KitchenBasket.Items.Count} nguyên liệu.");
        AddedToBasket?.Invoke(item);
        EndJudging();
    }

    /// <summary>Xong bài vừa chấm (vào giỏ / vứt): canvas sạch, vẽ tiếp được.</summary>
    private void EndJudging()
    {
        if (_drag != null) { _drag.Cancel(); _drag.Enabled = false; }
        if (_shown != null) { Destroy(_shown); _shown = null; }
        _result = null;
        _judged = null;
        _feedback.Clear();
        canvas.Clear();   // trả lại bức vẽ thật (bỏ dạng hoàn thiện) và xóa sạch
        canvas.InputEnabled = true;
        ShowResultPanel(false);
        RefreshButtons();
    }

    /// <summary>Lấy nguyên liệu ra khỏi giỏ (vd sau khi đã nấu).</summary>
    public void ClearBasket() => KitchenBasket.Clear();

    /// <summary>Cạnh một món trong giỏ, tính theo đơn vị của Canvas gốc (cỡ hình khi kéo).</summary>
    private float BasketItemSizeInRoot()
    {
        if (basket == null) return 0f;
        var view = basket.GetComponent<BasketView>();
        float side = view != null ? view.Pile.ItemSide : Mathf.Min(basket.rect.width, basket.rect.height) * 0.45f;
        Canvas c = basket.GetComponentInParent<Canvas>();
        if (c == null) return side;
        float rootScale = c.rootCanvas.transform.lossyScale.x;
        return rootScale > 0f ? side * basket.lossyScale.x / rootScale : side;
    }

    // ------------------------------------------------------------------
    // Giao diện
    // ------------------------------------------------------------------

    private void RefreshButtons()
    {
        if (canvas == null) return;
        bool drawing = _result == null;
        if (undoButton != null) undoButton.interactable = drawing && canvas.CanUndo;
        if (redoButton != null) redoButton.interactable = drawing && canvas.CanRedo;
        if (submitButton != null) submitButton.interactable = drawing;
    }

    private void ShowResultPanel(bool show)
    {
        if (resultPanel == null) return;
        resultPanel.SetActive(show);
        if (!show || _result == null) return;

        if (resultTitle != null)
            resultTitle.text = $"{_judged.DisplayNameOrId}: {(_passed ? "GREAT!" : "NOT QUITE")}";
        if (resultBody != null) resultBody.text = ResultText();
        if (resultHint != null) resultHint.text = HintText();
    }

    private string HintText() => _passed
        ? "Drag it into the basket!"
        : "Drag it into the basket to keep it, or into the bin to start over.";

    private string ResultText()
    {
        var r = _result;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Score: {Pct(r.Total)}");
        sb.AppendLine($"Shape: {Pct(r.Shape)}");
        if (r.DetailParts.Count > 0) sb.AppendLine($"Details: {Pct(r.Detail)}");
        if (r.HasColor) sb.AppendLine($"Color: {Pct(r.Color)}");
        foreach (string f in _feedback) sb.AppendLine("• " + f);
        return sb.ToString().TrimEnd();
    }

    private static string Pct(float v) => Mathf.RoundToInt(Mathf.Clamp01(v) * 100f) + "%";

    private void Flash(string text)
    {
        _message = text;
        _messageUntil = Time.unscaledTime + 2f;
    }

    // Bảng tạm khi chưa dựng Result Panel — vẽ theo khung 1920×1080, co theo màn hình
    private GUIStyle _box, _title, _text;

    private void OnGUI()
    {
        bool showMessage = _message.Length > 0 && Time.unscaledTime < _messageUntil;
        bool showResult = _result != null && resultPanel == null;
        if (!showMessage && !showResult) return;

        EnsureStyles();
        float scale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
        float w = Screen.width / scale, h = Screen.height / scale;

        if (showMessage)
            GUI.Label(new Rect(w / 2 - 400, h - 230, 800, 60), _message, _title);

        if (showResult)
        {
            // Bên trái (che Color Palette — lúc này không cần), để khỏi che canvas và Basket
            var box = new Rect(20, h / 2 - 400, 440, 800);
            GUI.Box(box, GUIContent.none, _box);
            GUI.Label(new Rect(box.x, box.y + 20, box.width, 50), _judged.DisplayNameOrId, _title);
            GUI.Label(new Rect(box.x, box.y + 76, box.width, 56), _passed ? "GREAT!" : "NOT QUITE", _title);
            GUI.Label(new Rect(box.x + 30, box.y + 150, box.width - 60, 440), ResultText(), _text);
            GUI.Label(new Rect(box.x + 30, box.yMax - 130, box.width - 60, 110), HintText(), _text);
        }
        GUI.matrix = old;
    }

    private void EnsureStyles()
    {
        if (_box != null) return;
        var bg = new Texture2D(1, 1);
        bg.SetPixel(0, 0, new Color(1f, 0.98f, 0.93f, 0.97f));
        bg.Apply();
        _box = new GUIStyle(GUI.skin.box) { normal = { background = bg } };
        _title = new GUIStyle(GUI.skin.label)
        { fontSize = 40, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.25f, 0.15f, 0.1f) } };
        _text = new GUIStyle(GUI.skin.label)
        { fontSize = 28, wordWrap = true, alignment = TextAnchor.UpperLeft, normal = { textColor = new Color(0.2f, 0.15f, 0.1f) } };
    }

    // ------------------------------------------------------------------
    // Tìm object theo tên
    // ------------------------------------------------------------------

    private Button FindButton(string name)
    {
        Transform t = FindChild(transform, name);
        return t != null ? EnsureButton(t.gameObject) : null;
    }

    private static Button EnsureButton(GameObject go)
    {
        Button b = go.GetComponent<Button>();
        if (b == null)
        {
            b = go.AddComponent<Button>();
            b.targetGraphic = go.GetComponent<Graphic>();
        }
        return b;
    }

    private static Transform FindChild(Transform root, string name)
    {
        foreach (Transform c in root)
        {
            if (c.name == name) return c;
            Transform found = FindChild(c, name);
            if (found != null) return found;
        }
        return null;
    }
}
