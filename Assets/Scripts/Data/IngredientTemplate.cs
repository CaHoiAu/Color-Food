using System.Collections.Generic;
using UnityEngine;
using ColorFood.Recognition;

namespace ColorFood.Data
{
    /// <summary>
    /// Từ vựng hình dạng cố định — dùng chung với cột ShapeType trong sheet
    /// Ingredients để lọc và kiểm tra va chạm silhouette.
    /// </summary>
    public enum ShapeType { Circle, Ellipse, Blob, Rectangle, Triangle, Strip, Other }

    /// <summary>Sáu khối cơ bản dùng để đổ bóng nguyên liệu hoàn chỉnh (cel shading).</summary>
    public enum ShadeBlock
    {
        /// <summary>CẦU: cà chua, cam, nho, bông súp lơ.</summary>
        Sphere,
        /// <summary>TRỤ: chân nấm, chuối, xúc xích, cuống.</summary>
        Cylinder,
        /// <summary>NÓN: cà rốt, đầu ớt, quả dâu.</summary>
        Cone,
        /// <summary>VÒM: mũ nấm, phần bông súp lơ, bánh bao (mặt dưới luôn tối).</summary>
        Dome,
        /// <summary>DẸT: lá, lát phô mai, lát bánh mì.</summary>
        Flat,
        /// <summary>MẶT UỐN SÓNG: xà lách, cải xoăn, lá cà rốt.</summary>
        Wavy
    }

    /// <summary>
    /// Một bộ phận khi đổ bóng: các ô màu người chơi tô bằng một trong <see cref="colors"/>
    /// được coi là bộ phận này và đổ bóng theo <see cref="block"/>.
    /// </summary>
    [System.Serializable]
    public class ShadePart
    {
        [Tooltip("Tên bộ phận (dùng cho ô 'On Top Of' của bộ phận khác).")]
        public string name = "body";
        [Tooltip("Tên màu trong palette (không phân biệt hoa thường), vd red, dark red.")]
        public string[] colors = new string[0];
        public ShadeBlock block = ShadeBlock.Sphere;
        [Tooltip("Tên bộ phận nằm DƯỚI bộ phận này. Bộ phận này đổ một dải bóng tiếp giáp lên nó " +
                 "và viền chỗ hai bộ phận chạm nhau dùng màu viền của bộ phận này. Để trống = không có.")]
        public string onTopOf = "";
        [Tooltip("Chi tiết nhận diện (hạt dâu, gân lá, rãnh ớt...): tô phẳng màu NỀN, nằm trên lớp bóng.")]
        public bool detail;
        [Tooltip("Chỉ cho khối DẸT: thêm một vệt SÁNG mảnh dọc mép trên-trái.")]
        public bool flatHighlight;
    }

    /// <summary>
    /// Một lần đổ thùng sơn trong Template Recorder: tại điểm (x, y) của canvas recorder,
    /// làm sau <see cref="order"/> nét đầu tiên, bằng màu <see cref="color"/>.
    /// </summary>
    [System.Serializable]
    public struct RecordedFill
    {
        public int order;
        public float x, y;
        public int color;
    }

    /// <summary>
    /// Dữ liệu để Template Recorder dựng lại mẫu CHÍNH XÁC như lúc vẽ (không dùng ảnh màu đã
    /// thu nhỏ làm lớp nền — tránh nhòe khi nạp lại). Không dùng khi chấm điểm.
    /// </summary>
    [System.Serializable]
    public class RecorderEditData
    {
        [Tooltip("true = mẫu dựng lại được hoàn toàn từ nét + các lần đổ thùng sơn.")]
        public bool complete;
        [Tooltip("Bán kính bút của từng nét (chỉ số = StrokeID).")]
        public int[] strokeRadii = new int[0];
        public RecordedFill[] fills = new RecordedFill[0];
    }

