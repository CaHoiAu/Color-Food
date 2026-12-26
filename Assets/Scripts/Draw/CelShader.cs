using System.Collections.Generic;
using UnityEngine;
using ColorFood.Data;
using ColorFood.Recognition;

namespace ColorFood.Drawing
{
    /// <summary>
    /// Ảnh màu người chơi vẽ (đã làm sạch) → NGUYÊN LIỆU HOÀN CHỈNH tô phẳng có đổ bóng
    /// (cel shading) theo "Quy tắc đổ bóng nguyên liệu hoàn chỉnh":
    ///   • mỗi bộ phận 3 tông NỀN / TỐI / SÁNG, không gradient, không texture, không bóng đáy;
    ///   • một nguồn sáng duy nhất từ TRÊN-TRÁI 45°;
    ///   • màu TỐI / SÁNG / TỐI SÂU / VIỀN suy ra từ màu palette theo HSV;
    ///   • khối của từng bộ phận khai trong IngredientTemplate.shadeParts (6 khối cơ bản);
    ///   • thứ tự lớp: TỐI → NỀN (vùng sáng) → bóng tiếp giáp → điểm SÁNG → chi tiết
    ///     (→ VIỀN nếu bật DrawOutline; mặc định không viền).
    /// Hình dạng và màu giữ nguyên như người chơi vẽ. Chưa làm khối con lặp lại (bông súp lơ,
    /// múi ớt...). Hàng 0 của texture = dưới cùng, khớp ColorSketch.
    /// </summary>
    public static class CelShader
    {
        /// <summary>Cạnh texture kết quả tối đa (ảnh màu 256 → 1024).</summary>
        public const int MaxSize = 1024;

        // Tông
        private const byte Dark = 0, Base = 1, Light = 2, Deep = 3;
        private const int Outside = int.MinValue;

        // ---- Tỉ lệ theo quy tắc ----
        private const float DarkShare = 0.30f;          // vùng TỐI 25–35% diện tích
        private const float OutlineRatio = 0.0275f;     // viền 2.5–3% cạnh dài nhất
        private const float ContactBand = 0.12f;        // bóng tiếp giáp 10–15% chiều cao khối dưới
        private const float DomeUnder = 0.15f;          // mặt dưới của VÒM
        private const float FlatEdge = 0.10f;           // cạnh dày của khối DẸT (× r)
        private const float WavyEdge = 0.12f;           // mặt quay xuống-phải của MẶT SÓNG (× r)
        /// <summary>
        /// Vẽ VIỀN quanh nguyên liệu và giữa các bộ phận. Mặc định TẮT: các bộ phận tách nhau bằng
        /// màu và bóng tiếp giáp. Đặt true (vd trong Awake của một script) để bật lại.
        /// </summary>
        public static bool DrawOutline = false;

        /// <summary>Độ làm mượt mép (× kích thước một ô ảnh màu). Lớn hơn = mép tròn trịa hơn nhưng
        /// góc nhọn (đầu cuống, mép lá) bị bo tròn hơn.</summary>
        public static float EdgeSmooth = 2f;

        private const int MinComponent = 30;            // mảnh nhỏ hơn (pixel) bỏ qua đổ bóng
        // VIỀN = TỐI giảm sáng 40% (cùng hue): đủ tối để không lẫn với vùng bóng
        // hay với màu sẫm cùng họ trong palette (vd viền của red ≠ dark red).
        private const float OutlineDarken = 0.60f;

        private struct Tones
        {
            public Color32 Base, Dark, Light, Deep, Outline;
            public Color32 Of(byte tone) =>
                tone == CelShader.Base ? Base : tone == CelShader.Light ? Light : tone == CelShader.Deep ? Deep : Dark;
        }

        private class PartInfo
        {
            public string Name = "";
            public ShadeBlock Block;
            public string OnTopOf = "";
            public bool Detail, FlatHighlight;
            public int Below = -1;     // chỉ số bộ phận nằm dưới
            public int Area;
        }

