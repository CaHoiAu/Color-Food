using ColorFood.Data;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mesh;

public class DishPopup : MonoBehaviour
{
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private Image dishImage;
    [SerializeField] private Transform ingredientList;
    [SerializeField] private IngredientItem itemPrefab;
    [SerializeField] private Button closeButton;

    private readonly List<IngredientItem> _items = new List<IngredientItem>();

    private void Awake()
    {
        if (closeButton != null) closeButton.onClick.AddListener(Hide);
    }

    public void Show(RecipeDefinition dish)
    {
        titleText.text = dish.dishName;
        dishImage.sprite = dish.dishImage;

        foreach (IngredientItem old in _items) Destroy(old.gameObject);
        _items.Clear();

        foreach (IngredientTemplate ing in dish.ingredients)
        {
            if (ing == null) continue;
            IngredientItem item = Instantiate(itemPrefab, ingredientList);
            item.Set(ing);
            _items.Add(item);
        }
        gameObject.SetActive(true);
    }

    public void Hide() => gameObject.SetActive(false);
}