    /// <summary>
    /// Một nét vẽ mẫu PHỤ của nguyên liệu (cách vẽ khác: nhìn nghiêng, cắt
    /// lát, số nét khác…). Điểm thô, cùng hệ tọa độ với rawPoints.
    /// </summary>
    [System.Serializable]
    public class TemplateVariant
    {
        public string label = "";
        public Point[] rawPoints = new Point[0];
        public int strokeCount;

        [Tooltip("Ảnh màu của mẫu (ColorSketch.ToRle) — do Template Recorder ghi khi vẽ có màu.")]
        [HideInInspector] public string colorMap = "";
        [HideInInspector] public int colorMapSize;
        [HideInInspector] public RecorderEditData editData = new RecorderEditData();

        public bool IsValid => rawPoints != null && rawPoints.Length >= 2;
    }

    /// <summary>
    /// Template của một nguyên liệu: nét vẽ mẫu + dung sai chấm điểm.
    ///
    /// Đây là DỮ LIỆU, không phải code — thêm nguyên liệu mới chỉ cần tạo
    /// thêm một asset (bằng Template Recorder), không viết dòng code nào.
    ///
    /// Lưu điểm THÔ (chưa chuẩn hóa) thay vì điểm đã chuẩn hóa, để nếu sau
    /// này đổi SamplingCount hoặc cách chuẩn hóa thì không phải vẽ lại mẫu.
    ///
    /// Tọa độ: gốc dưới-trái, trục Y hướng LÊN — cùng hệ với DrawingCanvas.
    ///
    /// NHIỀU MẪU: một nguyên liệu có thể có nhiều cách vẽ. Mẫu 1 là
    /// rawPoints (giữ nguyên tên trường để asset cũ không phải sửa), các mẫu
    /// tiếp theo nằm trong extraVariants. Khi chấm điểm, nét vẽ được so với
    /// TẤT CẢ mẫu và lấy mẫu giống nhất — thêm mẫu không bao giờ làm điểm tụt.
    /// Mọi mẫu dùng chung maxDistance và luật bộ phận.
    ///
    /// LẬT: từ mỗi mẫu còn tự sinh bản lật trái ↔ phải (autoMirror), nên lá
    /// bên trái hay bên phải đều được. KHÔNG tự sinh bản xoay nghiêng: xoay làm
    /// quả dài (ớt chuông) nằm nghiêng khớp được với quả tròn — muốn chấp nhận
    /// một tư thế khác thì vẽ nó thành một mẫu riêng.
    /// </summary>
    [CreateAssetMenu(menuName = "Color Food/Ingredient Template", fileName = "template_new")]
    public class IngredientTemplate : ScriptableObject
    {
        [Header("Định danh")]
        public string ingredientId = "new_ingredient";
        public string displayName = "";
        public Sprite icon;
        public ShapeType shapeType = ShapeType.Blob;

        [Header("Recipe book")]
        public int unlockLevel = 1;   // level mở trang này trong sách
        public Sprite stepsImage;     // hình các bước vẽ
        public Sprite passExample;    // hình vẽ ĐẠT mẫu
        public Sprite failExample;    // hình vẽ KHÔNG đạt mẫu (vd cà chua vẽ thành ớt chuông)
        public List<Color> colors = new List<Color>();   // các màu cần dùng

        [Header("Chấm điểm")]
        [Tooltip("Khoảng cách ứng với score = 0, RIÊNG cho nguyên liệu này. " +
                 "Hình khó vẽ (tam giác) cần giá trị lớn hơn hình dễ (tròn). " +
                 "Dùng tab 'Thử chấm điểm' trong Template Recorder để tìm giá trị phù hợp.")]
        public float maxDistance = 0.12f;

        [Header("Nét vẽ mẫu (do Template Recorder ghi)")]
        [Tooltip("Mẫu 1 (mẫu chính).")]
        public Point[] rawPoints = new Point[0];
        public int strokeCount;

        [Tooltip("Mẫu 2, 3… — các cách vẽ khác của cùng nguyên liệu. " +
                 "Thêm bằng Template Recorder (Lưu → Thêm mẫu mới).")]
        public TemplateVariant[] extraVariants = new TemplateVariant[0];