        public static Texture2D Render(ColorSketch s, ColorPaletteAsset palette, IngredientTemplate template)
        {
            int n = s.Size;
            int sc = Mathf.Max(1, MaxSize / n);
            int S = n * sc;
            int N = S * S;

            // ---------- 1. Nâng độ phân giải, làm mượt mép ----------
            var ids = new List<int>();
            foreach (int c in s.Cells) if (c != ColorSketch.Empty && !ids.Contains(c)) ids.Add(c);
            // có mipmap: hiện nhỏ (trong giỏ, lúc kéo) vẫn mượt, không vỡ hạt
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true)
            { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var outPx = new Color32[N];
            if (ids.Count == 0) { tex.SetPixels32(outPx); tex.Apply(true); return tex; }

            // Làm mượt mép: 2 lượt làm mờ hộp (≈ lọc tam giác) xóa bậc thang của lưới ô ảnh màu
            int blurR = Mathf.Max(1, Mathf.RoundToInt(sc * EdgeSmooth));
            float alphaK = (2 * blurR + 1) * 0.75f / 1.5f;      // mép trong suốt dày ~2 px
            var cov = new float[N];
            var best = new float[N];
            var col = new int[N];
            for (int i = 0; i < N; i++) col[i] = ColorSketch.Empty;
            var low = new float[n * n];
            for (int k = 0; k < ids.Count; k++)
            {
                for (int i = 0; i < low.Length; i++) low[i] = s.Cells[i] == ids[k] ? 1f : 0f;
                float[] m = Upsample(low, n, sc);
                BoxBlur(m, S, blurR);
                BoxBlur(m, S, blurR);
                for (int i = 0; i < N; i++)
                {
                    float v = m[i];
                    cov[i] += v;
                    if (v > best[i]) { best[i] = v; col[i] = ids[k]; }
                }
            }
            best = null; low = null;

            var inside = new bool[N];
            var alpha = new float[N];
            for (int i = 0; i < N; i++)
            {
                inside[i] = cov[i] >= 0.5f;
                alpha[i] = Mathf.Clamp01((cov[i] - 0.5f) * alphaK + 0.5f);
                if (cov[i] <= 0.02f) col[i] = ColorSketch.Empty;
            }
            cov = null;

            // ---------- 2. Bộ phận ----------
            var parts = new List<PartInfo>();
            var partOfColor = new Dictionary<int, int>();
            ShadePart[] spec = template != null && template.shadeParts != null ? template.shadeParts : new ShadePart[0];
            int defaultPart = -1;
            foreach (int c in ids)
            {
                string cname = palette != null && c >= 0 && c < palette.Count ? palette.NameOf(c).Trim() : "";
                ShadePart sp = null;
                foreach (ShadePart p in spec)
                {
                    if (p == null || p.colors == null) continue;
                    foreach (string nm in p.colors)
                        if (nm != null && string.Equals(nm.Trim(), cname, System.StringComparison.OrdinalIgnoreCase)) { sp = p; break; }
                    if (sp != null) break;
                }
                int idx;
                if (sp == null)
                {
                    if (defaultPart < 0)
                    {
                        defaultPart = parts.Count;
                        parts.Add(new PartInfo { Block = template != null ? template.defaultShadeBlock : ShadeBlock.Sphere });
                    }
                    idx = defaultPart;
                }
                else
                {
                    idx = parts.FindIndex(q => q.Name == sp.name && q.Name != "");
                    if (idx < 0)
                    {
                        idx = parts.Count;
                        parts.Add(new PartInfo
                        {
                            Name = sp.name ?? "",
                            Block = sp.block,
                            OnTopOf = sp.onTopOf ?? "",
                            Detail = sp.detail,
                            FlatHighlight = sp.flatHighlight
                        });
                    }
                }
                partOfColor[c] = idx;
            }
            foreach (PartInfo p in parts)
                if (!string.IsNullOrEmpty(p.OnTopOf))
                    p.Below = parts.FindIndex(q => string.Equals(q.Name, p.OnTopOf.Trim(), System.StringComparison.OrdinalIgnoreCase));

            var part = new int[N];
            int minX = S, minY = S, maxX = -1, maxY = -1;
            for (int i = 0; i < N; i++)
            {
                if (!inside[i] || col[i] == ColorSketch.Empty) { part[i] = Outside; inside[i] = false; continue; }
                part[i] = partOfColor[col[i]];
                parts[part[i]].Area++;
                int x = i % S, y = i / S;
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (y < minY) minY = y; if (y > maxY) maxY = y;
            }
            if (maxX < 0) { tex.SetPixels32(outPx); tex.Apply(true); return tex; }

            // ---------- 3. Đổ bóng từng khối (theo từng mảng liền) ----------
            var tone = new byte[N];
            for (int i = 0; i < N; i++) tone[i] = Base;
            var comp = new int[N];
            int compId = 0;
            var pix = new List<int>();
            var stack = new Stack<int>();
            for (int i = 0; i < N; i++)
            {
                if (part[i] == Outside || comp[i] != 0 || parts[part[i]].Detail) continue;
                compId++;
                int p = part[i];
                pix.Clear();
                comp[i] = compId; stack.Push(i);
                while (stack.Count > 0)
                {
                    int q = stack.Pop(); pix.Add(q);
                    int qx = q % S, qy = q / S;
                    if (qx > 0) Visit(q - 1); if (qx < S - 1) Visit(q + 1);
                    if (qy > 0) Visit(q - S); if (qy < S - 1) Visit(q + S);
                }
                if (pix.Count >= MinComponent) ShadeComponent(pix, comp, compId, S, parts[p], tone);

                void Visit(int j)
                {
                    if (comp[j] == 0 && part[j] == p) { comp[j] = compId; stack.Push(j); }
                }
            }

            // ---------- 4. Bóng tiếp giáp: khối trên đổ một dải TỐI lên khối dưới ----------
            for (int a = 0; a < parts.Count; a++)
            {
                int b = parts[a].Below;
                if (b < 0 || b == a || parts[b].Detail) continue;
                int bMin = S, bMax = -1;
                for (int i = 0; i < N; i++)
                    if (part[i] == b) { int y = i / S; if (y < bMin) bMin = y; if (y > bMax) bMax = y; }
                if (bMax < 0) continue;
                int h = Mathf.Max(1, Mathf.RoundToInt(ContactBand * (bMax - bMin + 1)));
                for (int i = 0; i < N; i++)
                {
                    if (part[i] != b) continue;
                    int x = i % S, y = i / S;
                    // có khối trên nằm ngay phía trên trong khoảng h → dải bóng
                    for (int d = 1; d <= h; d++)
                    {
                        int yy = y + d;
                        if (yy >= S) break;
                        if (part[yy * S + x] == a) { if (tone[i] != Deep) tone[i] = Dark; break; }
                    }
                }
            }

            // ---------- 5. Khoảng cách tới biên bộ phận (chỉ khi vẽ VIỀN) ----------
            float outline = Mathf.Max(2f, OutlineRatio * (Mathf.Max(maxX - minX, maxY - minY) + 1));
            float[] dist = null;
            int[] src = null, otherPart = null, otherCol = null;
            if (DrawOutline)
            {
                int reach = Mathf.CeilToInt(outline) + 2;
                dist = new float[N];
                src = new int[N];
                otherPart = new int[N];
                otherCol = new int[N];
                var queue = new Queue<int>();
                for (int i = 0; i < N; i++)
                {
                    dist[i] = float.MaxValue; src[i] = -1;
                    if (part[i] == Outside) continue;
                    int x = i % S, y = i / S;
                    int nb = -1;
                    if (x == 0 || x == S - 1 || y == 0 || y == S - 1) nb = -2;
                    else if (part[i - 1] != part[i]) nb = i - 1;
                    else if (part[i + 1] != part[i]) nb = i + 1;
                    else if (part[i - S] != part[i]) nb = i - S;
                    else if (part[i + S] != part[i]) nb = i + S;
                    if (nb == -1) continue;
                    dist[i] = 0; src[i] = i;
                    otherPart[i] = nb >= 0 ? part[nb] : Outside;
                    otherCol[i] = nb >= 0 ? col[nb] : ColorSketch.Empty;
                    queue.Enqueue(i);
                }
                while (queue.Count > 0)
                {
                    int q = queue.Dequeue();
                    int qx = q % S, qy = q / S, o = src[q], ox = o % S, oy = o / S;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = qx + dx, ny = qy + dy;
                            if (nx < 0 || ny < 0 || nx >= S || ny >= S) continue;
                            int j = ny * S + nx;
                            if (part[j] != part[q]) continue;
                            float d = Mathf.Sqrt((nx - ox) * (nx - ox) + (ny - oy) * (ny - oy));
                            if (d < dist[j] && d <= reach) { dist[j] = d; src[j] = o; queue.Enqueue(j); }
                        }
                }
            }

