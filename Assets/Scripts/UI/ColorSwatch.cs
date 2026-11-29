using System;
using UnityEngine;
using UnityEngine.UI;

public class ColorSwatch : MonoBehaviour
{
    [SerializeField] private Image colorImage;
    [SerializeField] private Button button;
    [SerializeField] private GameObject lockIcon;
    [SerializeField] private GameObject selectedFrame;
    [SerializeField] private Color lockedColor = new Color(0.5f, 0.5f, 0.5f, 1f);

    public void Setup(Color color, bool locked, Action onClick)
    {
        colorImage.color = locked ? lockedColor : new Color(color.r, color.g, color.b, 1f);
        lockIcon.SetActive(locked);
        button.interactable = !locked;
        button.onClick.RemoveAllListeners();
        if (!locked) button.onClick.AddListener(() => onClick());
        SetSelected(false);
    }

    public void SetSelected(bool on)
    {
        if (selectedFrame != null) selectedFrame.SetActive(on);
    }
}