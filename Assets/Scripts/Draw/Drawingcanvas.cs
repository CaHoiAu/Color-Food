using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ColorFood.Data;
using ColorFood.Recognition;

namespace ColorFood.Drawing
{
    /// <summary>
    /// Canvas vẽ + tô màu. Ghi ĐỒNG THỜI ba thứ:
    ///   1. Texture2D   — để người chơi nhìn thấy nét vẽ và màu tô
    ///   2. Point cloud — để $P chấm điểm hình
    ///   3. Mặt nạ mực (_ink) và bản đồ màu (_fill) — để đóng nét, đếm vùng kín,
    ///      chấm màu từng bộ phận
    ///
    /// Ba chế độ, cả ba đều dùng MÀU ĐANG CHỌN trong palette:
    ///   • Draw   — kéo để vẽ nét viền (nét đỏ cho quả dâu, nét xanh cho lá).
    ///              Chỉ nét Draw mới vào point cloud ($P) và tạo vùng kín.
    ///   • Crayon — sáp màu dùng cho CẢ viền lẫn tô (như tô màu thật). Nét to, có
    ///              vân giấy. Nhấc tay thì tự đoán (StrokeClassifier): nét nằm trong
    ///              một vùng kín và cùng màu viền vùng đó = NÉT TÔ (không vào $P,
    ///              không chặn vùng); còn lại = NÉT VIỀN (vào $P, tạo vùng kín).
    ///   • Fill   — bấm vào vùng kín để đổ đầy màu (thùng sơn). Chỉ tô được VÙNG
    ///              KÍN; nét hở nhỏ hơn closeGapPixels được tự vá.
    ///
    /// Nên đặt một Image nền xám nhạt phía sau RawImage, nếu không màu trắng
    /// và kem tô lên nền trắng sẽ không nhìn thấy.
    ///
    /// Hai thứ này song song, không thay thế nhau. Texture không dùng được
    /// cho $P (nó cần danh sách điểm có thứ tự stroke), và point cloud
    /// không hiển thị được.
    ///
    /// CÁCH ĐẶT TRONG SCENE:
    ///   Canvas (Screen Space - Overlay)
    ///     └── RawImage  ← gắn script này vào đây
    ///           RectTransform: đặt kích thước vuông, ví dụ 512x512
    ///
    /// Gắn script vào chính GameObject có RawImage.
    /// </summary>
    [RequireComponent(typeof(RawImage))]
    public class DrawingCanvas : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public enum Tool { Draw, Crayon, Fill }

        [Header("Kích thước canvas (pixel)")]
        [SerializeField] private int textureSize = 512;
        [Tooltip("Bật: khung canvas hình CHỮ NHẬT vẫn vẽ đúng tỉ lệ (không méo). Texture vuông phủ " +
                 "theo cạnh dài, phần thừa bị cắt bớt — nét vẽ chỉ nằm trong phần nhìn thấy. " +
                 "Tắt: texture bị kéo giãn theo khung (chỉ đúng khi khung vuông).")]
        [SerializeField] private bool keepAspect = true;

        [Header("Bút vẽ")]
        [Tooltip("Màu nét khi chưa gán palette. Có palette thì nét vẽ dùng màu đang chọn.")]
        [SerializeField] private Color brushColor = Color.black;
        [SerializeField, Range(1, 20)] private int brushRadius = 4;

        [Header("Sáp màu")]
        [SerializeField, Range(2, 40)] private int crayonRadius = 8;
        [Tooltip("Độ sần của giấy: càng cao càng nhiều đốm sáng li ti trong nét, nhất là gần mép. " +
                 "Tô chồng lên nhiều lần thì các đốm được lấp dần. Chỉ để nhìn — khi chấm điểm, " +
                 "cả vệt nét sáp được tính là đã tô.")]
        [SerializeField, Range(0f, 1f)] private float crayonRoughness = 0.55f;
        [Tooltip("Độ lởm chởm của mép nét.")]
        [SerializeField, Range(0f, 0.6f)] private float crayonEdge = 0.4f;
        [Tooltip("Độ loang màu: các mảng đậm nhạt trong nét.")]
        [SerializeField, Range(0f, 0.6f)] private float crayonShade = 0.3f;

        [Header("Sáp màu từ ảnh (để trống = dùng kiểu nét ở trên)")]
        [Tooltip("Ảnh MỘT NÉT SÁP nằm ngang: trắng = sáp, đen/trong suốt = giấy (vd crayon_strip.png). " +
                 "Được trải dọc theo nét vẽ — mép lởm chởm và đốm trong nét lấy đúng từ ảnh này. " +
                 "Import Settings: bật Read/Write, Compression = None.")]
        [SerializeField] private Texture2D crayonStrip;
        [Tooltip("Ảnh VÂN GIẤY lặp liền mạch, trắng đen (vd paper_grain.png): chỗ tối = giấy lõm, " +
                 "sáp bám ít hơn. Import Settings: bật Read/Write, Compression = None.")]
        [SerializeField] private Texture2D paperGrain;
        [Tooltip("Vân giấy ăn vào nét mạnh cỡ nào (0 = không thấy vân giấy).")]
        [SerializeField, Range(0f, 1f)] private float paperStrength = 0.5f;
        [Tooltip("Vân giấy làm màu đậm nhạt cỡ nào.")]
        [SerializeField, Range(0f, 0.5f)] private float paperShade = 0.15f;

        [Header("Độ phủ nét sáp")]
        [Tooltip("Bật: mỗi nét PHỦ ĐẶC 100% — tô chồng (cùng màu hay khác màu) không làm đậm thêm, " +
                 "màu dưới không lộ ra. Đốm sần trong nét hiện thành màu NHẠT của chính màu sáp, chỉ mép " +
                 "nét là mềm. Tắt: nét hơi trong, tô chồng thì đậm dần như sáp thật.")]
        [SerializeField] private bool crayonOpaque = true;
        [Tooltip("Độ đậm của các đốm sần khi nét phủ đặc: 0 = đốm trắng, 1 = đốm cùng màu (không thấy đốm).")]
        [SerializeField, Range(0f, 1f)] private float speckTint = 0.45f;

        [Header("Lọc điểm")]
        [Tooltip("Hai điểm gần hơn khoảng này thì bỏ qua — giảm nhiễu khi vẽ chậm.")]
        [SerializeField] private float minPointDistance = 3f;

        [Header("Tô màu (bước 4)")]
        [SerializeField] private ColorPaletteAsset palette;
        [Tooltip("Khe hở giữa hai đầu nét nhỏ hơn giá trị này (pixel) sẽ được tự vá khi tô/đếm vùng.")]
        [SerializeField] private float closeGapPixels = 25f;
        [Tooltip("Vùng kín nhỏ hơn số pixel này bị bỏ qua (lỗ do nét chồng nhau).")]
        [SerializeField] private int minRegionArea = 40;

        [Header("Debug")]
        [SerializeField] private bool logOnEvaluate = true;

