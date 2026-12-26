using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Shared UI construction helpers for the OpenLab world-space menus.
/// Visual language mirrors the existing Shop UI: dark slate rounded panels,
/// light-blue selection accents, bold white TMP headings and soft pill labels.
/// </summary>
public static partial class OpenLabSceneBuilder
{
    private const int UiLayer = 5;
    private const string FontAssetPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

    // Palette
    private static readonly Color ColWhite = new Color(0.95f, 0.975f, 1f, 1f);
    private static readonly Color ColSoft = new Color(0.79f, 0.86f, 0.94f, 1f);
    private static readonly Color ColMuted = new Color(0.59f, 0.68f, 0.78f, 1f);
    private static readonly Color ColFaint = new Color(0.43f, 0.52f, 0.62f, 1f);
    private static readonly Color ColCyan = new Color(0.52f, 0.87f, 1f, 1f);
    private static readonly Color ColCyanSoft = new Color(0.69f, 0.90f, 1f, 1f);
    private static readonly Color ColBlue = new Color(0.46f, 0.70f, 1f, 1f);
    private static readonly Color ColAmber = new Color(1f, 0.76f, 0.42f, 1f);
    private static readonly Color ColAmberSoft = new Color(1f, 0.86f, 0.66f, 1f);
    private static readonly Color ColGreen = new Color(0.48f, 0.92f, 0.75f, 1f);
    private static readonly Color ColRed = new Color(1f, 0.52f, 0.47f, 1f);
    private static readonly Color ColDim = new Color(0.36f, 0.42f, 0.50f, 1f);
    private static readonly Color ColBackdrop = new Color(0.035f, 0.045f, 0.065f, 0.88f);

    private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>();
    private static TMP_FontAsset _font;
    private static Sprite _solidSprite;

    private static readonly Dictionary<string, int> SpriteBorders = new Dictionary<string, int>
    {
        { "ui_panel", 44 }, { "ui_overlay", 44 }, { "ui_panel_inset", 28 },
        { "ui_card_sandbox", 46 }, { "ui_card_guided", 46 },
        { "ui_btn_ghost", 26 }, { "ui_btn_primary", 26 },
        { "level_card_unlocked", 42 }, { "level_card_locked", 42 },
        { "pill_cyan", 28 }, { "pill_amber", 28 }, { "pill_dark", 28 },
        { "pill_cyan_outline", 28 }, { "pill_amber_outline", 28 },
        { "toast_bg", 28 }, { "hub_pill", 28 },
        { "flat_panel", 20 }, { "flat_button", 12 }, { "flat_tile", 16 }, { "flat_tile_active", 16 }
    };

    private static readonly string[] IconSprites =
    {
        "icon_sandbox", "icon_guided", "icon_info", "icon_about", "icon_exit", "icon_lock", "icon_play",
        "icon_back", "icon_arrow_right", "icon_home", "icon_check", "icon_close", "icon_led", "icon_bolt",
        "icon_disc_cyan", "icon_disc_amber", "openlab_logo", "solid", "glow_soft"
    };

    // ------------------------------------------------------------------ sprite / font / clip loading

    private static void PrepareSprites()
    {
        Log("Preparing menu sprites");
        Directory.CreateDirectory(MenuArtDir);
        AssetDatabase.Refresh();

        foreach (string file in Directory.GetFiles(MenuArtDir, "*.png"))
        {
            string assetPath = file.Replace('\\', '/');
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) continue;

            string key = Path.GetFileNameWithoutExtension(file);
            int border = SpriteBorders.TryGetValue(key, out int b) ? b : 0;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureType = TextureImporterType.Sprite;
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spriteBorder = new Vector4(border, border, border, border);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;
            settings.spritePixelsPerUnit = 100f;
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.alphaIsTransparency = true;
            settings.mipmapEnabled = true;
            settings.filterMode = FilterMode.Trilinear;
            settings.wrapMode = TextureWrapMode.Clamp;

            importer.SetTextureSettings(settings);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.mipmapFilter = TextureImporterMipFilter.BoxFilter;
            importer.SaveAndReimport();
        }