        [Header("Tự sinh bản lật (không cần vẽ lại)")]
        [Tooltip("Tự sinh thêm bản lật trái ↔ phải (quả quay hướng ngược lại).")]
        public bool autoMirror = true;

        [Header("Bộ phận và màu (bước 4)")]
        [Tooltip("Trọng số của điểm hình ($P) so với tổng trọng số các bộ phận.")]
        [Range(0f, 1f)] public float shapeWeight = 0.4f;

        [Tooltip("Thiếu bộ phận bắt buộc thì điểm tổng không vượt quá giá trị này " +
                 "(nên dưới ngưỡng đạt 0.7).")]
        [Range(0f, 1f)] public float missingPartCap = 0.5f;

        [Tooltip("Hình ($P) dưới ngưỡng này thì điểm tổng cũng bị chặn, dù tô màu đúng hết. " +
                 "Không có luật này, tô màu đúng có thể bù cho một nét vẽ sai hình rõ rệt " +
                 "(ví dụ hình 0.42 + bộ phận hoàn hảo vẫn ra tổng ~0.77 với trọng số mặc định). " +
                 "0 = tắt (không chặn theo hình).")]
        [Range(0f, 1f)] public float minShape = 0.5f;

        [Tooltip("Hình dưới minShape thì điểm tổng không vượt quá giá trị này.")]
        [Range(0f, 1f)] public float shapeCap = 0.5f;

        [Tooltip("Một bộ phận có minRoundness (độ tròn) mà đo được thấp hơn ngưỡng đó " +
                 "thì điểm tổng không vượt quá giá trị này — giống cơ chế shapeCap, " +
                 "nhưng xét độ tròn TỪNG vùng thay vì hình toàn cục ($P). Bắt đúng case " +
                 "outline gồ ghề (méo như amip) mà $P vẫn cho hình khá cao.")]
        [Range(0f, 1f)] public float roundnessCap = 0.5f;

        [Tooltip("Luật từng bộ phận: số lượng, diện tích, màu. Để trống = chỉ chấm hình. " +
                 "Có thể điền nhanh bằng menu Color Food → Presets.")]
        public PartRule[] parts = new PartRule[0];

        [Header("Đổ bóng nguyên liệu hoàn chỉnh")]
        [Tooltip("Khối cho các màu không có trong danh sách Shade Parts.")]
        public ShadeBlock defaultShadeBlock = ShadeBlock.Sphere;
        [Tooltip("Mỗi bộ phận: màu nào → khối cơ bản nào, nằm trên bộ phận nào. Để trống = cả nguyên " +
                 "liệu dùng Default Shade Block.")]
        public ShadePart[] shadeParts = new ShadePart[0];

        [Header("Cách chấm ảnh màu (không phân biệt viền / tô)")]
        [Tooltip("Khoảng cách hình THÂN D (Chamfer p95 + IoU) ứng với điểm hình = 0. " +
                 "Hiệu chỉnh bằng tab 'Thử chấm điểm' của Template Recorder.")]
        public float shapeMaxDistance = 0.8f;

        [Tooltip("Trọng số hình của các phần CHI TIẾT (cuống, lá — mọi màu không phải thân). " +
                 "Tổng = shapeWeight × hình thân + detailWeight × chi tiết + phần còn lại × màu. " +
                 "Mẫu chỉ một màu: trọng số này dồn sang màu.")]
        [Range(0f, 0.6f)] public float detailWeight = 0.2f;

        [Tooltip("Độ lệch hình (1 − IoU) của một phần chi tiết ứng với điểm chi tiết = 0.")]
        [Range(0.2f, 1f)] public float detailMaxDistance = 0.6f;

        [Tooltip("Chi tiết lệch hình tới mức này (1 − IoU) vẫn đủ điểm — chỉ cần đúng KIỂU dáng, " +
                 "không cần giống hệt mẫu. 0 = đòi khớp sát.")]
        [Range(0f, 0.4f)] public float detailTolerance = 0.12f;

