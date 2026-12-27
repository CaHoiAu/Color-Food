using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Màn hình popup Setting. Gắn vào object gốc của popup (object bật / tắt cả popup).
/// Mở từ nút thứ 2 của dropdown menu (GameMenuDropdown), đóng bằng nút Close
/// hoặc bấm vào nền tối phía sau (nếu gán).
/// </summary>
public class SettingPopup : MonoBehaviour
{
    [Tooltip("Nút đóng popup (vd nút X). Để trống nếu bạn tự gán Hide() vào On Click.")]
    [SerializeField] private Button closeButton;
    [Tooltip("Nút phủ nền tối phía sau popup: bấm ra ngoài thì đóng. Để trống = không dùng.")]
    [SerializeField] private Button backgroundButton;
    [Tooltip("Ẩn popup khi vào game.")]
    [SerializeField] private bool hideOnStart = true;

    public bool IsOpen => gameObject.activeSelf;

    private bool _opening;

    private void Awake()
    {
        if (closeButton != null) closeButton.onClick.AddListener(Hide);
        if (backgroundButton != null) backgroundButton.onClick.AddListener(Hide);
        // popup đang tắt sẵn trong scene thì Awake chạy ngay lúc Open() bật nó lên → không ẩn lại
        if (hideOnStart && !_opening) gameObject.SetActive(false);
    }

    /// <summary>Mở popup, đưa lên trên cùng các UI cùng cấp.</summary>
    public void Open()
    {
        _opening = true;
        gameObject.SetActive(true);
        _opening = false;
        transform.SetAsLastSibling();
    }

    public void Hide() => gameObject.SetActive(false);

    public void Toggle()
    {
        if (IsOpen) Hide(); else Open();
    }
}