        // --- trạng thái ---
        private RawImage _image;
        private Texture2D _texture;
        // Trỏ THẲNG vào bộ nhớ của texture: ghi vào đây là ghi vào texture, mỗi frame chỉ cần
        // Apply() — không phải chép cả mảng 512×512 sang texture (SetPixels32) như trước.
        private NativeArray<Color32> _pixels;
        private bool _dirty;

        private bool[] _ink;                // true = pixel có mực
        private int[] _inkColor;            // ColorID của nét mực từng pixel, -1 = không có / không có palette
        private int[] _fill;                // ColorID từng pixel, -1 = chưa tô
        private int[] _paint;               // màu của nét CUỐI CÙNG phủ lên pixel (mọi loại nét) — cho cách chấm ảnh màu

        private readonly List<Point> _points = new List<Point>();
        private int _strokeId;
        private Vector2 _lastCanvasPos;
        private bool _hasLastPos;

        private readonly List<Point> _crayonStroke = new List<Point>();   // nét sáp đang kéo

        // Vân sáp của nét đang vẽ (chỉ để nhìn)
        private int _crayonSeed;            // tăng mỗi nét → mỗi nét một vân khác
        private int _strokeSeed;
        private int _noiseOx, _noiseOy;
        private byte[] _strokeMark;         // 1 = pixel đã được nét hiện tại chạm tới
        private float[] _strokeDep;         // lượng sáp lớn nhất của nét hiện tại tại pixel
        private float[] _strokeSil;         // độ phủ của HÌNH nét (không tính đốm sần) — cho chế độ phủ đặc
        private Color32[] _strokeBase;      // màu pixel TRƯỚC khi nét hiện tại chạm tới
        private readonly List<int> _strokeTouched = new List<int>();
        private bool _firstStamped;         // đã in chấm đầu của nét chưa (chờ biết hướng nét)
        private float _crayonArc;           // quãng đường đã đi của nét (pixel) — để trải ảnh nét sáp
        private float _stripU0;             // chỗ bắt đầu trên ảnh nét sáp (mỗi nét một chỗ)

        // Ảnh nét sáp / vân giấy đã đọc ra mảng (0..1)
        private float[] _strip, _paper;
        private float[] _stripSil;          // ảnh nét sáp đã làm mờ: HÌNH nét, không có đốm
        private int _stripW, _stripH, _paperW, _paperH;
        private bool HasStripBrush => _strip != null;
        private RegionSet _regions;          // vùng kín của các nét viền hiện có (cache)
        private bool[] _regionsBarrier;
        private int[][] _regionOutlineColors;
        private bool _regionsDirty = true;

        /// <summary>Một thao tác, theo đúng thứ tự — để dựng lại dữ liệu chấm điểm sau khi xét lại.</summary>
        private class CanvasEvent
        {
            public DrawnStroke Stroke;     // nét bút / nét sáp
            public int[] BucketPixels;     // hoặc một lần đổ thùng sơn
            public int ColorId;
            public bool OriginalIsFill;    // phân loại lúc nhấc tay (Reconcile có thể đổi Stroke.IsFill)
            public int Seed;               // vân sáp của nét (để Undo/Redo vẽ lại y hệt)
        }
        private readonly List<CanvasEvent> _events = new List<CanvasEvent>();
        private readonly List<CanvasEvent> _redo = new List<CanvasEvent>();   // thao tác đã Undo, chờ Redo
        private DrawnStroke _penStroke;    // nét bút đang kéo
        private bool _needsReconcile;      // có nét sáp đang là viền → nên xét lại trước khi chấm

        /// <summary>Point cloud thô của nét vẽ hiện tại. Rỗng nếu chưa vẽ gì.</summary>
        public IReadOnlyList<Point> RawPoints => _points;

        public int StrokeCount => _strokeId + (_hasLastPos ? 1 : 0);

        public Tool CurrentTool { get; private set; } = Tool.Draw;

        /// <summary>false = khóa thao tác vẽ (vd màn nhận đơn / kết quả); hình vẫn hiển thị và cập nhật.</summary>
        public bool InputEnabled { get; set; } = true;
        public int CurrentColorId { get; private set; }
        public ColorPaletteAsset Palette => palette;

        /// <summary>ColorID từng pixel (-1 = chưa tô). Chỉ đọc — dùng để chấm điểm.</summary>
        public int[] FillIds => _fill;

        /// <summary>ColorID nét viền từng pixel (-1 = không phải mực). Chỉ đọc — dùng để chấm điểm.</summary>
        public int[] InkColorIds => _inkColor;

        /// <summary>
        /// Màu từng pixel, không phân biệt viền hay tô (nét sau đè nét trước; cả vệt
        /// nét sáp, kể cả chỗ vân giấy). -1 = trống. Dùng cho cách chấm ảnh màu.
        /// </summary>
        public int[] PaintIds => _paint;
        public int TextureSize => textureSize;

        /// <summary>Gọi mỗi khi bức vẽ đổi: thêm nét, đổ màu, Undo, Redo, Clear.</summary>
        public event System.Action Changed;

        public bool CanUndo => _events.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        /// <summary>Chưa vẽ gì (hoặc đã Undo hết).</summary>
        public bool IsEmpty => _events.Count == 0;

        /// <summary>Bán kính nét sáp (pixel trên texture). Đổi giữa chừng chỉ ảnh hưởng nét sau.</summary>
        public int CrayonRadius => crayonRadius;
        public void SetCrayonRadius(int radius) => crayonRadius = Mathf.Clamp(radius, 2, 40);

        /// <summary>Gán palette lúc chạy (khi ô Palette trên canvas để trống).</summary>
        public void SetPalette(ColorPaletteAsset p)
        {
            palette = p;
            SetColor(CurrentColorId);
        }

        // ------------------------------------------------------------------
        // Khởi tạo
        // ------------------------------------------------------------------

        private void Awake()
        {
            _image = GetComponent<RawImage>();

            _texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);
            _texture.filterMode = FilterMode.Bilinear;
            _texture.wrapMode = TextureWrapMode.Clamp;

            _pixels = _texture.GetRawTextureData<Color32>();   // RGBA32 = đúng 4 byte / pixel như Color32
            _ink = new bool[textureSize * textureSize];
            _inkColor = new int[textureSize * textureSize];
            _fill = new int[textureSize * textureSize];
            _paint = new int[textureSize * textureSize];
            _image.texture = _texture;
            UpdateUvRect();
            LoadBrushTextures();