        [Tooltip("Khi so chi tiết, chấp nhận chi tiết xoay lệch tới ±góc này (độ). " +
                 "Lớn hơn = khoan dung hơn, nhưng chi tiết của các quả na ná nhau dễ bị coi là cùng kiểu.")]
        [Range(0f, 45f)] public float detailRotation = 15f;

        [Tooltip("…và dài / ngắn hơn mẫu tới ±tỉ lệ này.")]
        [Range(0f, 0.3f)] public float detailStretch = 0.08f;

        [Tooltip("Chi tiết có cánh nhọn (vd lá đài cà chua): vẽ cũng có cánh nhọn thì được điểm này, " +
                 "không cần đúng số cánh như mẫu. 0 = tắt (phải khớp số cánh).")]
        [Range(0f, 1f)] public float spikyDetailCredit = 0.9f;

        [Tooltip("Mỗi phần màu của mẫu tô được ≥ tỉ lệ này diện tích thì không bị trừ điểm phủ.")]
        [Range(0.1f, 1f)] public float minColorCoverage = 0.6f;

        [Tooltip("So với nguyên liệu khác: nguyên liệu khác được điểm cao hơn đề bài QUÁ mức này thì " +
                 "bức vẽ bị coi là giống nó hơn → không đạt (chặn ở shapeCap). " +
                 "0 = khắt khe nhất: hễ có nguyên liệu khác cao hơn đề bài là không đạt. " +
                 "Lớn hơn = khoan dung hơn với các nguyên liệu na ná nhau.")]
        [Range(0f, 0.3f)] public float rivalMargin = 0.05f;

        [Tooltip("Ảnh màu của mẫu 1 (ColorSketch.ToRle) — do Template Recorder ghi khi vẽ có màu. " +
                 "Trống = mẫu chỉ có nét: chỉ chấm hình, không chấm màu.")]
        [HideInInspector] public string colorMap = "";
        [HideInInspector] public int colorMapSize;
        [Tooltip("Dữ liệu dựng lại mẫu 1 trong Template Recorder (bán kính nét, các lần đổ thùng sơn).")]
        [HideInInspector] public RecorderEditData editData = new RecorderEditData();

        [TextArea]
        public string notes;

        [System.NonSerialized] private PointCloud[] _clouds;
        [System.NonSerialized] private List<SketchShape> _sketchShapes;

        /// <summary>Tổng số mẫu, kể cả mẫu 1 (rawPoints) — tính cả mẫu rỗng.</summary>
        public int VariantCount => 1 + (extraVariants != null ? extraVariants.Length : 0);

        /// <summary>Có ít nhất một mẫu đủ điểm để chấm.</summary>
        public bool IsValid
        {
            get
            {
                for (int i = 0; i < VariantCount; i++)
                    if (IsVariantValid(i)) return true;
                return false;
            }
        }

        public Point[] GetVariantPoints(int index)
            => index == 0 ? rawPoints : extraVariants[index - 1].rawPoints;

        public int GetVariantStrokeCount(int index)
            => index == 0 ? strokeCount : extraVariants[index - 1].strokeCount;

        public string GetVariantLabel(int index)
        {
            string label = index == 0 ? "" : extraVariants[index - 1]?.label;
            return string.IsNullOrEmpty(label)
                ? "Mẫu " + (index + 1) + (index == 0 ? " (chính)" : "")
                : "Mẫu " + (index + 1) + ": " + label;
        }

        private bool IsVariantValid(int index)
        {
            Point[] pts = index == 0 ? rawPoints : extraVariants[index - 1]?.rawPoints;
            return pts != null && pts.Length >= 2;
        }

