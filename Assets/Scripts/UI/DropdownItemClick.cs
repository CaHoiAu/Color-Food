using UnityEngine;
using UnityEngine.EventSystems;

public class DropdownItemClick : MonoBehaviour, IPointerClickHandler
{
    public void OnPointerClick(PointerEventData eventData)
    {
        // Trong danh sách, con đầu tiên của Content là bản mẫu đã tắt → dòng thật bắt đầu từ 1
        int index = transform.GetSiblingIndex() - 1;

        GameMenuDropdown menu = GetComponentInParent<GameMenuDropdown>();
        if (menu != null) menu.OpenAt(index);
    }
}