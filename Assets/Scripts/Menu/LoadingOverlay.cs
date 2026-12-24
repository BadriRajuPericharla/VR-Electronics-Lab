using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Persistent, camera-following loading screen shown while a scene loads asynchronously.
/// Built entirely at runtime so every scene transition gets the same spinner without
/// adding objects to individual scenes.
/// </summary>
public class LoadingOverlay : MonoBehaviour
{
    private const float MinDisplaySeconds = 0.7f;
    private const float CanvasWidth = 1600f;
    private const float CanvasHeight = 900f;
    private const float ViewDistance = 1.35f;

    private static LoadingOverlay s_Instance;
    private static bool s_IsLoading;

    private Canvas _canvas;
    private RectTransform _spinner;
    private TextMeshProUGUI _label;
    private Texture2D _spinnerTexture;
    private Sprite _spinnerSprite;
    private float _spinAngle;

    public static bool IsLoading => s_IsLoading;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_Instance = null;
        s_IsLoading = false;
    }

    public static void LoadScene(string sceneName)
    {
        if (s_IsLoading || string.IsNullOrEmpty(sceneName)) return;
        s_IsLoading = true;

        if (s_Instance == null)
        {
            GameObject host = new GameObject("OpenLab Loading Overlay", typeof(RectTransform));
            host.layer = 5;
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<LoadingOverlay>();
        }

        s_Instance.StartCoroutine(s_Instance.LoadRoutine(sceneName));
    }

    private void Awake()
    {
        BuildOverlay();
        SetVisible(false);
    }

    private void BuildOverlay()
    {
        gameObject.layer = 5;

        RectTransform root = (RectTransform)transform;
        root.anchorMin = new Vector2(0.5f, 0.5f);
        root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
        root.localScale = Vector3.one;

        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.WorldSpace;
        _canvas.overrideSorting = true;
        _canvas.sortingOrder = 30000;
        _canvas.pixelPerfect = false;

        // Full-view dark backdrop.
        GameObject bgGo = new GameObject("Backdrop", typeof(RectTransform));
        bgGo.layer = 5;
        RectTransform bgRt = (RectTransform)bgGo.transform;
        bgRt.SetParent(transform, false);
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        Image bg = bgGo.AddComponent<Image>();
        bg.color = new Color(0.045f, 0.055f, 0.075f, 1f);
        bg.raycastTarget = false;

        // Soft rounded backing card behind the spinner.
        GameObject cardGo = new GameObject("Loading Card", typeof(RectTransform));
        cardGo.layer = 5;
        RectTransform cardRt = (RectTransform)cardGo.transform;
        cardRt.SetParent(transform, false);
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.anchoredPosition = new Vector2(0f, -6f);
        cardRt.sizeDelta = new Vector2(840f, 260f);
        Image card = cardGo.AddComponent<Image>();
        card.color = new Color(0.078f, 0.102f, 0.125f, 1f);
        card.raycastTarget = false;

        // Spinner.
        _spinnerSprite = CreateSpinnerSprite();
        GameObject spinGo = new GameObject("Spinner", typeof(RectTransform));
        spinGo.layer = 5;
        _spinner = (RectTransform)spinGo.transform;
        _spinner.SetParent(cardRt, false);
        _spinner.anchorMin = new Vector2(0.5f, 0.5f);
        _spinner.anchorMax = new Vector2(0.5f, 0.5f);
        _spinner.pivot = new Vector2(0.5f, 0.5f);
        _spinner.anchoredPosition = new Vector2(0f, 28f);
        _spinner.sizeDelta = new Vector2(96f, 96f);
        Image spinnerImage = spinGo.AddComponent<Image>();
        spinnerImage.sprite = _spinnerSprite;
        spinnerImage.color = new Color(0.56f, 0.86f, 1f, 1f);
        spinnerImage.preserveAspect = true;
        spinnerImage.raycastTarget = false;

        // Main loading label.
        GameObject labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.layer = 5;
        RectTransform labelRt = (RectTransform)labelGo.transform;
        labelRt.SetParent(cardRt, false);
        labelRt.anchorMin = new Vector2(0.5f, 0.5f);
        labelRt.anchorMax = new Vector2(0.5f, 0.5f);
        labelRt.pivot = new Vector2(0.5f, 0.5f);
        labelRt.anchoredPosition = new Vector2(0f, -64f);
        labelRt.sizeDelta = new Vector2(780f, 56f);
        _label = labelGo.AddComponent<TextMeshProUGUI>();
        _label.font = TMP_Settings.defaultFontAsset;
        _label.text = "Loading...";
        _label.fontSize = 34f;
        _label.color = new Color(0.94f, 0.96f, 1f, 1f);
        _label.alignment = TextAlignmentOptions.Center;
        _label.fontStyle = FontStyles.Bold;
        _label.enableWordWrapping = false;
        _label.overflowMode = TextOverflowModes.Overflow;
        _label.raycastTarget = false;
    }

    private void SetVisible(bool visible)
    {
        if (_canvas != null) _canvas.enabled = visible;
        if (_spinner != null) _spinner.gameObject.SetActive(visible);
    }

    private void Update()
    {
        if (_canvas == null || !_canvas.enabled) return;
        FollowCamera();
        _spinAngle = Mathf.Repeat(_spinAngle - 260f * Time.unscaledDeltaTime, 360f);
        if (_spinner != null) _spinner.localRotation = Quaternion.Euler(0f, 0f, _spinAngle);
    }

    private void FollowCamera()
    {
        Camera target = Camera.main;
        if (target == null || !target.isActiveAndEnabled)
        {
            target = null;
            foreach (Camera candidate in Camera.allCameras)
            {
                if (candidate == null || !candidate.isActiveAndEnabled) continue;
                if (target == null || candidate.depth > target.depth) target = candidate;
            }
        }
        if (target == null) return;

        Transform ct = target.transform;
        transform.SetPositionAndRotation(ct.position + ct.forward * ViewDistance, ct.rotation);

        float visibleHeight = 2f * ViewDistance * Mathf.Tan(target.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float visibleWidth = visibleHeight * Mathf.Max(target.aspect, 0.1f);
        float scale = Mathf.Max(visibleHeight / CanvasHeight, visibleWidth / CanvasWidth) * 1.08f;
        transform.localScale = new Vector3(scale, scale, scale);

        _canvas.worldCamera = target;
    }

    private IEnumerator LoadRoutine(string sceneName)
    {
        SetVisible(true);
        if (_label != null)
            _label.text = "Loading " + SceneDisplayName(sceneName) + "...";
        _spinAngle = 0f;
        FollowCamera();

        // Give the overlay one frame to render before the heavy synchronous part of loading starts.
        yield return null;

        float startTime = Time.unscaledTime;
        AsyncOperation operation = null;
        try
        {
            operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[LoadingOverlay] Failed to load scene '{sceneName}': {e}");
        }

        if (operation != null)
        {
            while (!operation.isDone) yield return null;
        }
        else
        {
            yield return null;
        }

        while (Time.unscaledTime - startTime < MinDisplaySeconds) yield return null;

        // One settle frame so the new scene's camera and UI are drawn before the overlay lifts.
        yield return null;
        FollowCamera();
        yield return null;

        SetVisible(false);
        s_IsLoading = false;
    }

    private static string SceneDisplayName(string sceneName)
    {
        switch (sceneName)
        {
            case SceneNavigator.MainMenuScene: return "Main Menu";
            case SceneNavigator.LevelSelectScene: return "Guided Experiments";
            case SceneNavigator.SandboxScene: return "Sandbox Lab";
            case SceneNavigator.Level01Scene: return "LED Experiment";
            default: return sceneName;
        }
    }

    private static Sprite CreateSpinnerSprite()
    {
        const int size = 128;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "Loading Spinner";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = ((x + 0.5f) / size) * 2f - 1f;
                float ny = ((y + 0.5f) / size) * 2f - 1f;
                float radius = Mathf.Sqrt(nx * nx + ny * ny);

                float inner = 0.58f;
                float outer = 0.92f;
                float edge = Mathf.Clamp01(Mathf.Min((radius - inner) / 0.06f, (outer - radius) / 0.06f));

                float angle = Mathf.Atan2(ny, nx);
                float t = Mathf.Repeat((angle + Mathf.PI * 0.5f) / (Mathf.PI * 2f), 1f);
                float brightness = Mathf.Lerp(0.10f, 1f, Mathf.Pow(t, 2.2f));

                byte alpha = (byte)Mathf.RoundToInt(edge * brightness * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
