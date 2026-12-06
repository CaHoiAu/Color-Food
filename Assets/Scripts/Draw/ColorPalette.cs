using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using ColorFood.Data;

[System.Serializable]
public class PaletteColor
{
    public string name = "Red";
    public Color color = Color.red;
    public int unlockLevel = 1;
}

public class ColorPalette : MonoBehaviour
{
    [SerializeField] private List<PaletteColor> colors = new List<PaletteColor>();
    [SerializeField] private ColorSwatch swatchPrefab;

    [Header("Nối với bút vẽ")]
    [Tooltip("Palette dùng để CHẤM ĐIỂM (palette_default). Mỗi ô màu ở trên được ghép với màu " +
             "cùng TÊN trong palette này (không phân biệt hoa thường); không có tên trùng thì lấy " +
             "màu gần nhất. Mẫu nguyên liệu được thu bằng palette này nên phải ghép đúng thì mới chấm được màu.")]
    [SerializeField] private ColorPaletteAsset paletteAsset;
    [Tooltip("Bật: ô màu hiển thị đúng màu của palette chấm điểm — chọn màu nào thì nét vẽ ra đúng màu đó.")]
    [SerializeField] private bool showPaletteColors = true;

    [Tooltip("Gọi khi chọn màu – kéo hàm đổi màu của công cụ tô vào đây")]
    [SerializeField] private UnityEvent<Color> onColorSelected;

    /// <summary>Chọn màu: ColorID trong paletteAsset (-1 nếu chưa gán paletteAsset).</summary>
    public event Action<int> ColorIdSelected;

    private readonly List<ColorSwatch> _swatches = new List<ColorSwatch>();
    private int _selected = -1;

    public ColorPaletteAsset PaletteAsset => paletteAsset;
    /// <summary>ColorID (trong paletteAsset) của ô đang chọn, -1 = chưa chọn.</summary>
    public int SelectedColorId => _selected >= 0 ? PaletteIdOf(_selected) : -1;

    public void SetPaletteAsset(ColorPaletteAsset asset)
    {
        paletteAsset = asset;
        if (isActiveAndEnabled) Build();
    }

    private void OnEnable()
    {
        PlayerProgress.LevelChanged += OnLevelChanged;
        Build();
    }

    private void OnDisable()
    {
        PlayerProgress.LevelChanged -= OnLevelChanged;
    }

    private void OnLevelChanged(int level) => Build();

    private void Build()
    {
        foreach (ColorSwatch s in _swatches) Destroy(s.gameObject);
        _swatches.Clear();

        for (int i = 0; i < colors.Count; i++)
        {
            int index = i;   // giữ bản sao cho lambda
            PaletteColor c = colors[i];
            bool locked = c.unlockLevel > PlayerProgress.Level;

            ColorSwatch s = Instantiate(swatchPrefab, transform);
            s.Setup(DisplayColor(i), locked, () => Select(index));
            _swatches.Add(s);
        }

        // giữ lại màu đang chọn nếu vẫn còn mở
        if (_selected >= 0 && _selected < colors.Count && colors[_selected].unlockLevel <= PlayerProgress.Level)
            _swatches[_selected].SetSelected(true);
        else
            _selected = -1;
    }

    /// <summary>Chọn ô màu thứ index (bỏ qua nếu đang khóa).</summary>
    public void Select(int index)
    {
        if (index < 0 || index >= colors.Count || index >= _swatches.Count) return;
        if (colors[index].unlockLevel > PlayerProgress.Level) return;

        if (_selected >= 0 && _selected < _swatches.Count) _swatches[_selected].SetSelected(false);
        _selected = index;
        _swatches[index].SetSelected(true);
        onColorSelected.Invoke(DisplayColor(index));
        ColorIdSelected?.Invoke(PaletteIdOf(index));
    }

    /// <summary>Chọn ô màu mở đầu tiên nếu chưa chọn ô nào.</summary>
    public void SelectFirstUnlocked()
    {
        if (_selected >= 0) return;
        for (int i = 0; i < colors.Count; i++)
            if (colors[i].unlockLevel <= PlayerProgress.Level) { Select(i); return; }
    }

    private Color DisplayColor(int index)
    {
        int id = PaletteIdOf(index);
        if (showPaletteColors && id >= 0) return paletteAsset.ColorOf(id);
        return colors[index].color;
    }

    /// <summary>Ô màu → ColorID trong paletteAsset: trùng tên trước, không có thì màu gần nhất.</summary>
    public int PaletteIdOf(int index)
    {
        if (paletteAsset == null || paletteAsset.Count == 0 || index < 0 || index >= colors.Count) return -1;
        PaletteColor c = colors[index];

        for (int i = 0; i < paletteAsset.Count; i++)
            if (string.Equals(paletteAsset.NameOf(i).Trim(), c.name.Trim(), StringComparison.OrdinalIgnoreCase))
                return i;

        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < paletteAsset.Count; i++)
        {
            Color p = paletteAsset.ColorOf(i);
            float dr = p.r - c.color.r, dg = p.g - c.color.g, db = p.b - c.color.b;
            float d = dr * dr + dg * dg + db * db;
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }
}
