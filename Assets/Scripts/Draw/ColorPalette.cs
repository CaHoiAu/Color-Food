using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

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

    [Tooltip("Gọi khi chọn màu – kéo hàm đổi màu của công cụ tô vào đây")]
    [SerializeField] private UnityEvent<Color> onColorSelected;

    private readonly List<ColorSwatch> _swatches = new List<ColorSwatch>();
    private int _selected = -1;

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
            s.Setup(c.color, locked, () => Select(index));
            _swatches.Add(s);
        }

        // giữ lại màu đang chọn nếu vẫn còn mở
        if (_selected >= 0 && _selected < colors.Count && colors[_selected].unlockLevel <= PlayerProgress.Level)
            _swatches[_selected].SetSelected(true);
        else
            _selected = -1;
    }

    private void Select(int index)
    {
        if (_selected >= 0 && _selected < _swatches.Count) _swatches[_selected].SetSelected(false);
        _selected = index;
        _swatches[index].SetSelected(true);
        onColorSelected.Invoke(colors[index].color);
    }
}