        /// <summary>
        /// PointCloud đã chuẩn hóa của MỌI mẫu hợp lệ cùng các biến thể góc độ
        /// tự sinh (xoay / lật), tính MỘT LẦN rồi cache — không chuẩn hóa lại mỗi
        /// lần chấm điểm. Tên mỗi cloud cho biết nó từ mẫu nào, biến đổi gì
        /// (ví dụ "tomato#2 lật xoay -15°"). Chỉ số trong mảng này KHÁC chỉ số mẫu.
        /// </summary>
        public IReadOnlyList<PointCloud> GetClouds()
        {
            if (_clouds != null) return _clouds;

            var list = new List<PointCloud>();
            for (int i = 0; i < VariantCount; i++)
            {
                if (!IsVariantValid(i)) continue;
                foreach (var (suffix, points) in PointTransform.Variants(
                             GetVariantPoints(i), 0f, 0f, autoMirror))
                    list.Add(new PointCloud(ingredientId + "#" + (i + 1) + suffix, points));
            }
            _clouds = list.ToArray();
            return _clouds;
        }

        /// <summary>PointCloud của mẫu hợp lệ đầu tiên (null nếu không có).</summary>
        public PointCloud GetCloud()
        {
            var clouds = GetClouds();
            return clouds.Count > 0 ? clouds[0] : null;
        }

        /// <summary>Ảnh màu của một mẫu; null nếu mẫu đó chưa vẽ có màu.</summary>
        public ColorSketch GetVariantSketch(int index)
        {
            string rle = index == 0 ? colorMap : extraVariants[index - 1].colorMap;
            int size = index == 0 ? colorMapSize : extraVariants[index - 1].colorMapSize;
            return ColorSketch.FromRle(size, rle);
        }

        /// <summary>
        /// Mọi biến thể cho cách chấm ảnh màu (SketchScorer): từng mẫu × các góc
        /// xoay / lật tự sinh. Mẫu có ảnh màu dùng ảnh đó; mẫu chỉ có nét thì dựng
        /// bóng từ nét (chỉ chấm hình). Tính một lần rồi cache.
        /// </summary>
        public IReadOnlyList<SketchShape> GetSketchShapes()
        {
            if (_sketchShapes != null) return _sketchShapes;

            _sketchShapes = new List<SketchShape>();
            for (int i = 0; i < VariantCount; i++)
            {
                ColorSketch sketch = GetVariantSketch(i);
                if (sketch == null && IsVariantValid(i)) sketch = ColorSketch.FromStrokes(GetVariantPoints(i));
                if (sketch == null) continue;
                _sketchShapes.AddRange(SketchScorer.PrepareTemplate(
                    sketch, ingredientId + "#" + (i + 1), autoMirror));
            }
            return _sketchShapes;
        }

        /// <summary>Tên hiển thị cho người chơi (displayName, trống thì dùng ingredientId).</summary>
        public string DisplayNameOrId => string.IsNullOrEmpty(displayName) ? ingredientId : displayName;

        /// <summary>Thông số chấm ảnh màu của nguyên liệu này.</summary>
        public SketchParams ToSketchParams() => new SketchParams
        {
            ShapeMaxDistance = shapeMaxDistance,
            DetailMaxDistance = detailMaxDistance,
            DetailTolerance = detailTolerance,
            DetailRotation = detailRotation,
            DetailStretch = detailStretch,
            SpikyDetailCredit = spikyDetailCredit,
            ShapeWeight = shapeWeight,
            DetailWeight = detailWeight,
            MinCoverage = minColorCoverage,
            MinShape = minShape,
            ShapeCap = shapeCap,
            RivalMargin = rivalMargin
        };

        /// <summary>
        /// Mẫu của các nguyên liệu KHÁC để so khi chấm (SketchScorer.Rival): bỏ chính
        /// target và các template cùng ingredientId; null nếu không còn ai.
        /// </summary>
        public static List<SketchScorer.Rival> ToRivals(IngredientTemplate target,
                                                       IEnumerable<IngredientTemplate> candidates)
        {
            if (candidates == null) return null;
            var list = new List<SketchScorer.Rival>();
            foreach (var t in candidates)
            {
                if (t == null || t == target || (target != null && t.ingredientId == target.ingredientId)) continue;
                var shapes = t.GetSketchShapes();
                if (shapes.Count > 0) list.Add(new SketchScorer.Rival(t.DisplayNameOrId, shapes));
            }
            return list.Count > 0 ? list : null;
        }

