using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ColorFood.Data;

public class IngredientItem : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;

    public void Set(IngredientTemplate ing)
    {
        nameText.text = string.IsNullOrEmpty(ing.displayName) ? ing.ingredientId : ing.displayName;
        icon.sprite = ing.icon;
        icon.enabled = ing.icon != null;
    }
}