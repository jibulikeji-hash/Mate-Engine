using UnityEngine;
using UnityEngine.UI;

public class XiaozhiMainPanel : MonoBehaviour
{
    const float PanelWidth = 520f;
    const float PanelHeight = 270f;

    Canvas canvas;
    Toggle enabledToggle;
    InputField urlField;
    InputField tokenField;
    InputField deviceField;
    InputField clientField;
    bool fieldsReady;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var host = new GameObject(nameof(XiaozhiMainPanel));
        DontDestroyOnLoad(host);
        host.AddComponent<XiaozhiMainPanel>();
    }

    void Awake()
    {
        var canvasGo = new GameObject("XiaozhiBesideAvatar");
        DontDestroyOnLoad(canvasGo);
        canvasGo.layer = 0;
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 50;
        var canvasRect = canvas.GetComponent<RectTransform>();
        canvasRect.pivot = new Vector2(0.5f, 0.5f);
        canvasRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        canvasRect.localScale = Vector3.one * 0.002f;
        canvasGo.AddComponent<GraphicRaycaster>();

        var font = LoadChineseFont();
        var panel = CreateRect("Panel", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var panelRect = panel.GetComponent<RectTransform>();
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        var backdrop = panel.AddComponent<Image>();
        backdrop.color = new Color(0.08f, 0.09f, 0.12f, 1f);
        backdrop.raycastTarget = true;

        var title = AddText(panel.transform, font, 18, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(12f, -8f), new Vector2(496f, 24f));
        title.text = "小智";

        enabledToggle = CreateToggle(panel.transform, font, "用小智回答聊天", -36f);
        enabledToggle.onValueChanged.AddListener(OnToggled);

        urlField = CreateField(panel.transform, font, "语音地址", "ws:// 或 wss://", -70f);
        tokenField = CreateField(panel.transform, font, "访问令牌", "没有就留空", -106f);
        deviceField = CreateField(panel.transform, font, "设备号", "", -142f);
        clientField = CreateField(panel.transform, font, "客户端号", "", -178f);
        urlField.onEndEdit.AddListener(_ => SaveFields());
        tokenField.onEndEdit.AddListener(_ => SaveFields());
        deviceField.onEndEdit.AddListener(_ => SaveFields());
        clientField.onEndEdit.AddListener(_ => SaveFields());

        var test = CreateButton(panel.transform, font, "测试连接", -214f);
        test.onClick.AddListener(() =>
        {
            SaveFields();
            if (XiaozhiClient.Instance != null) XiaozhiClient.Instance.BeginHelloTest();
        });
    }

    void Update()
    {
        PlaceBesideAvatar();
        if (!fieldsReady)
            fieldsReady = LoadFields();
        else
            PullIfIdle();
    }

    void PlaceBesideAvatar()
    {
        var cam = FindSceneCamera();
        if (cam == null || canvas == null) return;
        if (canvas.renderMode != RenderMode.WorldSpace)
            canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;

        var rect = canvas.GetComponent<RectTransform>();
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(PanelWidth, PanelHeight);

        Vector3 right = cam.transform.right;
        Vector3 up = cam.transform.up;
        Vector3 forward = cam.transform.forward;
        float halfH = cam.orthographic
            ? cam.orthographicSize
            : Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 2.5f;
        float halfW = halfH * Mathf.Max(0.3f, cam.aspect);
        const float margin = 0.04f;

        float ax;
        float ay;
        float depth;
        float bodyHalfX;
        float bodyHalfY;
        if (TryAvatarBounds(out Bounds body))
        {
            Vector3 rel = body.center - cam.transform.position;
            ax = Vector3.Dot(rel, right);
            ay = Vector3.Dot(rel, up);
            depth = Mathf.Clamp(Vector3.Dot(rel, forward) - 0.12f, cam.nearClipPlane + 0.25f, cam.farClipPlane - 0.4f);
            bodyHalfX = Mathf.Max(0.05f, ExtentAlong(body, right));
            bodyHalfY = Mathf.Max(0.2f, ExtentAlong(body, up));
        }
        else
        {
            ax = 0f;
            ay = 0f;
            depth = Mathf.Clamp(2.2f, cam.nearClipPlane + 0.25f, cam.farClipPlane - 0.4f);
            bodyHalfX = 0.25f;
            bodyHalfY = 0.7f;
        }

        float roomLeft = (ax - bodyHalfX - margin) - (-halfW + margin);
        float targetH = Mathf.Clamp(bodyHalfY * 1.35f, 0.42f, halfH * 1.65f);
        float targetW = targetH * (PanelWidth / PanelHeight);
        float maxH = halfH * 2f - margin * 2f;
        float maxW = halfW * 2f - margin * 2f;
        if (targetH > maxH)
        {
            targetH = maxH;
            targetW = targetH * (PanelWidth / PanelHeight);
        }
        if (roomLeft > 0.28f && targetW > roomLeft)
        {
            targetW = roomLeft;
            targetH = targetW * (PanelHeight / PanelWidth);
        }
        if (targetW > maxW)
        {
            targetW = maxW;
            targetH = targetW * (PanelHeight / PanelWidth);
        }

        float cx = roomLeft >= targetW
            ? ax - bodyHalfX - margin - targetW * 0.5f
            : -halfW + margin + targetW * 0.5f;
        float cy = ay;
        cx = Mathf.Clamp(cx, -halfW + margin + targetW * 0.5f, halfW - margin - targetW * 0.5f);
        cy = Mathf.Clamp(cy, -halfH + margin + targetH * 0.5f, halfH - margin - targetH * 0.5f);

        float scale = targetW / PanelWidth;
        Vector3 world = cam.transform.position + right * cx + up * cy + forward * depth;
        Quaternion rot = Quaternion.LookRotation(-forward, up);
        if ((canvas.transform.position - world).sqrMagnitude < 0.0000001f
            && Quaternion.Angle(canvas.transform.rotation, rot) < 0.05f
            && Mathf.Abs(canvas.transform.localScale.x - scale) < 0.000001f)
            return;

        canvas.transform.SetPositionAndRotation(world, rot);
        canvas.transform.localScale = new Vector3(scale, scale, scale);
    }

    static Camera FindSceneCamera()
    {
        var windows = Object.FindObjectsByType<Kirurobo.UniWindowController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < windows.Length; i++)
        {
            var cam = windows[i].currentCamera;
            if (cam != null && cam.isActiveAndEnabled) return cam;
        }

        var cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            if (cameras[i] != null && cameras[i].isActiveAndEnabled && cameras[i].name == "Main Camera")
                return cameras[i];
        }
        return cameras.Length > 0 ? cameras[0] : null;
    }

    static bool TryAvatarBounds(out Bounds bounds)
    {
        bounds = default;
        var model = GameObject.Find("Model");
        if (model == null) return false;
        var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        bool any = false;
        for (int i = 0; i < skins.Length; i++)
        {
            var skin = skins[i];
            if (skin == null || !skin.enabled || !skin.gameObject.activeInHierarchy) continue;
            if (skin.bounds.size.sqrMagnitude < 0.01f) continue;
            if (!any)
            {
                bounds = skin.bounds;
                any = true;
            }
            else bounds.Encapsulate(skin.bounds);
        }
        return any && bounds.size.y > 0.2f;
    }

    static float ExtentAlong(Bounds bounds, Vector3 axis)
    {
        axis.Normalize();
        Vector3 extents = bounds.extents;
        return Mathf.Abs(axis.x) * extents.x + Mathf.Abs(axis.y) * extents.y + Mathf.Abs(axis.z) * extents.z;
    }

    bool LoadFields()
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null) return false;
        XiaozhiClient.EnsureIds(data);
        if (enabledToggle != null) enabledToggle.SetIsOnWithoutNotify(data.enableXiaozhi);
        SetIfIdle(urlField, data.xiaozhiServerUrl);
        SetIfIdle(tokenField, data.xiaozhiToken);
        SetIfIdle(deviceField, data.xiaozhiDeviceId);
        SetIfIdle(clientField, data.xiaozhiClientId);
        return true;
    }

    void PullIfIdle()
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null) return;
        if (enabledToggle != null && !enabledToggle.isActiveAndEnabled) return;
        if (enabledToggle != null) enabledToggle.SetIsOnWithoutNotify(data.enableXiaozhi);
        SetIfIdle(urlField, data.xiaozhiServerUrl);
        SetIfIdle(tokenField, data.xiaozhiToken);
        SetIfIdle(deviceField, data.xiaozhiDeviceId);
        SetIfIdle(clientField, data.xiaozhiClientId);
    }

    static void SetIfIdle(InputField field, string value)
    {
        if (field == null || field.isFocused) return;
        string next = value ?? "";
        if (field.text != next) field.SetTextWithoutNotify(next);
    }

    void OnToggled(bool on)
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null) return;
        data.enableXiaozhi = on;
        SaveLoadHandler.Instance.SaveToDisk();
    }

    void SaveFields()
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null) return;
        data.xiaozhiServerUrl = urlField != null ? urlField.text.Trim() : "";
        data.xiaozhiToken = tokenField != null ? tokenField.text.Trim() : "";
        data.xiaozhiDeviceId = deviceField != null ? deviceField.text.Trim() : "";
        data.xiaozhiClientId = clientField != null ? clientField.text.Trim() : "";
        data.enableXiaozhi = enabledToggle != null && enabledToggle.isOn;
        XiaozhiClient.EnsureIds(data);
        SaveLoadHandler.Instance.SaveToDisk();
        SetIfIdle(deviceField, data.xiaozhiDeviceId);
        SetIfIdle(clientField, data.xiaozhiClientId);
    }

    static Font LoadChineseFont()
    {
        try
        {
            var font = Font.CreateDynamicFontFromOSFont(new[]
            {
                "Microsoft YaHei UI",
                "Microsoft YaHei",
                "SimHei",
                "WenQuanYi Micro Hei",
                "文泉驿微米黑",
                "Droid Sans Fallback",
                "Noto Sans CJK SC",
                "Noto Sans SC"
            }, 18);
            if (font != null) return font;
        }
        catch (System.Exception)
        {
        }
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    static Text AddText(Transform parent, Font font, int size, FontStyle style, TextAnchor anchor, Vector2 pos, Vector2 area)
    {
        var go = CreateRect("Text", parent, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, area);
        var text = go.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = Color.white;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    static Toggle CreateToggle(Transform parent, Font font, string label, float y)
    {
        var go = CreateRect(label, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, y), new Vector2(496f, 26f));
        var toggle = go.AddComponent<Toggle>();
        var box = CreateRect("Box", go.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(18f, 18f));
        var boxRect = box.GetComponent<RectTransform>();
        boxRect.pivot = new Vector2(0f, 0.5f);
        box.AddComponent<Image>().color = new Color(0.75f, 0.78f, 0.84f, 1f);
        var mark = CreateRect("Mark", box.transform, new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.8f), Vector2.zero, Vector2.zero);
        var markRect = mark.GetComponent<RectTransform>();
        markRect.offsetMin = Vector2.zero;
        markRect.offsetMax = Vector2.zero;
        mark.AddComponent<Image>().color = new Color(0.16f, 0.45f, 0.78f, 1f);
        toggle.targetGraphic = box.GetComponent<Image>();
        toggle.graphic = mark.GetComponent<Image>();
        var text = AddText(go.transform, font, 15, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(26f, 0f), new Vector2(460f, 26f));
        text.text = label;
        text.rectTransform.pivot = new Vector2(0f, 0.5f);
        text.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        text.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        return toggle;
    }

    static InputField CreateField(Transform parent, Font font, string label, string placeholder, float y)
    {
        var caption = AddText(parent, font, 15, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(12f, y), new Vector2(96f, 28f));
        caption.text = label;
        var go = CreateRect(label, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(112f, y), new Vector2(396f, 28f));
        go.AddComponent<Image>().color = new Color(0.95f, 0.96f, 0.98f, 1f);
        var textGo = CreateRect("Text", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var textRect = textGo.GetComponent<RectTransform>();
        textRect.offsetMin = new Vector2(8f, 2f);
        textRect.offsetMax = new Vector2(-8f, -2f);
        var text = textGo.AddComponent<Text>();
        text.font = font;
        text.fontSize = 15;
        text.color = new Color(0.1f, 0.12f, 0.16f, 1f);
        text.supportRichText = false;
        text.alignment = TextAnchor.MiddleLeft;
        text.raycastTarget = false;
        var phGo = CreateRect("Placeholder", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var phRect = phGo.GetComponent<RectTransform>();
        phRect.offsetMin = new Vector2(8f, 2f);
        phRect.offsetMax = new Vector2(-8f, -2f);
        var ph = phGo.AddComponent<Text>();
        ph.font = font;
        ph.fontSize = 14;
        ph.fontStyle = FontStyle.Italic;
        ph.color = new Color(0.35f, 0.38f, 0.44f, 0.8f);
        ph.alignment = TextAnchor.MiddleLeft;
        ph.raycastTarget = false;
        ph.text = placeholder;
        var field = go.AddComponent<InputField>();
        field.textComponent = text;
        field.placeholder = ph;
        field.lineType = InputField.LineType.SingleLine;
        return field;
    }

    static Button CreateButton(Transform parent, Font font, string label, float y)
    {
        var go = CreateRect(label, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, y), new Vector2(160f, 32f));
        go.AddComponent<Image>().color = new Color(0.22f, 0.45f, 0.72f, 1f);
        var text = AddText(go.transform, font, 15, FontStyle.Normal, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(160f, 32f));
        text.text = label;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        return go.AddComponent<Button>();
    }

    static GameObject CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;
        return go;
    }
}