            // ---------- 6. Tô màu ----------
            var tones = new Dictionary<int, Tones>();
            foreach (int c in ids)
            {
                Color32? shadow = null;
                if (palette != null && palette.TryShadowOf(c, out Color32 sh)) shadow = sh;   // Custom Shadow trong palette
                tones[c] = MakeTones(palette != null && c >= 0 && c < palette.Count
                    ? (Color)palette.ColorOf(c) : new Color(0.35f, 0.35f, 0.35f), shadow);
            }

            // 6a. Điểm bên trong hình
            for (int i = 0; i < N; i++)
            {
                if (!inside[i] || alpha[i] <= 0f) continue;
                Tones t = tones[col[i]];
                PartInfo p = parts[part[i]];
                Color32 c = p.Detail ? t.Base : t.Of(tone[i]);                  // chi tiết: NỀN, trên lớp bóng
                if (DrawOutline)
                {
                    int o = src[i];
                    if (o >= 0)
                    {
                        int op = otherPart[o];
                        if (op == Outside) { if (dist[i] < outline) c = t.Outline; }
                        else if (dist[i] < outline * 0.5f)
                        {
                            // hai bộ phận chạm nhau: viền của bộ phận nằm trước
                            int front = Front(part[i], op, parts);
                            c = front == part[i] ? t.Outline : tones[otherCol[o]].Outline;
                        }
                    }
                }
                c.a = (byte)Mathf.RoundToInt(alpha[i] * 255f);
                outPx[i] = c;
            }

