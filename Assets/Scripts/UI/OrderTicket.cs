using ColorFood.Data;
using NUnit.Framework;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mesh;

public class OrderTicket : MonoBehaviour
{
    [SerializeField] private Image patienceFill;
    [SerializeField] private Image foodImage;

    [SerializeField] private float patienceDuration = 40f;
    [SerializeField, UnityEngine.Range(0f, 1f)] private float yellowBelow = 0.5f;
    [SerializeField, UnityEngine.Range(0f, 1f)] private float redBelow = 0.2f;
    [SerializeField] private Color green = new Color(0.10f, 0.90f, 0.10f);
    [SerializeField] private Color yellow = new Color(1.00f, 0.85f, 0.00f);
    [SerializeField] private Color red = new Color(0.85f, 0.05f, 0.05f);
    [SerializeField] private float fadeDuration = 0.3f;

    public RectTransform Rect { get; private set; }
    public bool IsLeaving { get; private set; }
    public bool PatiencePaused { get; set; }
    public bool PatienceStarted { get; set; }   // OrderRail bật khi thẻ đã vào hẳn màn hình
    public RecipeDefinition Dish { get; private set; }
    public event Action<OrderTicket> Clicked;
    public float Patience01 => patienceDuration > 0f ? _remaining / patienceDuration : 0f;
    /// <summary>Gọi khi thẻ đã mờ hẳn, ngay trước khi bị xóa.</summary>
    public event Action<OrderTicket> Removed;

    private float _remaining;
    private CanvasGroup _group;
    private OrderTicket _source;   // khác null = đây là BẢN SAO, thanh kiên nhẫn chạy theo thẻ này

    public float PatienceDuration => patienceDuration;

    /// <summary>
    /// Biến thẻ này thành bản sao của source (dùng cho OrderImage trong màn vẽ): cùng món,
    /// thanh kiên nhẫn chạy theo source, không tự đếm giờ và không tự xóa.
    /// </summary>
    public void Mirror(OrderTicket source)
    {
        _source = source;
        Setup(source.Dish, source.PatienceDuration);
        SyncFromSource();
    }

    private void SyncFromSource()
    {
        if (_source == null) return;
        _remaining = _source.Patience01 * patienceDuration;
        UpdateBar();
    }
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Awake()
    {
        Rect = (RectTransform)transform;
        _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _remaining = patienceDuration;
        UpdateBar();
        Button button = GetComponent<Button>();
        if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
    }
    /// <summary>OrderRail gọi ngay sau khi sinh thẻ.</summary>
    public void Setup(RecipeDefinition dish, float patience)
    {
        Dish = dish;
        if (dish != null && dish.dishImage != null && foodImage != null) foodImage.sprite = dish.dishImage;
        patienceDuration = patience;
        _remaining = patience;
        UpdateBar();
    }
    // Update is called once per frame
    private void Update()
    {
        if (_source != null) { SyncFromSource(); return; }   // bản sao: chỉ chạy theo thẻ thật
        if (IsLeaving || PatiencePaused || !PatienceStarted) return;
        _remaining -= Time.deltaTime;
        if (_remaining <= 0f)
        {
            _remaining = 0f;
            UpdateBar();
            RemoveOrder();          // hết kiên nhẫn → khách bỏ đi
            return;
        }
        UpdateBar();
    }

    private void UpdateBar()
    {
        if (patienceFill == null) return;
        float p = Patience01;
        patienceFill.fillAmount = p;
        patienceFill.color = p < redBelow ? red : (p < yellowBelow ? yellow : green);
    }
    /// <summary>Đã giao đúng món cho thẻ này (gọi trước khi thẻ mờ đi).</summary>
    public event Action<OrderTicket> Completed;
    public bool IsCompleted { get; private set; }

    /// <summary>Giao món xong: thẻ mờ dần rồi biến mất.</summary>
    public void Complete()
    {
        if (IsLeaving) return;
        IsCompleted = true;
        Completed?.Invoke(this);
        RemoveOrder();
    }

    /// <summary>Xóa thẻ (mờ dần): hết kiên nhẫn hoặc đã giao món.</summary>
    public void RemoveOrder()
    {
        if (IsLeaving) return;
        IsLeaving = true;
        StartCoroutine(FadeAndDestroy());
    }
    //can sua hieu ung cho nay
    private IEnumerator FadeAndDestroy()
    {
        float t = 0f;
        while (t < fadeDuration)
        {
            t += Time.deltaTime;
            _group.alpha = 1f - Mathf.Clamp01(t / fadeDuration);
            yield return null;
        }
        Removed?.Invoke(this);
        Destroy(gameObject);
    }
}
