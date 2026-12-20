using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Thùng rác ở Counter (object tên "Bin" trong Counter): thả món cháy / món hỏng vào để vứt.
/// KitchenScreen tự gắn component này — không cần gắn tay.
/// </summary>
public class TrashBin : MonoBehaviour
{
    private static readonly List<TrashBin> _all = new List<TrashBin>();

    private void OnEnable() { if (!_all.Contains(this)) _all.Add(this); }
    private void OnDisable() => _all.Remove(this);

    /// <summary>Điểm màn hình có nằm trên một thùng rác đang hiện không.</summary>
    public static bool IsUnder(Vector2 screen)
    {
        foreach (TrashBin b in _all)
            if (b != null && KitchenUi.Contains((RectTransform)b.transform, screen)) return true;
        return false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => _all.Clear();
}