            // 6a'. Khử răng cưa ranh giới giữa các tông / màu bên trong (quy tắc cho phép 1–2 px)
            AntiAliasInterior(outPx, inside, S);

            // 6b. Mép mềm ngoài cùng (khử răng cưa): có viền → màu VIỀN; không viền → màu của
            //     điểm bên trong gần nhất, để mép đúng tông NỀN / TỐI chỗ đó.
            for (int i = 0; i < N; i++)
            {
                if (inside[i] || alpha[i] <= 0f || col[i] == ColorSketch.Empty) continue;
                Color32 c = DrawOutline ? tones[col[i]].Outline : NearestInside(i, S, inside, outPx, tones[col[i]].Base);
                c.a = (byte)Mathf.RoundToInt(alpha[i] * 255f);
                outPx[i] = c;
            }
            // điểm trong suốt mượn màu điểm gần nhất → mipmap không bị viền đen quanh hình
            BleedTransparent(outPx, S);
            tex.SetPixels32(outPx);
            tex.Apply(true);
            return tex;
        }

        // =====================================================================
        // Khối cơ bản
        // =====================================================================

        private static void ShadeComponent(List<int> pix, int[] comp, int id, int S, PartInfo p, byte[] tone)
        {
            int area = pix.Count;
            float cx = 0, cy = 0;
            int yMin = S, yMax = -1;
            foreach (int i in pix)
            {
                int x = i % S, y = i / S;
                cx += x; cy += y;
                if (y < yMin) yMin = y; if (y > yMax) yMax = y;
            }
            cx /= area; cy /= area;
            float r = Mathf.Sqrt(area / Mathf.PI);
            foreach (int i in pix) tone[i] = Dark;                              // 1. tô toàn bộ bằng TỐI

            bool In(int x, int y) => x >= 0 && y >= 0 && x < S && y < S && comp[y * S + x] == id;

            // Vùng sáng = hình ∩ bản sao dịch lên trên-trái d (y hướng lên) → TỐI là lưỡi liềm dưới-phải
            void LitByShift(int d)
            {
                foreach (int i in pix)
                {
                    int x = i % S, y = i / S;
                    if (In(x + d, y - d)) tone[i] = Base;
                }
            }

            switch (p.Block)
            {
                case ShadeBlock.Sphere:
                case ShadeBlock.Dome:
                    {
                        // tìm độ dịch để vùng TỐI ≈ 30% diện tích (hình người chơi vẽ không tròn đều)
                        float lo = 0.08f * r, hi = 0.9f * r;
                        for (int it = 0; it < 10; it++)
                        {
                            int d = Mathf.RoundToInt((lo + hi) * 0.5f), lit = 0;
                            foreach (int i in pix) { int x = i % S, y = i / S; if (In(x + d, y - d)) lit++; }
                            if (1f - (float)lit / area < DarkShare) lo = (lo + hi) * 0.5f; else hi = (lo + hi) * 0.5f;
                        }
                        LitByShift(Mathf.RoundToInt((lo + hi) * 0.5f));
                        if (p.Block == ShadeBlock.Dome)
                        {
                            // mặt dưới luôn TỐI
                            var colMin = new Dictionary<int, int>();
                            foreach (int i in pix)
                            {
                                int x = i % S, y = i / S;
                                if (!colMin.TryGetValue(x, out int m) || y < m) colMin[x] = y;
                            }
                            float band = DomeUnder * (yMax - yMin + 1);
                            foreach (int i in pix) { int x = i % S, y = i / S; if (y < colMin[x] + band) tone[i] = Dark; }
                        }
                        // SÁNG: elip tại (-0.4r, +0.4r), 0.25r × 0.15r (×1.3 để đạt ~6% diện tích), trục nghiêng theo mép
                        float ex = cx - 0.4f * r, ey = cy + 0.4f * r, a = 0.325f * r, b = 0.195f * r;
                        float ca = Mathf.Cos(35f * Mathf.Deg2Rad), sa = Mathf.Sin(35f * Mathf.Deg2Rad);
                        foreach (int i in pix)
                        {
                            if (tone[i] != Base) continue;
                            float dx = i % S - ex, dy = i / S - ey;
                            float u = (dx * ca + dy * sa) / a, v = (-dx * sa + dy * ca) / b;
                            if (u * u + v * v <= 1f) tone[i] = Light;
                        }
                        break;
                    }
                case ShadeBlock.Cylinder:
                case ShadeBlock.Cone:
                    ShadeAlongAxis(pix, S, cx, cy, p.Block == ShadeBlock.Cone, tone);
                    break;
                case ShadeBlock.Flat:
                    LitByShift(Mathf.Max(1, Mathf.RoundToInt(FlatEdge * r)));   // cạnh dày dưới-phải = TỐI
                    if (p.FlatHighlight)
                    {
                        int e = Mathf.Max(1, Mathf.RoundToInt(0.04f * r));
                        foreach (int i in pix)
                        {
                            int x = i % S, y = i / S;
                            if (tone[i] == Base && !In(x - e, y + e)) tone[i] = Light;
                        }
                    }
                    break;
                case ShadeBlock.Wavy:
                    LitByShift(Mathf.Max(1, Mathf.RoundToInt(WavyEdge * r)));   // mặt quay xuống-phải = TỐI
                    break;
            }
        }

