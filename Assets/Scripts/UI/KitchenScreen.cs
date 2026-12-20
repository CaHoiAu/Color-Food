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

    [Header("Counter (để trống = tự tìm theo tên trong object Counter)")]
    [Tooltip("Giỏ ở Counter: hiện chung danh sách với giỏ trong DrawingPanel, kéo món ra được.")]
    [SerializeField] private RectTransform counterBasket;
    [Tooltip("Nồi, chảo nhận nguyên liệu kéo từ giỏ. Trống = object tên Pot và Pan trong Counter.")]
    [SerializeField] private RectTransform[] cookware = new RectTransform[0];
    [Tooltip("Chỗ để món chờ giao. Trống = object tên ServingPlace trong Counter.")]
    [SerializeField] private RectTransform servingPlace;
    [Tooltip("Thùng rác vứt món cháy / hỏng. Trống = object tên Bin trong Counter.")]
    [SerializeField] private RectTransform trashBin;

    private void Awake()
    {
        plateButton.onClick.AddListener(OpenDrawing);
        backButton.onClick.AddListener(CloseDrawing);
        drawingPanel.SetActive(false);
        SetupCounter();
    }

    private void SetupCounter()
    {
        KitchenBasket.Clear();   // vào bếp: giỏ trống

        Transform counter = FindDeep(drawingPanel.transform.root, "Counter");
        if (counterBasket == null && counter != null) counterBasket = FindDeep(counter, "Basket") as RectTransform;
        if (counterBasket != null)
        {
            var view = counterBasket.GetComponent<BasketView>();
            if (view == null) view = counterBasket.gameObject.AddComponent<BasketView>();
            view.allowDragOut = true;
        }
        else Debug.LogWarning("[KitchenScreen] Không tìm thấy Basket ở Counter.", this);

        if ((cookware == null || cookware.Length == 0) && counter != null)
            cookware = new[] { FindDeep(counter, "Pot") as RectTransform, FindDeep(counter, "Pan") as RectTransform };
        foreach (RectTransform c in cookware)
            if (c != null && c.GetComponent<Cookware>() == null) c.gameObject.AddComponent<Cookware>();

        if (servingPlace == null && counter != null) servingPlace = FindDeep(counter, "ServingPlace") as RectTransform;
        if (servingPlace != null && servingPlace.GetComponent<ServingPlace>() == null)
            servingPlace.gameObject.AddComponent<ServingPlace>();
        else if (servingPlace == null) Debug.LogWarning("[KitchenScreen] Không tìm thấy ServingPlace ở Counter.", this);

        if (trashBin == null && counter != null) trashBin = FindDeep(counter, "Bin") as RectTransform;
        if (trashBin != null && trashBin.GetComponent<TrashBin>() == null) trashBin.gameObject.AddComponent<TrashBin>();
        else if (trashBin == null) Debug.LogWarning("[KitchenScreen] Chưa có thùng rác: thêm object tên Bin vào Counter để vứt món cháy / hỏng.", this);
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        foreach (Transform c in root)
        {
            if (c.name == name) return c;
            Transform found = FindDeep(c, name);
            if (found != null) return found;
        }
        return null;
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