            Clear();
        }

        // Khung đổi kích thước (đổi độ phân giải, layout) → tính lại phần texture được hiển thị
        private void OnRectTransformDimensionsChange() => UpdateUvRect();

        /// <summary>
        /// Phần texture vuông hiện trong khung: khung chữ nhật thì cắt bớt hai bên cạnh dài
        /// để mỗi pixel texture vẫn vuông trên màn hình — hình vẽ không bị méo khi chấm điểm.
        /// </summary>
        private void UpdateUvRect()
        {
            if (_image == null) return;
            Rect r = ((RectTransform)transform).rect;
            if (!keepAspect || r.width <= 0f || r.height <= 0f)
            {
                _image.uvRect = new Rect(0, 0, 1, 1);
                return;
            }
            if (r.width >= r.height)
            {
                float k = r.height / r.width;
                _image.uvRect = new Rect(0f, (1f - k) / 2f, 1f, k);
            }
            else
            {
                float k = r.width / r.height;
                _image.uvRect = new Rect((1f - k) / 2f, 0f, k, 1f);
            }
        }

        private void LateUpdate()
        {
            // Chỉ Apply một lần mỗi frame — Apply() rất tốn, đừng gọi mỗi điểm
            if (_dirty)
            {
                _texture.Apply(false);
                _dirty = false;
            }
        }

        // ------------------------------------------------------------------
        // Thu thập nét vẽ
        // ------------------------------------------------------------------

        public void OnPointerDown(PointerEventData e)
        {
            if (!InputEnabled) return;
            if (!TryGetCanvasPosition(e, out Vector2 pos)) return;

            if (CurrentTool == Tool.Fill)
            {
                TryFill(pos);
                return;
            }

            _hasLastPos = false;
            if (CurrentTool == Tool.Crayon)
            {
                _crayonStroke.Clear();
                AddCrayonPoint(pos);
                return;
            }
            _penStroke = new DrawnStroke
            {
                Radius = brushRadius,
                Auto = false,
                ColorId = HasPalette ? CurrentColorId : -1
            };
            AddPoint(pos);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!InputEnabled) return;
            if (CurrentTool == Tool.Fill) return;
            if (!TryGetCanvasPosition(e, out Vector2 pos)) return;

            // Bỏ qua điểm quá gần điểm trước — giảm nhiễu và số điểm thừa
            if (_hasLastPos && Vector2.Distance(pos, _lastCanvasPos) < minPointDistance)
                return;

            if (CurrentTool == Tool.Crayon)
            {
                AddCrayonPoint(pos);
                return;
            }

            // Nội suy giữa hai frame: nếu máy lag hoặc kéo nhanh, khoảng cách
            // giữa hai frame có thể lớn, để nguyên thì nét vẽ bị đứt đoạn.
            if (_hasLastPos)
                DrawLine(_lastCanvasPos, pos);

            AddPoint(pos);
        }

        public void OnPointerUp(PointerEventData e)
        {
            // Chế độ tô không tạo nét, nên không được tăng StrokeID
            if (CurrentTool == Tool.Fill) return;
            if (CurrentTool == Tool.Crayon)
            {
                CommitCrayonStroke();
                _hasLastPos = false;
                return;
            }

            // Nhấc bút = kết thúc một stroke
            _strokeId++;
            _hasLastPos = false;
            _regionsDirty = true;
            if (_penStroke != null && _penStroke.Points.Count > 0)
                AddEvent(new CanvasEvent { Stroke = _penStroke, ColorId = _penStroke.ColorId });
            _penStroke = null;
        }

        private bool HasPalette => palette != null && palette.Count > 0;

        private void AddCrayonPoint(Vector2 pos)
        {
            if (palette == null || palette.Count == 0)
            {
                Debug.LogWarning("[DrawingCanvas] Chưa gán Palette nên không tô được.");
                return;
            }

            // Chấm đầu chỉ được in khi đã biết hướng nét (điểm thứ hai) hoặc lúc nhấc tay
            if (!_hasLastPos) BeginCrayonStroke(++_crayonSeed);
            else CrayonLine(_lastCanvasPos, pos);

            _crayonStroke.Add(new Point(pos.x, pos.y, _strokeId, CurrentColorId));
            _lastCanvasPos = pos;
            _hasLastPos = true;
        }

        /// <summary>
        /// Nhấc tay khỏi nét sáp: đoán viền hay tô rồi ghi vào đúng chỗ.
        ///   Tô  → _fill (để chấm màu), không đụng point cloud / vùng kín.
        ///   Viền → point cloud ($P) + mặt nạ mực (tạo vùng kín, màu viền).
        /// </summary>
        private void CommitCrayonStroke()
        {
            if (_crayonStroke.Count == 0) return;
            if (!_firstStamped)   // chỉ chạm một cái, không kéo
                StampCrayon(new Vector2(_crayonStroke[0].X, _crayonStroke[0].Y), Vector2.right,
                            crayonRadius, CurrentColorId);

            bool isFill = false;
            if (_points.Count > 0)
            {
                if (_regionsDirty)
                {
                    _regionsBarrier = BuildBarrier(out _);
                    _regions = RegionAnalyzer.Analyze(_regionsBarrier, textureSize, textureSize, minRegionArea);
                    _regionOutlineColors = StrokeClassifier.RegionOutlineColors(_regions, _inkColor, palette.Count);
                    _regionsDirty = false;
                }
                isFill = StrokeClassifier.IsFill(_crayonStroke, CurrentColorId, _regions,
                                                 _regionOutlineColors, palette.Table,
                                                 barrier: _regionsBarrier);
            }

            StampStroke(_crayonStroke, !isFill, crayonRadius, CurrentColorId);
            if (!isFill)
            {
                _points.AddRange(_crayonStroke);
                _strokeId++;
                _regionsDirty = true;
                _needsReconcile = true;
            }

            AddEvent(new CanvasEvent
            {
                ColorId = CurrentColorId,
                OriginalIsFill = isFill,
                Seed = _strokeSeed,
                Stroke = new DrawnStroke
                {
                    Points = new List<Point>(_crayonStroke),
                    ColorId = CurrentColorId,
                    Radius = crayonRadius,
                    IsFill = isFill,
                    Auto = true
                }
            });

            if (logOnEvaluate)
                Debug.Log($"[DrawingCanvas] Nét sáp {palette.NameOf(CurrentColorId)} → {(isFill ? "TÔ" : "VIỀN")}");
            _crayonStroke.Clear();
        }

        /// <summary>Ghi cả vệt nét vào mặt nạ mực (asInk) hoặc bản đồ màu tô. Không vẽ lên màn hình.</summary>
        private void StampStroke(List<Point> stroke, bool asInk, int radius, int colorId)
        {
            StampDisc(stroke[0].X, stroke[0].Y, asInk, radius, colorId);
            for (int k = 1; k < stroke.Count; k++)
            {
                var a = new Vector2(stroke[k - 1].X, stroke[k - 1].Y);
                var b = new Vector2(stroke[k].X, stroke[k].Y);
                int steps = Mathf.CeilToInt(Vector2.Distance(a, b) / Mathf.Max(1f, radius * 0.5f));
                for (int i = 1; i <= steps; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                    StampDisc(p.x, p.y, asInk, radius, colorId);
                }
            }
        }

        private void StampDisc(float fx, float fy, bool asInk, int radius, int colorId)
        {
            int cx = Mathf.RoundToInt(fx), cy = Mathf.RoundToInt(fy);
            int r2 = radius * radius;

            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    if (x * x + y * y > r2) continue;

                    int px = cx + x, py = cy + y;
                    if (px < 0 || px >= textureSize || py < 0 || py >= textureSize) continue;

                    int i = py * textureSize + px;
                    if (asInk)
                    {
                        _ink[i] = true;
                        _inkColor[i] = colorId;
                        _fill[i] = -1;
                    }
                    else if (!_ink[i]) _fill[i] = colorId;
                }
            }
        }

        private void AddPoint(Vector2 canvasPos)
        {
            var point = new Point(canvasPos.x, canvasPos.y, _strokeId, CurrentColorId);
            _points.Add(point);
            _penStroke?.Points.Add(point);
            DrawDot(canvasPos);

            _lastCanvasPos = canvasPos;
            _hasLastPos = true;
        }

        /// <summary>
        /// Chuyển tọa độ màn hình sang tọa độ pixel trên texture (gốc dưới-trái).
        /// </summary>
        private bool TryGetCanvasPosition(PointerEventData e, out Vector2 result)
        {
            result = default;

            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rt, e.position, e.pressEventCamera, out Vector2 local))
                return false;

            // local có gốc ở pivot; chuyển về [0..1] rồi nhân lên kích thước texture
            Rect r = rt.rect;
            float nx = (local.x - r.x) / r.width;
            float ny = (local.y - r.y) / r.height;

            if (nx < 0f || nx > 1f || ny < 0f || ny > 1f) return false;

            // Đổi sang tọa độ texture theo phần đang hiển thị (uvRect) — cùng tỉ lệ hai chiều
            Rect uv = _image != null ? _image.uvRect : new Rect(0, 0, 1, 1);
            nx = uv.x + nx * uv.width;
            ny = uv.y + ny * uv.height;
            result = new Vector2(nx * textureSize, ny * textureSize);
            return true;
        }

        // ------------------------------------------------------------------
        // Vẽ lên texture
        // ------------------------------------------------------------------

        private void DrawDot(Vector2 p) => DrawDot(p, brushRadius, HasPalette ? CurrentColorId : -1);

        private void DrawDot(Vector2 p, int radius, int colorId)
        {
            int cx = Mathf.RoundToInt(p.x);
            int cy = Mathf.RoundToInt(p.y);
            int r2 = radius * radius;
            bool hasPalette = HasPalette && colorId >= 0;
            var c = hasPalette ? palette.ColorOf(colorId) : (Color32)brushColor;
            if (!hasPalette) colorId = -1;

            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    if (x * x + y * y > r2) continue;

                    int px = cx + x, py = cy + y;
                    if (px < 0 || px >= textureSize || py < 0 || py >= textureSize) continue;

                    int i = py * textureSize + px;
                    _pixels[i] = c;
                    _ink[i] = true;
                    _inkColor[i] = colorId;
                    _fill[i] = -1;     // nét viền đè lên chỗ đã tô: pixel này giờ là mực
                    _paint[i] = hasPalette ? colorId : ColorSketch.NoColor;
                }
            }
            _dirty = true;
        }

        /// <summary>
        /// Một chấm sáp. Hình trên màn hình giống sáp thật: mép lởm chởm, màu loang đậm nhạt,
        /// đốm sáng li ti chỗ giấy sần (nhiều hơn ở gần mép); tô chồng nét khác thì đặc dần.
        /// Dữ liệu chấm điểm (_paint) vẫn là cả hình tròn đặc. Việc ghi vào mặt nạ mực /
        /// bản đồ màu làm lúc nhấc tay (CommitCrayonStroke).
        /// </summary>
        private void CrayonDot(Vector2 p, int radius, int colorId)
        {
            int cx = Mathf.RoundToInt(p.x);
            int cy = Mathf.RoundToInt(p.y);
            int r2 = radius * radius;
            float invR = 1f / Mathf.Max(1, radius);
            Color32 c = palette.ColorOf(colorId);
            const int mask = NoiseSize - 1;

            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    int dd = x * x + y * y;
                    if (dd > r2) continue;

                    int px = cx + x, py = cy + y;
                    if (px < 0 || px >= textureSize || py < 0 || py >= textureSize) continue;

                    int i = py * textureSize + px;
                    _paint[i] = colorId;           // chấm điểm: cả hình tròn, không có lỗ

                    // ---- Phần nhìn: lượng sáp bám vào giấy tại pixel này (0..1) ----
                    int n = ((py + _noiseOy) & mask) * NoiseSize + ((px + _noiseOx) & mask);
                    float d = Mathf.Sqrt(dd) * invR;                       // 0 = tâm, 1 = mép
                    float edgeR = 1f - crayonEdge * s_edgeNoise[n];         // mép lởm chởm
                    float f = Mathf.Clamp01((edgeR - d) / 0.3f);           // mờ dần ra mép
                    float dep = f * 1.7f - s_paperNoise[n] * crayonRoughness * (0.9f + 1.2f * d);
                    if (f <= 0f) continue;
                    dep = Mathf.Clamp01(dep);

                    Deposit(i, dep, f, c, 1f + crayonShade * (s_shadeNoise[n] - 0.5f) * 2f);   // loang đậm nhạt
                }
            }
            _dirty = true;
        }

        /// <summary>
        /// Ghi nét hiện tại vào pixel i. dep = lượng sáp bám (có đốm sần), sil = độ phủ của HÌNH
        /// nét (mép mềm, không đốm). Trong MỘT nét, các chấm chồng nhau chỉ lấy giá trị lớn nhất —
        /// nét không tự đặc lại. Màu sau PHỦ lên màu trước (không trộn).
        /// </summary>
        private void Deposit(int i, float dep, float sil, Color32 c, float shade)
        {
            if (_strokeMark[i] == 0)
            {
                _strokeMark[i] = 1;
                _strokeBase[i] = _pixels[i];
                _strokeDep[i] = 0f;
                _strokeSil[i] = 0f;
                _strokeTouched.Add(i);
            }
            if (dep <= _strokeDep[i] && sil <= _strokeSil[i]) return;
            dep = Mathf.Max(dep, _strokeDep[i]);
            sil = Mathf.Max(sil, _strokeSil[i]);
            _strokeDep[i] = dep;
            _strokeSil[i] = sil;

            float r = c.r * shade, g = c.g * shade, b = c.b * shade;
            float alpha = dep;
            if (crayonOpaque)
            {
                // Phủ đặc: độ trong suốt chỉ theo HÌNH nét (mép mềm), bên trong đặc 100% — thay
                // hẳn màu dưới, nên tô chồng không đậm thêm. Đốm sần = màu nhạt của chính màu sáp.
                alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.6f, sil));
                if (alpha <= 0f) return;
                float fill = Mathf.Clamp01(dep / Mathf.Max(sil, 0.05f));
                float k = Mathf.Lerp(speckTint, 1f, fill);                 // 1 = đúng màu sáp
                r = Mathf.Lerp(255f, r, k);
                g = Mathf.Lerp(255f, g, k);
                b = Mathf.Lerp(255f, b, k);
            }
            else if (alpha <= 0f) return;

            _pixels[i] = Over(_strokeBase[i],
                              (byte)Mathf.Clamp(r, 0f, 255f),
                              (byte)Mathf.Clamp(g, 0f, 255f),
                              (byte)Mathf.Clamp(b, 0f, 255f), alpha);
        }

        /// <summary>Phủ màu (r,g,b) với độ phủ a lên pixel nền (nền có thể trong suốt).</summary>
        private static Color32 Over(Color32 under, byte r, byte g, byte b, float a)
        {
            float ua = under.a / 255f;
            float outA = a + ua * (1f - a);
            if (outA <= 0f) return under;
            float k = ua * (1f - a);
            return new Color32(
                (byte)((r * a + under.r * k) / outA),
                (byte)((g * a + under.g * k) / outA),
                (byte)((b * a + under.b * k) / outA),
                (byte)(outA * 255f));
        }

        /// <summary>
        /// Bắt đầu một nét sáp mới: chọn vân riêng của nét (theo seed) và quên lượng sáp
        /// của nét trước. Nhờ vân mỗi nét khác nhau, tô chồng nhiều lần thì đặc dần.
        /// </summary>
        private void BeginCrayonStroke(int seed)
        {
            EnsureNoise();
            if (_strokeMark == null || _strokeMark.Length != textureSize * textureSize)
            {
                int n = textureSize * textureSize;
                _strokeMark = new byte[n];
                _strokeDep = new float[n];
                _strokeSil = new float[n];
                _strokeBase = new Color32[n];
            }
            foreach (int i in _strokeTouched) _strokeMark[i] = 0;
            _strokeTouched.Clear();

            _strokeSeed = seed;
            _noiseOx = (int)(Hash(seed, 11, 7) * NoiseSize);
            _noiseOy = (int)(Hash(seed, 23, 7) * NoiseSize);
            _firstStamped = false;
            _crayonArc = 0f;
            _stripU0 = HasStripBrush ? Hash(seed, 37, 7) * _stripW : 0f;
        }

        // ---- Nhiễu dùng cho vân sáp: tính một lần, dùng chung cho mọi canvas ----
        private const int NoiseSize = 256;      // phải là lũy thừa của 2
        private static float[] s_paperNoise, s_shadeNoise, s_edgeNoise;

        private static void EnsureNoise()
        {
            if (s_paperNoise != null) return;
            s_paperNoise = Mix(ValueNoise(1, 1), 0.6f, ValueNoise(2, 2), 0.4f);           // sần mịn
            s_shadeNoise = Mix(Mix(ValueNoise(2, 3), 0.5f, ValueNoise(4, 7), 0.5f), 0.7f,
                               ValueNoise(16, 4), 0.3f);                                 // loang
            s_edgeNoise = Mix(ValueNoise(2, 5), 0.6f, ValueNoise(8, 6), 0.4f);            // mép
        }

        private static float[] Mix(float[] a, float wa, float[] b, float wb)
        {
            var o = new float[a.Length];
            for (int i = 0; i < o.Length; i++) o[i] = a[i] * wa + b[i] * wb;
            return o;
        }

        /// <summary>Nhiễu mượt 0..1, lặp lại liền mạch mỗi NoiseSize pixel; cell = cỡ hạt (pixel).</summary>
        private static float[] ValueNoise(int cell, int seed)
        {
            int lat = NoiseSize / cell;
            var grid = new float[lat * lat];
            for (int y = 0; y < lat; y++)
                for (int x = 0; x < lat; x++) grid[y * lat + x] = Hash(x, y, seed);

            var o = new float[NoiseSize * NoiseSize];
            for (int y = 0; y < NoiseSize; y++)
            {
                float gy = y / (float)cell;
                int y0 = (int)gy % lat, y1 = (y0 + 1) % lat;
                float ty = gy - (int)gy; ty = ty * ty * (3f - 2f * ty);
                for (int x = 0; x < NoiseSize; x++)
                {
                    float gx = x / (float)cell;
                    int x0 = (int)gx % lat, x1 = (x0 + 1) % lat;
                    float tx = gx - (int)gx; tx = tx * tx * (3f - 2f * tx);
                    float a = Mathf.Lerp(grid[y0 * lat + x0], grid[y0 * lat + x1], tx);
                    float b = Mathf.Lerp(grid[y1 * lat + x0], grid[y1 * lat + x1], tx);
                    o[y * NoiseSize + x] = Mathf.Lerp(a, b, ty);
                }
            }
            return o;
        }

        /// <summary>Số giả ngẫu nhiên 0..1 cố định theo (x, y, seed).</summary>
        private static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * unchecked((int)2246822519u));
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        private void CrayonLine(Vector2 a, Vector2 b) => CrayonLine(a, b, crayonRadius, CurrentColorId);

        private void CrayonLine(Vector2 a, Vector2 b, int radius, int colorId)
        {
            Vector2 dir = b - a;
            float dist = dir.magnitude;
            if (dist <= 0f) return;
            dir /= dist;
            if (!_firstStamped) StampCrayon(a, dir, radius, colorId);

            // Ảnh nét sáp cần chấm dày hơn để vân liền mạch
            float spacing = HasStripBrush ? radius * 0.25f : radius * 0.5f;
            int steps = Mathf.CeilToInt(dist / Mathf.Max(1f, spacing));
            float step = dist / steps;
            for (int i = 1; i <= steps; i++)
            {
                _crayonArc += step;
                StampCrayon(Vector2.Lerp(a, b, i / (float)steps), dir, radius, colorId);
            }
        }

        /// <summary>In một chấm sáp theo hướng nét: từ ảnh nét sáp nếu có, không thì vân tự tạo.</summary>
        private void StampCrayon(Vector2 p, Vector2 dir, int radius, int colorId)
        {
            _firstStamped = true;
            if (HasStripBrush) StripDot(p, dir, radius, colorId);
            else CrayonDot(p, radius, colorId);
        }

        /// <summary>
        /// Một chấm sáp lấy từ ẢNH NÉT SÁP: ảnh được trải dọc theo nét (theo quãng đường đã đi
        /// và hướng nét), bề ngang ảnh = bề ngang nét. Vân giấy làm đậm nhạt và lấm tấm thêm.
        /// </summary>
        private void StripDot(Vector2 p, Vector2 dir, int radius, int colorId)
        {
            int cx = Mathf.RoundToInt(p.x);
            int cy = Mathf.RoundToInt(p.y);
            int r2 = radius * radius;
            float R = Mathf.Max(1, radius);
            float scale = _stripH / (2f * R);             // pixel ảnh / pixel canvas
            float period = 2f * (_stripW - 1);             // lặp kiểu soi gương: không thấy đường nối
            Color32 c = palette.ColorOf(colorId);

            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    int dd = x * x + y * y;
                    if (dd > r2) continue;

                    int px = cx + x, py = cy + y;
                    if (px < 0 || px >= textureSize || py < 0 || py >= textureSize) continue;

                    int i = py * textureSize + px;
                    _paint[i] = colorId;           // chấm điểm: cả hình tròn, không có lỗ

                    float along = x * dir.x + y * dir.y;       // dọc theo nét
                    float across = -x * dir.y + y * dir.x;     // ngang nét
                    float u = (_stripU0 + (_crayonArc + along) * scale) % period;
                    if (u < 0f) u += period;
                    if (u > _stripW - 1) u = period - u;
                    int v = Mathf.Clamp((int)((across / (2f * R) + 0.5f) * _stripH), 0, _stripH - 1);
                    int si = v * _stripW + (int)u;

                    // Mờ dần ở vành chấm: hai đầu nét tròn mềm (thân nét được các chấm kề bên phủ)
                    float rim = Mathf.Clamp01((R - Mathf.Sqrt(dd)) / (0.35f * R));
                    float a = _strip[si] * rim;
                    float sil = _stripSil[si] * rim;
                    if (a <= 0f && sil <= 0f) continue;

                    float g = _paper != null
                        ? _paper[((py + _noiseOy) % _paperH) * _paperW + ((px + _noiseOx) % _paperW)]
                        : 1f;
                    float dep = Mathf.Clamp01(a * 1.15f - (1f - g) * paperStrength * a);
                    Deposit(i, dep, sil, c, 1f + paperShade * (g - 0.5f) * 2f);
                }
            }
            _dirty = true;
        }

        /// <summary>Đọc ảnh nét sáp / vân giấy ra mảng. Ảnh không đọc được → dùng kiểu nét tự tạo.</summary>
        private void LoadBrushTextures()
        {
            _strip = ReadGray(crayonStrip, out _stripW, out _stripH, useAlpha: true);
            _stripSil = _strip != null ? Silhouette(_strip, _stripW, _stripH) : null;
            _paper = ReadGray(paperGrain, out _paperW, out _paperH, useAlpha: false);
        }

        private float[] ReadGray(Texture2D tex, out int w, out int h, bool useAlpha)
        {
            w = h = 0;
            if (tex == null) return null;
            if (!tex.isReadable)
            {
                Debug.LogError($"[DrawingCanvas] Ảnh '{tex.name}' chưa bật Read/Write (Import Settings → " +
                               "Advanced → Read/Write) nên không dùng được — tạm dùng kiểu nét tự tạo.", this);
                return null;
            }
            Color32[] px = tex.GetPixels32();
            w = tex.width;
            h = tex.height;
            bool alphaOnly = tex.format == TextureFormat.Alpha8;
            bool redOnly = tex.format == TextureFormat.R8 || tex.format == TextureFormat.R16;
            var o = new float[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                Color32 c = px[i];
                // Ảnh trắng đen có thể bị Unity nhập thành 1 kênh (R8 / Alpha8) → đọc đúng kênh đó
                float v = alphaOnly ? c.a / 255f
                        : redOnly ? c.r / 255f
                        : Mathf.Max(c.r, Mathf.Max(c.g, c.b)) / 255f;
                // Nét sáp: trắng trên nền trong suốt hoặc trắng trên nền đen đều được
                if (useAlpha && !alphaOnly) v *= c.a / 255f;
                o[i] = v;
            }
            if (useAlpha) o = CropRows(o, w, ref h, tex.name);
            return o;
        }

        /// <summary>
        /// HÌNH của nét sáp: làm mờ ảnh nét (xóa đốm sần, giữ dáng mép) rồi kéo phần thân lên ~1.
        /// </summary>
        private static float[] Silhouette(float[] src, int w, int h)
        {
            int rad = Mathf.Max(1, Mathf.RoundToInt(h * 0.016f));
            float[] t = BoxBlur(src, w, h, rad, horizontal: true);
            t = BoxBlur(t, w, h, rad, horizontal: false);

            // chuẩn hóa theo mức 97% (bỏ vài điểm sáng bất thường) để thân nét ≈ 1
            var hist = new int[256];
            foreach (float v in t) hist[Mathf.Clamp((int)(v * 255f), 0, 255)]++;
            int target = (int)(t.Length * 0.97f), acc = 0, level = 255;
            for (int k = 0; k < 256; k++) { acc += hist[k]; if (acc >= target) { level = k; break; } }
            float norm = Mathf.Max(1, level) / 255f;
            for (int k = 0; k < t.Length; k++) t[k] = Mathf.Clamp01(t[k] / norm);
            return t;
        }

        private static float[] BoxBlur(float[] src, int w, int h, int rad, bool horizontal)
        {
            var o = new float[src.Length];
            int len = horizontal ? w : h, lines = horizontal ? h : w;
            for (int line = 0; line < lines; line++)
            {
                float sum = 0f;
                int count = 0;
                for (int k = -rad; k <= rad; k++)
                {
                    int q = Mathf.Clamp(k, 0, len - 1);
                    sum += src[horizontal ? line * w + q : q * w + line];
                    count++;
                }
                for (int k = 0; k < len; k++)
                {
                    o[horizontal ? line * w + k : k * w + line] = sum / count;
                    int add = Mathf.Clamp(k + rad + 1, 0, len - 1), rem = Mathf.Clamp(k - rad, 0, len - 1);
                    sum += src[horizontal ? line * w + add : add * w + line]
                         - src[horizontal ? line * w + rem : rem * w + line];
                }
            }
            return o;
        }

        /// <summary>
        /// Bỏ các hàng trống phía trên / dưới nét sáp, để bề ngang nét trong ảnh = bề ngang nét vẽ.
        /// (Ảnh nét sáp chỉ chiếm một dải mỏng giữa ảnh thì nét vẽ ra sẽ mảnh và đứt.)
        /// </summary>
        private float[] CropRows(float[] o, int w, ref int h, string texName)
        {
            int top = -1, bottom = -1;
            for (int y = 0; y < h; y++)
            {
                float sum = 0f;
                for (int x = 0; x < w; x++) sum += o[y * w + x];
                if (sum / w > 0.02f) { if (bottom < 0) bottom = y; top = y; }
            }
            if (bottom < 0) return o;
            int nh = top - bottom + 1;
            if (nh == h) return o;
            var c = new float[w * nh];
            System.Array.Copy(o, bottom * w, c, 0, w * nh);
            if (nh < h * 0.6f)
                Debug.LogWarning($"[DrawingCanvas] Ảnh nét sáp '{texName}' có nhiều khoảng trống trên/dưới — đã tự cắt " +
                                 $"còn {nh}/{h} hàng. Nét sáp trong ảnh nên nằm NGANG và THẲNG, phủ gần hết chiều cao ảnh.", this);
            h = nh;
            return c;
        }

        /// <summary>Nối hai điểm bằng các chấm liên tiếp (Bresenham đơn giản hóa).</summary>
        private void DrawLine(Vector2 a, Vector2 b) => DrawLine(a, b, brushRadius, HasPalette ? CurrentColorId : -1);

        private void DrawLine(Vector2 a, Vector2 b, int radius, int colorId)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.CeilToInt(dist / Mathf.Max(1f, radius * 0.5f));

            for (int i = 1; i <= steps; i++)
                DrawDot(Vector2.Lerp(a, b, i / (float)steps), radius, colorId);
        }

        // ------------------------------------------------------------------
        // API công khai
        // ------------------------------------------------------------------

        public void Clear()
        {
            var transparent = new Color32(255, 255, 255, 0);   // trắng trong suốt: lọc Bilinear không tạo viền đen quanh nét
            for (int i = 0; i < _pixels.Length; i++)
            {
                _pixels[i] = transparent;
                _ink[i] = false;
                _inkColor[i] = -1;
                _fill[i] = -1;
                _paint[i] = -1;
            }

            ClearOverride();
            _points.Clear();
            _crayonStroke.Clear();
            _events.Clear();
            _redo.Clear();
            _penStroke = null;
            _needsReconcile = false;
            _strokeId = 0;
            _hasLastPos = false;
            _regionsDirty = true;
            _dirty = true;
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------
        // Undo / Redo
        // ------------------------------------------------------------------

        private void AddEvent(CanvasEvent ev)
        {
            _events.Add(ev);
            _redo.Clear();          // thao tác mới → không Redo được nữa
            Changed?.Invoke();
        }

        /// <summary>Bỏ thao tác cuối (một nét bút, một nét sáp hoặc một lần đổ thùng sơn).</summary>
        public bool Undo()
        {
            if (_events.Count == 0 || IsDrawingStroke) return false;
            _redo.Add(_events[_events.Count - 1]);
            _events.RemoveAt(_events.Count - 1);
            ReplayAll();
            return true;
        }

        /// <summary>Làm lại thao tác vừa Undo.</summary>
        public bool Redo()
        {
            if (_redo.Count == 0 || IsDrawingStroke) return false;
            _events.Add(_redo[_redo.Count - 1]);
            _redo.RemoveAt(_redo.Count - 1);
            ReplayAll();
            return true;
        }

        private bool IsDrawingStroke => _crayonStroke.Count > 0 || _penStroke != null;

        /// <summary>
        /// Dựng lại TOÀN BỘ bức vẽ từ danh sách thao tác: dữ liệu chấm điểm (mực, màu tô,
        /// point cloud) lẫn hình trên màn hình. Nét sáp trở về phân loại lúc vẽ (viền/tô),
        /// lần chấm sau sẽ xét lại (Reconcile) như bình thường.
        /// </summary>
        private void ReplayAll()
        {
            bool anyCrayonOutline = false;
            foreach (var ev in _events)
            {
                if (ev.Stroke == null || !ev.Stroke.Auto) continue;
                ev.Stroke.IsFill = ev.OriginalIsFill;
                if (!ev.Stroke.IsFill) anyCrayonOutline = true;
            }

            RebuildFromEvents();

            var transparent = new Color32(255, 255, 255, 0);   // trắng trong suốt: lọc Bilinear không tạo viền đen quanh nét
            for (int i = 0; i < _pixels.Length; i++) { _pixels[i] = transparent; _paint[i] = -1; }
            foreach (var ev in _events)
            {
                if (ev.BucketPixels != null)
                {
                    Color32 c = palette.ColorOf(ev.ColorId);
                    foreach (int i in ev.BucketPixels)
                    {
                        _paint[i] = ev.ColorId;
                        if (!_ink[i]) _pixels[i] = c;
                    }
                    continue;
                }

                DrawnStroke st = ev.Stroke;
                if (st.Points.Count == 0) continue;
                var first = new Vector2(st.Points[0].X, st.Points[0].Y);
                if (st.Auto) BeginCrayonStroke(ev.Seed);
                else DrawDot(first, st.Radius, st.ColorId);
                for (int k = 1; k < st.Points.Count; k++)
                {
                    var a = new Vector2(st.Points[k - 1].X, st.Points[k - 1].Y);
                    var b = new Vector2(st.Points[k].X, st.Points[k].Y);
                    if (st.Auto) CrayonLine(a, b, st.Radius, st.ColorId);
                    else DrawLine(a, b, st.Radius, st.ColorId);
                }
                if (st.Auto && !_firstStamped) StampCrayon(first, Vector2.right, st.Radius, st.ColorId);
            }

            _needsReconcile = anyCrayonOutline;
            _hasLastPos = false;
            ClearOverride();
            _dirty = true;
            Changed?.Invoke();
        }

        public void SetBrushColor(Color c) => brushColor = c;

        /// <summary>Bản sao hình đang hiển thị trên canvas (nét sáp như người chơi thấy).</summary>
        public Texture2D CaptureTexture()
        {
            var copy = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            copy.SetPixelData(_pixels, 0);
            copy.Apply();
            return copy;
        }

        /// <summary>
        /// Hiện một hình khác thay cho bức vẽ (vd dạng hoàn thiện, phủ cả khung canvas).
        /// Dữ liệu chấm điểm không đổi. Clear() hoặc ClearOverride() trả lại bức vẽ.
        /// </summary>
        public void ShowOverride(Texture tex)
        {
            if (_image != null && tex != null) _image.texture = tex;
        }

        public void ClearOverride()
        {
            if (_image != null) _image.texture = _texture;
        }

        /// <summary>Ẩn / hiện canvas trên màn hình (vd khi vào bếp).</summary>
        public void SetVisible(bool visible)
        {
            if (_image != null) _image.enabled = visible;
        }

        public void SetTool(Tool tool) => CurrentTool = tool;

        /// <summary>Chọn màu tô theo ColorID trong palette.</summary>
        public void SetColor(int colorId)
        {
            if (palette == null || palette.Count == 0) { CurrentColorId = 0; return; }
            CurrentColorId = Mathf.Clamp(colorId, 0, palette.Count - 1);
        }

        // ------------------------------------------------------------------
        // Tô màu, đóng nét, phân tích vùng
        // ------------------------------------------------------------------

        /// <summary>
        /// Vật cản = mực + các đoạn vá khe hở. Đoạn vá chỉ tồn tại trong mặt nạ
        /// này, không vẽ lên màn hình và không đổi point cloud của $P.
        /// closureOnly (nếu cần) nhận các pixel chỉ thuộc đoạn vá.
        /// </summary>
        private bool[] BuildBarrier(out bool[] closure)
        {
            int n = textureSize * textureSize;
            closure = new bool[n];
            foreach (var seg in OutlineCloser.FindClosures(_points, closeGapPixels))
                Raster.DrawSegment(closure, textureSize, textureSize, seg, 2);

            var barrier = new bool[n];
            for (int i = 0; i < n; i++) barrier[i] = _ink[i] || closure[i];
            return barrier;
        }

        private void TryFill(Vector2 pos)
        {
            if (palette == null || palette.Count == 0)
            {
                Debug.LogWarning("[DrawingCanvas] Chưa gán Palette nên không tô được.");
                return;
            }

            bool[] closure;
            bool[] barrier = BuildBarrier(out closure);

            List<int> region = FloodFill.FindRegion(barrier, textureSize, textureSize,
                                                    (int)pos.x, (int)pos.y, out bool touchesBorder);

            if (region.Count == 0) return;   // bấm trúng nét mực

            if (touchesBorder)
            {
                Debug.LogWarning("[DrawingCanvas] Vùng này hở (chạm mép canvas) nên không tô. " +
                                 "Hãy vẽ khép kín nét.");
                return;
            }

            Color32 c = palette.ColorOf(CurrentColorId);
            var inRegion = new bool[_fill.Length];
            var filled = new List<int>(region);
            foreach (int idx in region)
            {
                inRegion[idx] = true;
                _fill[idx] = CurrentColorId;
                _paint[idx] = CurrentColorId;
                if (!_ink[idx]) _pixels[idx] = c;
            }

            // Tô luôn các pixel của đoạn vá kề vùng, để không còn đường trắng ở chỗ vá
            for (int y = 1; y < textureSize - 1; y++)
            {
                for (int x = 1; x < textureSize - 1; x++)
                {
                    int i = y * textureSize + x;
                    if (!closure[i] || _ink[i]) continue;
                    if (inRegion[i - 1] || inRegion[i + 1] ||
                        inRegion[i - textureSize] || inRegion[i + textureSize])
                    {
                        _fill[i] = CurrentColorId;
                        _paint[i] = CurrentColorId;
                        _pixels[i] = c;
                        filled.Add(i);
                    }
                }
            }
            _dirty = true;
            AddEvent(new CanvasEvent { BucketPixels = filled.ToArray(), ColorId = CurrentColorId });
        }

        /// <summary>
        /// Xét lại mọi nét sáp đang là viền (StrokeClassifier.Reconcile) — sửa các nét
        /// tô được vẽ TRƯỚC khi viền khép kín. Có nét đổi thì dựng lại mặt nạ mực, bản
        /// đồ màu tô và point cloud từ danh sách thao tác. Màn hình giữ nguyên (nét
        /// viền và nét tô trông giống nhau). Gọi tự động trước khi chấm điểm.
        /// </summary>
        public void EnsureReconciled()
        {
            if (!_needsReconcile || !HasPalette) return;
            _needsReconcile = false;

            var strokes = new List<DrawnStroke>();
            foreach (var ev in _events) if (ev.Stroke != null) strokes.Add(ev.Stroke);

            int before = 0;
            foreach (var st in strokes) if (st.IsFill) before++;
            if (!StrokeClassifier.Reconcile(strokes, textureSize, textureSize, closeGapPixels,
                                            minRegionArea, palette.Table))
                return;

            int after = 0;
            foreach (var st in strokes) if (st.IsFill) after++;
            RebuildFromEvents();
            if (logOnEvaluate)
                Debug.Log($"[DrawingCanvas] Xét lại: {after - before} nét sáp đổi từ VIỀN sang TÔ.");
        }

        /// <summary>Dựng lại _ink, _inkColor, _fill, _points theo đúng thứ tự thao tác.</summary>
        private void RebuildFromEvents()
        {
            for (int i = 0; i < _ink.Length; i++) { _ink[i] = false; _inkColor[i] = -1; _fill[i] = -1; }
            _points.Clear();
            _strokeId = 0;

            foreach (var ev in _events)
            {
                if (ev.BucketPixels != null)
                {
                    foreach (int i in ev.BucketPixels) if (!_ink[i]) _fill[i] = ev.ColorId;
                    continue;
                }

                DrawnStroke st = ev.Stroke;
                StampStroke(st.Points, !st.IsFill, st.Radius, st.ColorId);
                if (st.IsFill) continue;

                foreach (Point p in st.Points) _points.Add(new Point(p.X, p.Y, _strokeId, st.ColorId));
                _strokeId++;
            }
            _regionsDirty = true;
        }

        /// <summary>Danh sách vùng kín hiện có (đã tính cả đoạn vá khe hở).</summary>
        public RegionSet AnalyzeRegions()
        {
            EnsureReconciled();
            bool[] closure;
            bool[] barrier = BuildBarrier(out closure);
            return RegionAnalyzer.Analyze(barrier, textureSize, textureSize, minRegionArea);
        }

        /// <summary>
        /// Chấm điểm đầy đủ một nguyên liệu: hình ($P) + bộ phận (số lượng, diện tích, màu).
        /// Trả về null nếu chưa vẽ gì / chưa gán template hoặc palette.
        /// </summary>
        public ScoreResult ScoreIngredient(IngredientTemplate template, PDollarRecognizer recognizer,
                                           out float distance)
        {
            distance = -1f;
            if (template == null || !template.IsValid || palette == null || palette.Count == 0)
                return null;

            PointCloud cloud = BuildPointCloud();
            if (cloud == null) return null;

            // Nguyên liệu có nhiều mẫu: so với tất cả, lấy mẫu giống nhất
            distance = recognizer.MatchBest(cloud, template.GetClouds(), out _);
            float shape = PDollarRecognizer.ScoreFromDistance(distance, template.maxDistance);

            return IngredientScorer.Score(shape, AnalyzeRegions(), _fill, palette.Table,
                                          template.shapeWeight, template.parts,
                                          template.missingPartCap,
                                          template.minShape, template.shapeCap,
                                          template.roundnessCap, _inkColor);
        }

        /// <summary>Bức vẽ hiện tại thu về lưới màu (cho cách chấm ảnh màu).</summary>
        public ColorSketch BuildSketch() => ColorSketch.FromPaint(_paint, textureSize, textureSize);

        /// <summary>
        /// Chấm kiểu ẢNH MÀU (SketchScorer): hình thân (Chamfer + IoU) + hình chi tiết
        /// (cuống, lá) + màu theo vị trí so với mẫu tô sẵn. Không phân biệt viền / tô, không phụ thuộc thứ tự vẽ.
        /// rivals: các nguyên liệu khác trong game — bức vẽ giống một nguyên liệu khác
        /// rõ rệt hơn đề bài (vd vẽ ớt chuông khi đề là cà chua) thì không đạt.
        /// null nếu chưa vẽ gì / thiếu template hoặc palette.
        /// </summary>
        public SketchResult ScoreSketch(IngredientTemplate template,
                                        IEnumerable<IngredientTemplate> rivals = null)
        {
            if (template == null || !HasPalette) return null;
            return SketchScorer.Score(BuildSketch(), template.GetSketchShapes(), palette.Table,
                                      template.ToSketchParams(), IngredientTemplate.ToRivals(template, rivals));
        }

        /// <summary>
        /// Tạo PointCloud đã chuẩn hóa từ nét vẽ hiện tại.
        /// Trả về null nếu chưa đủ điểm.
        /// </summary>
        public PointCloud BuildPointCloud(string name = "drawn")
        {
            EnsureReconciled();
            if (_points.Count < 2)
            {
                if (logOnEvaluate) Debug.LogWarning("[DrawingCanvas] Chưa đủ điểm để tạo PointCloud.");
                return null;
            }
            return new PointCloud(name, _points);
        }

        /// <summary>
        /// Chấm điểm nét vẽ hiện tại so với một template.
        /// Trả về -1 nếu chưa vẽ gì.
        /// </summary>
        public float Evaluate(PointCloud template, PDollarRecognizer recognizer, float maxDistance = 0.09f)
        {
            var cloud = BuildPointCloud();
            if (cloud == null || template == null) return -1f;

            float distance = recognizer.Match(cloud, template);
            float score = recognizer.MatchScore(cloud, template, maxDistance);

            if (logOnEvaluate)
            {
                Debug.Log($"[DrawingCanvas] điểm thô: {_points.Count} | stroke: {_strokeId} | " +
                          $"khoảng cách: {distance:F5} | score: {score:P1}");
            }
            return score;
        }
    }
}
