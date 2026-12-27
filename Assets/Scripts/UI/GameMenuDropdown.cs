using UnityEngine;
using UnityEngine.Events;

public class GameMenuDropdown : MonoBehaviour
{
    [SerializeField] private SettingPopup settingPopup;
    [SerializeField] private UnityEvent onSetting;
    [SerializeField] private UnityEvent onRecipeBook;

    public void OpenAt(int index)
    {
        switch (index)
        {
            case 0: break;
            case 1: OpenSetting(); break;
            case 2: onRecipeBook.Invoke(); break;
        }
    }
    public void OpenSetting()
    {
        if (settingPopup == null)
            settingPopup = FindFirstObjectByType<SettingPopup>(FindObjectsInactive.Include);
        if (settingPopup != null) settingPopup.Open();
        else if (onSetting.GetPersistentEventCount() == 0)
            Debug.LogWarning("[GameMenuDropdown] Chưa có SettingPopup: gắn script SettingPopup vào popup Setting.", this);
        onSetting.Invoke();
    }
}