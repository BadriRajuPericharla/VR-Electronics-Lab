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
        {
            PositionPanelInfrontOfThePlayer();
            ResetSelectionState();
        }

        NotifyStateChanged();
    }

    private void PositionPanelInfrontOfThePlayer()
    {
        if (playerHead == null || shopPanel == null) return;

        // The shop panel carries UIFollowPlayer, which keeps it in front of the player
        // for as long as it stays open. Snap immediately when toggled so there is no drift frame.
        if (shopPanel.TryGetComponent(out UIFollowPlayer follow))
        {
            follow.SnapToPlayer();
            return;
        }

        Vector3 flatForward = playerHead.forward;
        flatForward.y = 0f;
        flatForward.Normalize();

        shopPanel.transform.position = playerHead.position + flatForward * 1.0f;
        shopPanel.transform.rotation = Quaternion.LookRotation(flatForward);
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

        AudioManager.instance?.PlayComponentSpawnSound();
        shopSpawner.SpawnInFrontOfCam(_selectedComponent.prefab, value, _selectedIndex);
        ToggleShop();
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
