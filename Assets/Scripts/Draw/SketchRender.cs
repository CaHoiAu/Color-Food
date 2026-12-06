using UnityEngine;
using ColorFood.Data;
using ColorFood.Recognition;

namespace ColorFood.Drawing
{
    /// <summary>
    /// Vẽ ảnh màu (ColorSketch) ra texture: dạng hoàn thiện (tô phẳng có đổ bóng) và khung
    /// chứa hình. Dùng chung cho GameLoop (SampleScene) và DrawingPanel (Kitchen).
    /// </summary>
    public static class SketchRender
    {
        /// <summary>
        /// Ảnh màu → texture NGUYÊN LIỆU HOÀN CHỈNH: tô phẳng có đổ bóng (cel shading) theo khối
        /// khai trong template.shadeParts (xem CelShader). template = null → mọi màu dùng khối CẦU.
        /// Phủ đúng khung canvas để thay thế bức vẽ.
        /// </summary>
        public static Texture2D Finished(ColorSketch s, ColorPaletteAsset palette, IngredientTemplate template = null)
            => CelShader.Render(s, palette, template);

        /// <summary>Khung (UV 0..1) bao phần có màu, chừa lề — để hình thu nhỏ chỉ hiện nguyên liệu.</summary>
        public static Rect ContentUv(ColorSketch s)
        {
            int n = s.Size, minX = n, minY = n, maxX = -1, maxY = -1;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (s.Cells[y * n + x] != ColorSketch.Empty)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
            if (maxX < 0) return new Rect(0, 0, 1, 1);
            float side = Mathf.Max(maxX - minX, maxY - minY) * 1.15f + 4;
            float cx = (minX + maxX) / 2f, cy = (minY + maxY) / 2f;
            return new Rect((cx - side / 2) / n, (cy - side / 2) / n, side / n, side / n);
        }
    }
}
