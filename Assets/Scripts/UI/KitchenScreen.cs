using UnityEngine;
using UnityEngine.UI;

public class KitchenScreen : MonoBehaviour
{
    [SerializeField] private Button plateButton;        // nút Plate ở bếp
    [SerializeField] private Button backButton;         // nút "← Bếp" trong màn vẽ
    [SerializeField] private GameObject drawingPanel;   // DrawingPanel
    [SerializeField] private OrderRail orderRail;

    [Tooltip("Bật cho bản thu dữ liệu: khách không mất kiên nhẫn khi đang vẽ")]
    [SerializeField] private bool pausePatienceWhileDrawing = false;

    private void Awake()
    {
        plateButton.onClick.AddListener(OpenDrawing);
        backButton.onClick.AddListener(CloseDrawing);
        drawingPanel.SetActive(false);
    }

    public void OpenDrawing()
    {
        drawingPanel.SetActive(true);
        if (pausePatienceWhileDrawing && orderRail != null) orderRail.SetPatiencePaused(true);
    }

    public void CloseDrawing()
    {
        // Chỉ ẩn panel, không xóa gì → mở lại vẫn thấy hình đang vẽ dở
        drawingPanel.SetActive(false);
        if (orderRail != null) orderRail.SetPatiencePaused(false);
    }
}