        /// <summary>Thay nét vẽ (và ảnh màu, nếu có) của một mẫu có sẵn (index 0 = mẫu chính).</summary>
        public void SetVariant(int index, Point[] points, int strokes, ColorSketch sketch = null)
        {
            string rle = sketch != null ? sketch.ToRle() : "";
            int size = sketch != null ? sketch.Size : 0;
            // nét đổi → dữ liệu dựng lại cũ không còn đúng (Template Recorder ghi lại ngay sau đó)
            if (index == 0) { rawPoints = points; strokeCount = strokes; colorMap = rle; colorMapSize = size; editData = new RecorderEditData(); }
            else
            {
                extraVariants[index - 1].editData = new RecorderEditData();
                extraVariants[index - 1].rawPoints = points;
                extraVariants[index - 1].strokeCount = strokes;
                extraVariants[index - 1].colorMap = rle;
                extraVariants[index - 1].colorMapSize = size;
            }
            InvalidateCache();
        }

        /// <summary>Dữ liệu dựng lại của một mẫu cho Template Recorder (null = không có / mẫu cũ).</summary>
        public RecorderEditData GetVariantEditData(int index)
        {
            if (index < 0 || index >= VariantCount) return null;
            RecorderEditData d = index == 0 ? editData : extraVariants[index - 1].editData;
            return d != null && d.complete ? d : null;
        }

        /// <summary>Ghi dữ liệu dựng lại của một mẫu (null = xóa: mẫu sẽ nạp lại theo ảnh màu).</summary>
        public void SetVariantEditData(int index, RecorderEditData data)
        {
            if (index < 0 || index >= VariantCount) return;
            if (data == null) data = new RecorderEditData();
            if (index == 0) editData = data;
            else extraVariants[index - 1].editData = data;
        }

        /// <summary>Thêm một mẫu mới, trả về chỉ số của nó. Mẫu chính còn trống thì điền vào đó.</summary>
        public int AddVariant(Point[] points, int strokes, string label = "", ColorSketch sketch = null)
        {
            if (!IsVariantValid(0))
            {
                SetVariant(0, points, strokes, sketch);
                return 0;
            }

            var list = new List<TemplateVariant>(extraVariants ?? new TemplateVariant[0]);
            list.Add(new TemplateVariant
            {
                label = label,
                rawPoints = points,
                strokeCount = strokes,
                colorMap = sketch != null ? sketch.ToRle() : "",
                colorMapSize = sketch != null ? sketch.Size : 0
            });
            extraVariants = list.ToArray();
            InvalidateCache();
            return list.Count;
        }

        /// <summary>
        /// Xóa một mẫu. Xóa mẫu chính thì mẫu 2 được đôn lên thay; nếu chỉ còn
        /// một mẫu thì không xóa (trả về false).
        /// </summary>
        public bool RemoveVariant(int index)
        {
            if (VariantCount <= 1 || index < 0 || index >= VariantCount) return false;

            var list = new List<TemplateVariant>(extraVariants);
            if (index == 0)
            {
                rawPoints = list[0].rawPoints;
                strokeCount = list[0].strokeCount;
                colorMap = list[0].colorMap;
                colorMapSize = list[0].colorMapSize;
                editData = list[0].editData;
                list.RemoveAt(0);
            }
            else list.RemoveAt(index - 1);

            extraVariants = list.ToArray();
            InvalidateCache();
            return true;
        }

        /// <summary>Gọi khi điểm mẫu bị thay từ code (Inspector tự gọi OnValidate).</summary>
        public void InvalidateCache() { _clouds = null; _sketchShapes = null; }

        private void OnEnable() => InvalidateCache();
        private void OnValidate() => InvalidateCache();
    }
}
