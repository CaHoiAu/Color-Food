using UnityEngine;
using UnityEngine.Events;

public class GameMenuDropdown : MonoBehaviour
{
    [SerializeField] private UnityEvent onSetting;
    [SerializeField] private UnityEvent onRecipeBook;

    public void OpenAt(int index)
    {
        switch (index)
        {
            case 0: break;
            case 1: onSetting.Invoke(); break;
            case 2: onRecipeBook.Invoke(); break;
        }
    }
}