        /// <summary>
        /// TRỤ / NÓN: theo trục dài của hình (PCA). Mỗi lát cắt ngang trục có tọa độ u = 0 (mép phía
        /// sáng) .. 1 (mép phía tối). TRỤ: TỐI u &gt; 0.65, SÁNG 0.17–0.26. NÓN: TỐI hẹp dần về đỉnh.
        /// </summary>
        private static void ShadeAlongAxis(List<int> pix, int S, float cx, float cy, bool cone, byte[] tone)
        {
            float sxx = 0, sxy = 0, syy = 0;
            foreach (int i in pix)
            {
                float dx = i % S - cx, dy = i / S - cy;
                sxx += dx * dx; sxy += dx * dy; syy += dy * dy;
            }
            float th = 0.5f * Mathf.Atan2(2f * sxy, sxx - syy);
            Vector2 ax = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
            Vector2 w = new Vector2(-ax.y, ax.x);
            Vector2 light = new Vector2(-1f, 1f).normalized;
            if (Vector2.Dot(w, light) > 0f) w = -w;                              // w trỏ về phía TỐI

            int count = pix.Count;
            var sArr = new float[count];
            var tArr = new float[count];
            float sMin = float.MaxValue, sMax = float.MinValue;
            for (int k = 0; k < count; k++)
            {
                float dx = pix[k] % S - cx, dy = pix[k] / S - cy;
                sArr[k] = dx * ax.x + dy * ax.y;
                tArr[k] = dx * w.x + dy * w.y;
                if (sArr[k] < sMin) sMin = sArr[k];
                if (sArr[k] > sMax) sMax = sArr[k];
            }
            const float binW = 2f;
            int nb = Mathf.FloorToInt((sMax - sMin) / binW) + 1;
            var tMin = new float[nb];
            var tMax = new float[nb];
            for (int b = 0; b < nb; b++) { tMin[b] = float.MaxValue; tMax[b] = float.MinValue; }
            var bin = new int[count];
            for (int k = 0; k < count; k++)
            {
                int b = Mathf.Min(nb - 1, Mathf.FloorToInt((sArr[k] - sMin) / binW));
                bin[k] = b;
                if (tArr[k] < tMin[b]) tMin[b] = tArr[k];
                if (tArr[k] > tMax[b]) tMax[b] = tArr[k];
            }
            for (int b = 0; b < nb; b++)
                if (tMin[b] == float.MaxValue)
                {
                    tMin[b] = b > 0 ? tMin[b - 1] : 0f;
                    tMax[b] = b > 0 ? tMax[b - 1] : 0f;
                }
            tMin = Smooth(tMin, 3);
            tMax = Smooth(tMax, 3);

            bool tipFirst = false;
            if (cone)
            {
                int kk = Mathf.Max(1, nb / 5);
                float w0 = 0, w1 = 0;
                for (int b = 0; b < kk; b++) { w0 += tMax[b] - tMin[b]; w1 += tMax[nb - 1 - b] - tMin[nb - 1 - b]; }
                tipFirst = w0 < w1;
            }

            for (int k = 0; k < count; k++)
            {
                int b = bin[k];
                float u = Mathf.Clamp01((tArr[k] - tMin[b]) / Mathf.Max(tMax[b] - tMin[b], 1e-3f));
                bool dark, hl;
                if (!cone)
                {
                    dark = u > 0.65f;
                    hl = u > 0.17f && u < 0.26f;
                }
                else
                {
                    float sp = nb > 1 ? (float)b / (nb - 1) : 0f;
                    if (!tipFirst) sp = 1f - sp;                                // 0 = đỉnh, 1 = đáy
                    dark = u > 0.5f + 0.2f * sp;
                    hl = u > 0.15f && u < 0.24f && sp > 0.2f && sp < 0.85f;
                }
                int i = pix[k];
                if (!dark) tone[i] = hl ? Light : Base;
            }
        }

