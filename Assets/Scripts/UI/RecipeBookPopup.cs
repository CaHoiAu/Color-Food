using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ColorFood.Data;

public class RecipeBookPopup : MonoBehaviour
{
    [Header("Các trang (theo thứ tự trong sách)")]
    [SerializeField] private List<IngredientTemplate> pages = new List<IngredientTemplate>();

    [Header("Nội dung trang")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private GameObject contentRoot;        // object Content
    [SerializeField] private Image drawingImage;
    [SerializeField] private Image stepsImage;
    [SerializeField] private Image passImage;
    [SerializeField] private Image failImage;
    [SerializeField] private Transform colorList;
    [SerializeField] private Image colorDotPrefab;

    [Header("Trang khóa")]
    [SerializeField] private GameObject lockedRoot;         // object Locked
    [SerializeField] private TMP_Text lockedText;

    [Header("Lật trang")]
    [SerializeField] private Button prevButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private TMP_Text pageText;

    private readonly List<Image> _dots = new List<Image>();
    private int _page;                                      // nhớ trang đang xem giữa các lần mở

    private void Awake()
    {
        if (prevButton != null) prevButton.onClick.AddListener(() => ShowPage(_page - 1));
        if (nextButton != null) nextButton.onClick.AddListener(() => ShowPage(_page + 1));
    }

    /// <summary>Mở sách ở trang đang xem dở (lần đầu: trang 1). Gắn vào menu Recipe book.</summary>
    public void Open()
    {
        gameObject.SetActive(true);
        ShowPage(_page);
    }

    /// <summary>Mở sách ở đúng trang của một nguyên liệu (vd từ màn vẽ).</summary>
    public void Show(IngredientTemplate ing)
    {
        int i = pages.IndexOf(ing);
        if (i >= 0) _page = i;
        Open();
    }

    public void Hide() => gameObject.SetActive(false);

    private void ShowPage(int index)
    {
        if (pages.Count == 0) return;
        _page = Mathf.Clamp(index, 0, pages.Count - 1);
        IngredientTemplate ing = pages[_page];

        bool locked = ing == null || ing.unlockLevel > PlayerProgress.Level;
        contentRoot.SetActive(!locked);
        lockedRoot.SetActive(locked);

        if (locked)
        {
            titleText.text = "???";
            lockedText.text = ing != null ? $"Mở ở Level {ing.unlockLevel}" : "Chưa có";
        }
        else
        {
            titleText.text = string.IsNullOrEmpty(ing.displayName) ? ing.ingredientId : ing.displayName;
            SetSprite(drawingImage, ing.icon);
            SetSprite(stepsImage, ing.stepsImage);
            SetSprite(passImage, ing.passExample);
            SetSprite(failImage, ing.failExample);
            FillColors(ing.colors);
        }

        if (prevButton != null) prevButton.interactable = _page > 0;
        if (nextButton != null) nextButton.interactable = _page < pages.Count - 1;
        if (pageText != null) pageText.text = $"{_page + 1} / {pages.Count}";
    }

    private void FillColors(List<Color> colors)
    {
        foreach (Image old in _dots) Destroy(old.gameObject);
        _dots.Clear();
        foreach (Color c in colors)
        {
            Image dot = Instantiate(colorDotPrefab, colorList);
            dot.color = new Color(c.r, c.g, c.b, 1f);
            _dots.Add(dot);
        }
    }

    private static void SetSprite(Image img, Sprite s)
    {
        if (img == null) return;
        img.sprite = s;
        img.enabled = s != null;
    }
}