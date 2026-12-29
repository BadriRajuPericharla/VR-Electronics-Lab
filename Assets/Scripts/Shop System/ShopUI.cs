using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ShopUI : MonoBehaviour
{

    [Header("References")]
    [SerializeField] private Transform playerHead;

    [SerializeField] private GameObject shopPanel;
    [SerializeField] private GameObject valuePanel;
    [SerializeField] private GameObject componentPanel;

    [SerializeField] private Transform categoryBtnContainer;
    [SerializeField] private Transform componentBtnContainer;
    [SerializeField] private Transform valueBtnContainer;

    [SerializeField] private Button categoryBtnPrefab;
    [SerializeField] private Button componentBtnPreab;
    [SerializeField] private Button valueBtnPrefab;
    [SerializeField] private Button confirmBtn;

    [SerializeField] private TextMeshProUGUI selectedComponentLabel;

    [Header("Spawn Quantity")]
    [SerializeField] private int spawnQuantity = 1;
    [SerializeField] private int maxSpawnQuantity = 8;

    private TextMeshProUGUI _quantityLabel;

    [Header("Component Scriptable Objs: ")]
    [SerializeField] private List<ComponentEntrySO> allComponents = new List<ComponentEntrySO>();

    [SerializeField] private ShopSpawner shopSpawner;
    [SerializeField] private ShopInputHandler shopInputHandler;


    private bool _isOpen = false;
    private ComponentEntrySO _selectedComponent = null;
    private int _selectedIndex = -1;
    private bool _hasSelectedCategory = false;
    private ComponentCategory _selectedCategory = default;

    private readonly Dictionary<ComponentCategory, Button> _categoryButtons = new Dictionary<ComponentCategory, Button>();
    private readonly Dictionary<ComponentEntrySO, Button> _componentButtons = new Dictionary<ComponentEntrySO, Button>();
    private readonly List<Button> _valueButtons = new List<Button>();

    public bool IsOpen => _isOpen;
    public ComponentEntrySO SelectedComponent => _selectedComponent;
    public int SelectedValueIndex => _selectedIndex;
    public bool HasSelectedCategory => _hasSelectedCategory;
    public ComponentCategory SelectedCategory => _selectedCategory;
    public IReadOnlyList<ComponentEntrySO> AllComponents => allComponents;

    // Read-only access for the guided experiment (Level01) so it can dim
    // categories/components that are not needed yet and highlight the next click.
    public IReadOnlyDictionary<ComponentCategory, Button> CategoryButtons => _categoryButtons;
    public IReadOnlyDictionary<ComponentEntrySO, Button> ComponentButtons => _componentButtons;
    public IReadOnlyList<Button> ValueButtons => _valueButtons;
    public Button ConfirmButton => confirmBtn;

    /// <summary>Fired whenever the open state or selection changes (for immediate guide refresh).</summary>
    public event System.Action StateChanged;


    private void Start()
    {
        shopPanel.SetActive(false);
        valuePanel.SetActive(false);
        componentPanel.SetActive(false);
        confirmBtn.gameObject.SetActive(false);

        shopInputHandler.onShopToggleRequested.AddListener(ToggleShop);
        confirmBtn.onClick.AddListener(OnConfirmPressed);

        BuildCategoryBtns();
        BuildQuantityControls();
    }

    private void OnDestroy()
    {
        shopInputHandler.onShopToggleRequested.RemoveListener(ToggleShop);
    }

    private void ToggleShop()
    {
        //Debug.Log("Shop is Toggle");
        _isOpen = !_isOpen;
        shopPanel.SetActive(_isOpen);

        if (_isOpen)
            ResetSelectionState();

        // The shop panel is fixed in the world (placed by the scene builder) and keeps
        // facing the player through its WorldBillboard; it never follows the player.
        NotifyStateChanged();
    }


    private void ShowComponentsForCategory(ComponentCategory category)
    {
        ClearContainer(componentBtnContainer);
        ResetSelectionState();
        _selectedCategory = category;
        _hasSelectedCategory = true;

        componentPanel.SetActive(true);

        foreach (ComponentEntrySO comp in allComponents)
        {
            if (comp.category != category) continue;

            Button btn = Instantiate(componentBtnPreab, componentBtnContainer);

            Image icon = btn.transform.Find("Icon").gameObject.GetComponent<Image>();

            if(icon != null && comp.icon != null)
            {
                icon.sprite = comp.icon;
            }

            btn.GetComponentInChildren<TextMeshProUGUI>().text = comp.componentName;
            btn.onClick.AddListener(() => OnComponentSelected(comp));
            _componentButtons[comp] = btn;
        }

        NotifyStateChanged();
    }


    private void BuildCategoryBtns()
    {
        HashSet<ComponentCategory> seenCatagories = new HashSet<ComponentCategory>();

        foreach(ComponentEntrySO component in allComponents)
        {
            if (seenCatagories.Contains(component.category)) continue;

            seenCatagories.Add(component.category);

            Button btn = Instantiate(categoryBtnPrefab, categoryBtnContainer);
            btn.GetComponentInChildren<TextMeshProUGUI>().text = component.category.ToString();
            btn.onClick.AddListener(() => ShowComponentsForCategory(component.category));
            _categoryButtons[component.category] = btn;
        }
    }

    private void BuildValueBtns(ComponentEntrySO comp)
    {
        ClearContainer(valueBtnContainer);

        for(int i = 0; i < comp.valueLabels.Count; i++)
        {
            int valueIndex = i;
            Button btn = Instantiate(valueBtnPrefab, valueBtnContainer);
            btn.GetComponentInChildren<TextMeshProUGUI>().text = comp.valueLabels[i];
            btn.onClick.AddListener(() => OnvalueSelected(valueIndex));
            _valueButtons.Add(btn);
        }
    }

    private void OnvalueSelected(int index)
    {
        _selectedIndex = index;
        confirmBtn.gameObject.SetActive(true);
        NotifyStateChanged();
    }

    private void OnComponentSelected(ComponentEntrySO comp)
    {
        _selectedComponent = comp;
        _selectedIndex = -1;

        selectedComponentLabel.text = _selectedComponent.componentName;

        if (comp.HasValues)
        {
            BuildValueBtns(comp);
            valuePanel.SetActive(true);
            confirmBtn.gameObject.SetActive(false);
        }
        else
        {
            ClearContainer(valueBtnContainer);
            valuePanel.SetActive(true);
            confirmBtn.gameObject.SetActive(true);
        }

        NotifyStateChanged();
    }


    private void OnConfirmPressed()
    {
        if(_selectedComponent == null) return;

        float value = 0f;

        if (_selectedComponent.HasValues && _selectedIndex >= 0)
            value = _selectedComponent.values[_selectedIndex];

        int count = Mathf.Clamp(spawnQuantity, 1, Mathf.Max(1, maxSpawnQuantity));
        for (int i = 0; i < count; i++)
        {
            AudioManager.instance?.PlayComponentSpawnSound();
            shopSpawner.SpawnInFrontOfCam(_selectedComponent.prefab, value, _selectedIndex);
        }

        // Back to the default quantity for the next purchase.
        spawnQuantity = 1;
        RefreshQuantityLabel();

        ToggleShop();
    }

    // ------------------------------------------------------------------ quantity multiplier

    private void BuildQuantityControls()
    {
        if (confirmBtn == null) return;
        RectTransform confirmRt = confirmBtn.GetComponent<RectTransform>();
        if (confirmRt == null || confirmRt.parent == null) return;

        // Give the shop panel a little more padding so the quantity row fits neatly.
        if (shopPanel != null)
        {
            RectTransform panelRt = shopPanel.GetComponent<RectTransform>();
            if (panelRt != null)
            {
                bool stretched = !Mathf.Approximately(panelRt.anchorMin.x, panelRt.anchorMax.x) ||
                                 !Mathf.Approximately(panelRt.anchorMin.y, panelRt.anchorMax.y);
                panelRt.sizeDelta += stretched ? new Vector2(-28f, -44f) : new Vector2(28f, 44f);
            }
        }

        Transform parent = confirmRt.parent;

        // Row sits directly above the Spawn button and matches its width.
        GameObject rowGo = new GameObject("Quantity Row", typeof(RectTransform));
        RectTransform row = (RectTransform)rowGo.transform;
        row.SetParent(parent, false);
        row.anchorMin = confirmRt.anchorMin;
        row.anchorMax = confirmRt.anchorMax;
        row.pivot = confirmRt.pivot;
        row.sizeDelta = new Vector2(confirmRt.rect.width, 44f);
        row.anchoredPosition = confirmRt.anchoredPosition + new Vector2(0f, confirmRt.rect.height + 10f);

        Button minus = CloneConfirmButton(row, "Quantity Minus", "\u2212");
        if (minus != null)
        {
            RectTransform rt = minus.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(44f, 44f);
            rt.anchoredPosition = Vector2.zero;
            minus.onClick.AddListener(() => ChangeQuantity(-1));
        }

        Button plus = CloneConfirmButton(row, "Quantity Plus", "+");
        if (plus != null)
        {
            RectTransform rt = plus.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(44f, 44f);
            rt.anchoredPosition = Vector2.zero;
            plus.onClick.AddListener(() => ChangeQuantity(1));
        }

        TextMeshProUGUI source = confirmBtn.GetComponentInChildren<TextMeshProUGUI>(true);
        GameObject labelGo = new GameObject("Quantity Label", typeof(RectTransform));
        RectTransform lrt = (RectTransform)labelGo.transform;
        lrt.SetParent(row, false);
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(50f, 0f);
        lrt.offsetMax = new Vector2(-50f, 0f);

        TextMeshProUGUI label = labelGo.AddComponent<TextMeshProUGUI>();
        if (source != null)
        {
            label.font = source.font;
            label.color = source.color;
        }
        else
        {
            label.color = Color.white;
        }
        label.fontSize = 24f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        _quantityLabel = label;

        RefreshQuantityLabel();
    }

    private Button CloneConfirmButton(Transform parent, string name, string text)
    {
        GameObject go = Instantiate(confirmBtn.gameObject, parent, false);
        go.name = name;
        // The Spawn button is hidden at Start, so its clone starts hidden too.
        go.SetActive(true);

        Button button = go.GetComponent<Button>();
        if (button != null) button.onClick.RemoveAllListeners();

        TextMeshProUGUI label = go.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null)
        {
            label.text = text;
            label.fontSize = 26f;
        }

        return button;
    }

    private void ChangeQuantity(int delta)
    {
        spawnQuantity = Mathf.Clamp(spawnQuantity + delta, 1, Mathf.Max(1, maxSpawnQuantity));
        RefreshQuantityLabel();
    }

    private void RefreshQuantityLabel()
    {
        if (_quantityLabel != null) _quantityLabel.text = "Qty " + spawnQuantity;
    }


    private void ClearContainer(Transform container)
    {
        if (container == componentBtnContainer) _componentButtons.Clear();
        if (container == valueBtnContainer) _valueButtons.Clear();

        foreach (Transform c in container)
            Destroy(c.gameObject);
    }


    private void ResetSelectionState()
    {
        _selectedComponent = null;
        _selectedIndex = -1;
        _hasSelectedCategory = false;
        _selectedCategory = default;
        valuePanel.SetActive(false);
        componentPanel.SetActive(false);
        confirmBtn.gameObject.SetActive(false);
        ClearContainer(componentBtnContainer);
        ClearContainer(valueBtnContainer);
    }

    private void NotifyStateChanged()
    {
        StateChanged?.Invoke();
    }
}