        // =====================================================================
        // Màu (HSV, theo mục 3 của quy tắc)
        // =====================================================================

        /// <param name="shadow">Màu TỐI tự chọn (Custom Shadow trong palette); null = tự tính.
        /// TỐI SÂU và VIỀN suy ra từ màu TỐI này.</param>
        private static Tones MakeTones(Color c, Color32? shadow = null)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            h *= 360f;
            float dh, ds, dv;
            if (shadow.HasValue)
            {
                Color.RGBToHSV(shadow.Value, out dh, out ds, out dv);
                dh *= 360f;
            }
            else if (s < 0.15f) { dh = 250f; ds = 0.12f; dv = v * 0.82f; }        // trắng / kem → xám tím
            else
            {
                dh = h >= 30f && h <= 70f ? Mathf.Repeat(h - 15f, 360f) : Toward(h, 240f, 15f);
                ds = Mathf.Min(1f, s + 0.075f);
                dv = v * 0.75f;
            }
            float lh = Toward(h, 60f, 7.5f), ls = s * 0.75f, lv = Mathf.Min(1f, v * 1.12f);
            if (ls < 0.03f && lv > 0.96f) lv = 0.96f;                            // không trắng tinh
            return new Tones
            {
                Base = c,
                Dark = shadow.HasValue ? shadow.Value : Hsv(dh, ds, dv),
                Light = Hsv(lh, ls, lv),
                Deep = Hsv(dh, ds, dv * 0.87f),
                Outline = Hsv(dh, Mathf.Min(1f, ds + 0.05f), dv * OutlineDarken),
            };
        }

        /// <summary>Dịch hue về phía target tối đa amt độ, đi đường ngắn nhất, không vượt qua target.</summary>
        private static float Toward(float h, float target, float amt)
        {
            float d = Mathf.DeltaAngle(h, target);
            if (Mathf.Abs(d) <= amt) return target;
            return Mathf.Repeat(h + Mathf.Sign(d) * amt, 360f);
        }

        private static Color32 Hsv(float h, float s, float v) => Color.HSVToRGB(h / 360f, Mathf.Clamp01(s), Mathf.Clamp01(v));

        /// <summary>
        /// Điểm nằm ở ranh giới hai màu (tông khác nhau) → trung bình 3×3 các điểm bên trong hình.
        /// Chỉ chạm vào dải 1–2 px quanh ranh giới; mảng màu vẫn phẳng.
        /// </summary>
        private static void AntiAliasInterior(Color32[] px, bool[] inside, int S)
        {
            var src = (Color32[])px.Clone();
            for (int y = 1; y < S - 1; y++)
                for (int x = 1; x < S - 1; x++)
                {
                    int i = y * S + x;
                    if (!inside[i]) continue;
                    Color32 c0 = src[i];
                    bool edge = false;
                    for (int dy = -1; dy <= 1 && !edge; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = i + dy * S + dx;
                            if (!inside[j]) continue;
                            Color32 c = src[j];
                            if (c.r != c0.r || c.g != c0.g || c.b != c0.b) { edge = true; break; }
                        }
                    if (!edge) continue;
                    int r = 0, g = 0, b = 0, cnt = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = i + dy * S + dx;
                            if (!inside[j]) continue;
                            r += src[j].r; g += src[j].g; b += src[j].b; cnt++;
                        }
                    px[i] = new Color32((byte)(r / cnt), (byte)(g / cnt), (byte)(b / cnt), c0.a);
                }
        }

        /// <summary>Điểm alpha = 0 lấy màu (RGB) của điểm có màu gần nhất, alpha giữ 0.</summary>
        private static void BleedTransparent(Color32[] px, int S)
        {
            int N = S * S;
            var done = new bool[N];
            var queue = new Queue<int>();
            for (int i = 0; i < N; i++)
                if (px[i].a > 0) { done[i] = true; queue.Enqueue(i); }
            while (queue.Count > 0)
            {
                int q = queue.Dequeue();
                int x = q % S, y = q / S;
                Color32 c = px[q];
                if (x > 0) Visit(q - 1); if (x < S - 1) Visit(q + 1);
                if (y > 0) Visit(q - S); if (y < S - 1) Visit(q + S);

                void Visit(int j)
                {
                    if (done[j]) return;
                    done[j] = true;
                    px[j] = new Color32(c.r, c.g, c.b, 0);
                    queue.Enqueue(j);
                }
            }
        }

        /// <summary>Màu của điểm bên trong hình gần nhất (tìm trong bán kính 4 px).</summary>
        private static Color32 NearestInside(int i, int S, bool[] inside, Color32[] px, Color32 fallback)
        {
            int x = i % S, y = i / S, best = -1, bestD = int.MaxValue;
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= S || ny >= S) continue;
                    int j = ny * S + nx, d = dx * dx + dy * dy;
                    if (inside[j] && d < bestD) { bestD = d; best = j; }
                }
            return best >= 0 ? px[best] : fallback;
        }

        /// <summary>Bộ phận nào nằm trước ở chỗ hai bộ phận chạm nhau.</summary>
        private static int Front(int a, int b, List<PartInfo> parts)
        {
            PartInfo pa = parts[a], pb = parts[b];
            if (pa.Detail != pb.Detail) return pa.Detail ? a : b;
            if (pa.Below == b) return a;
            if (pb.Below == a) return b;
            return pa.Area <= pb.Area ? a : b;                                  // không khai: bộ phận nhỏ nằm trên
        }

        // =====================================================================
        // Tiện ích ảnh
        // =====================================================================

        private static float[] Upsample(float[] src, int n, int sc)
        {
            int S = n * sc;
            var dst = new float[S * S];
            for (int y = 0; y < S; y++)
            {
                float fy = Mathf.Clamp((y + 0.5f) / sc - 0.5f, 0f, n - 1);
                int y0 = (int)fy, y1 = Mathf.Min(n - 1, y0 + 1);
                float ty = fy - y0;
                for (int x = 0; x < S; x++)
                {
                    float fx = Mathf.Clamp((x + 0.5f) / sc - 0.5f, 0f, n - 1);
                    int x0 = (int)fx, x1 = Mathf.Min(n - 1, x0 + 1);
                    float tx = fx - x0;
                    float a = src[y0 * n + x0] + (src[y0 * n + x1] - src[y0 * n + x0]) * tx;
                    float b = src[y1 * n + x0] + (src[y1 * n + x1] - src[y1 * n + x0]) * tx;
                    dst[y * S + x] = a + (b - a) * ty;
                }
            }
            return dst;
        }

        /// <summary>Làm mờ hộp tách hai chiều, mép kẹp — tại chỗ.</summary>
        private static void BoxBlur(float[] a, int S, int r)
        {
            var line = new float[S];
            float inv = 1f / (2 * r + 1);
            for (int y = 0; y < S; y++)
            {
                int row = y * S;
                float sum = 0;
                for (int k = -r; k <= r; k++) sum += a[row + Mathf.Clamp(k, 0, S - 1)];
                for (int x = 0; x < S; x++)
                {
                    line[x] = sum * inv;
                    sum += a[row + Mathf.Min(S - 1, x + r + 1)] - a[row + Mathf.Max(0, x - r)];
                }
                System.Array.Copy(line, 0, a, row, S);
            }
            for (int x = 0; x < S; x++)
            {
                float sum = 0;
                for (int k = -r; k <= r; k++) sum += a[Mathf.Clamp(k, 0, S - 1) * S + x];
                for (int y = 0; y < S; y++)
                {
                    line[y] = sum * inv;
                    sum += a[Mathf.Min(S - 1, y + r + 1) * S + x] - a[Mathf.Max(0, y - r) * S + x];
                }
                for (int y = 0; y < S; y++) a[y * S + x] = line[y];
            }
        }

        private static float[] Smooth(float[] a, int r)
        {
            var o = new float[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                float sum = 0;
                for (int k = -r; k <= r; k++) sum += a[Mathf.Clamp(i + k, 0, a.Length - 1)];
                o[i] = sum / (2 * r + 1);
            }
            return o;
        }
    }
}