        AssetDatabase.Refresh();
        SpriteCache.Clear();

        _font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (_font == null) throw new System.InvalidOperationException("TMP font not found at " + FontAssetPath);

        _solidSprite = LoadSprite("solid");
    }

    private static Sprite LoadSprite(string key)
    {
        if (SpriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(MenuArtDir + "/" + key + ".png");
        if (sprite == null)
        {
            Debug.LogWarning($"[OpenLabBuilder] Menu sprite '{key}' is missing.");
            return _solidSprite;
        }
        SpriteCache[key] = sprite;
        return sprite;
    }

    private static AudioClip LoadClip(string assetPath)
    {
        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
        if (clip == null) Debug.LogWarning("[OpenLabBuilder] Audio clip not found: " + assetPath);
        return clip;
    }

    private static AudioSource AddUiAudio(GameObject host)
    {
        AudioSource source = host.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f; // 2D UI feedback
        source.volume = 0.9f;
        source.priority = 64;
        source.dopplerLevel = 0f;
        return source;
    }

    // ------------------------------------------------------------------ core UI primitives

    private static RectTransform NewRect(string name, Transform parent, float x, float y, float w, float h)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = UiLayer;
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
        return rt;
    }

    private static Image NewImage(string name, Transform parent, float x, float y, float w, float h, string spriteKey, Color color, bool sliced = true, bool raycast = false)
    {
        RectTransform rt = NewRect(name, parent, x, y, w, h);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = LoadSprite(spriteKey);
        img.color = color;
        img.type = (sliced && SpriteBorders.ContainsKey(spriteKey)) ? Image.Type.Sliced : Image.Type.Simple;
        img.preserveAspect = false;
        img.raycastTarget = raycast;
        return img;
    }

    private static Image NewImageSprite(string name, Transform parent, float x, float y, float w, float h, string spriteKey, Color color, bool raycast = false)
        => NewImage(name, parent, x, y, w, h, spriteKey, color, false, raycast);

    private static TextMeshProUGUI NewText(string name, Transform parent, float x, float y, float w, float h, string text, float size, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.TopLeft, FontStyles style = FontStyles.Normal, bool wrap = true, float lineSpacing = 0f, float charSpacing = 0f)
    {
        RectTransform rt = NewRect(name, parent, x, y, w, h);
        TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.font = _font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = align;
        tmp.fontStyle = style;
        tmp.enableWordWrapping = wrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        tmp.lineSpacing = lineSpacing;
        tmp.characterSpacing = charSpacing;
        tmp.richText = true;
        tmp.margin = Vector4.zero;
        tmp.enableAutoSizing = false;
        return tmp;
    }

    private static Button NewButton(string name, Transform parent, float x, float y, float w, float h, string spriteKey, Color tint)
    {
        RectTransform rt = NewRect(name, parent, x, y, w, h);
        Image bg = rt.gameObject.AddComponent<Image>();
        bg.sprite = LoadSprite(spriteKey);
        bg.color = tint;
        bg.type = SpriteBorders.ContainsKey(spriteKey) ? Image.Type.Sliced : Image.Type.Simple;
        bg.raycastTarget = true;

        Button btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        btn.interactable = true;

        ColorBlock cb = btn.colors;
        cb.normalColor = new Color(0.84f, 0.84f, 0.84f, 1f);
        cb.highlightedColor = new Color(1f, 1f, 1f, 1f);
        cb.pressedColor = new Color(0.66f, 0.74f, 0.82f, 1f);
        cb.selectedColor = new Color(0.93f, 0.96f, 1f, 1f);
        cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.65f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.06f;
        btn.colors = cb;

        Navigation nav = btn.navigation;
        nav.mode = Navigation.Mode.None;
        btn.navigation = nav;
        return btn;
    }

    // Rounded icon tile with a white line icon centred on top.
    private static Image AddIconDisc(Transform parent, float x, float y, float discSize, string discKey, string iconKey, float iconSize, Color? iconTint = null)
    {
        Image disc = NewImage("Icon Disc", parent, x, y, discSize, discSize, discKey, Color.white, false);
        float offset = (discSize - iconSize) * 0.5f;
        NewImageSprite("Icon", disc.transform, offset, -offset, iconSize, iconSize, iconKey, iconTint ?? Color.white, false);
        return disc;
    }

    private static void AddDivider(Transform parent, float x, float y, float w, float thickness, Color color)
    {
        Image line = NewImage("Divider", parent, x, y, w, thickness, "solid", color, false);
        line.type = Image.Type.Simple;
    }

    private static Canvas AddWorldCanvas(Scene scene, string name, Camera cam, float widthPx, float heightPx, float scale, Vector3 worldPos, Quaternion worldRot, int sortingOrder)
    {
        // Root RectTransforms cannot be freely positioned in 3D: their x/y localPosition is
        // derived from anchoredPosition against a zero-size root anchor rect. Parent the canvas
        // under an ordinary anchor transform so world placement is stable and serializes cleanly.
        GameObject anchorGo = new GameObject(name + " Anchor");
        if (anchorGo.scene != scene) SceneManager.MoveGameObjectToScene(anchorGo, scene);
        anchorGo.transform.SetPositionAndRotation(worldPos, worldRot);

        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = UiLayer;
        go.transform.SetParent(anchorGo.transform, false);

        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(widthPx, heightPx);
        rt.anchoredPosition = Vector2.zero;
        rt.localPosition = Vector3.zero;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one * scale;

        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;
        canvas.sortingOrder = sortingOrder;
        canvas.pixelPerfect = false;
        canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;

        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;
        scaler.dynamicPixelsPerUnit = 1f;
        scaler.referencePixelsPerUnit = 100f;

        go.AddComponent<GraphicRaycaster>();
        go.AddComponent<TrackedDeviceGraphicRaycaster>();
        return canvas;
    }

    // Makes a fixed world-space canvas anchor face the player at runtime.
    // Position never changes: only yaw turns toward the player (plus an optional fixed pitch tilt)
    // so the panel stays put, upright and readable regardless of where the player walks.
    private static WorldBillboard AddWorldBillboard(Canvas canvas, Camera cam, float tiltDegrees = 0f)
    {
        if (canvas == null) return null;
        Transform anchor = canvas.transform.parent != null ? canvas.transform.parent : canvas.transform;
        WorldBillboard billboard = anchor.GetComponent<WorldBillboard>();
        if (billboard == null) billboard = anchor.gameObject.AddComponent<WorldBillboard>();

        SetRef(billboard, "playerHead", cam != null ? cam.transform : null);
        SetProp(billboard, "tiltDegrees", tiltDegrees);
        return billboard;
    }

    // Lets a text box shrink its font a little when a long instruction needs more room,
    // so precise step-by-step wording never spills outside its panel.
    private static void EnableAutoSize(TextMeshProUGUI tmp, float minSize, float maxSize)
    {
        if (tmp == null) return;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = minSize;
        tmp.fontSizeMax = maxSize;
        tmp.fontSize = maxSize;
    }

    // Stretches a label across the full width of its parent and vertically centres it.
    private static void StretchCenter(TextMeshProUGUI tmp, float height)
    {
        RectTransform rt = tmp.rectTransform;
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, height);
    }

    // Small helper so button contents stay vertically centred inside custom rects.
    private static void AddPill(Transform parent, float x, float y, float w, float h, string spriteKey, string text, Color textColor, float fontSize)
    {
        Image pill = NewImage("Pill - " + text, parent, x, y, w, h, spriteKey, Color.white, true);
        TextMeshProUGUI tmp = NewText("Label", pill.transform, 0f, 0f, w, h, text, fontSize, textColor, TextAlignmentOptions.Center, FontStyles.Bold, false);
        tmp.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        tmp.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        tmp.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        tmp.rectTransform.anchoredPosition = Vector2.zero;
        tmp.rectTransform.sizeDelta = new Vector2(0f, h);
    }
}
