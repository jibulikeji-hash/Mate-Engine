using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class XiaozhiSettingsPanel : MonoBehaviour
{
    static readonly string[] HiddenSections = { "= FOOD SYSTEM", "= MINECRAFT", "= STEAM DLC" };

    InputField urlField;
    InputField tokenField;
    InputField deviceField;
    InputField clientField;
    Toggle enabledToggle;
    bool placed;
    float nextHide;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var host = new GameObject(nameof(XiaozhiSettingsPanel));
        DontDestroyOnLoad(host);
        host.AddComponent<XiaozhiSettingsPanel>();
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        placed = false;
        urlField = null;
    }

    void Update()
    {
        if (Time.unscaledTime >= nextHide)
        {
            nextHide = Time.unscaledTime + 0.5f;
            HideReplacedBlock();
        }
        if (!placed)
            placed = TryPlace();
    }

    void HideReplacedBlock()
    {
        var transforms = Resources.FindObjectsOfTypeAll<Transform>();
        for (int i = 0; i < transforms.Length; i++)
        {
            var t = transforms[i];
            if (!IsScene(t.gameObject)) continue;
            string name = t.name;
            for (int s = 0; s < HiddenSections.Length; s++)
            {
                if (name == HiddenSections[s] && t.gameObject.activeSelf)
                    t.gameObject.SetActive(false);
            }
            if (name == "FooterToggles" && IsSettingsFooter(t) && t.gameObject.activeSelf)
                t.gameObject.SetActive(false);
        }
    }

    bool TryPlace()
    {
        RectTransform debug = null;
        var rects = Resources.FindObjectsOfTypeAll<RectTransform>();
        for (int i = 0; i < rects.Length; i++)
        {
            var t = rects[i];
            if (!IsScene(t.gameObject) || t.name != "= DEBUG") continue;
            debug = t;
            break;
        }
        if (debug == null) return false;
        if (debug.Find("XiaozhiConfigPanel") != null) return true;

        float bottom = -debug.sizeDelta.y * debug.pivot.y;
        float left = 0f;
        float right = debug.sizeDelta.x;
        bool spanned = false;
        for (int i = 0; i < debug.childCount; i++)
        {
            var child = debug.GetChild(i) as RectTransform;
            if (child == null || child.name == "XiaozhiConfigPanel") continue;
            float childH = child.sizeDelta.y;
            float childW = child.sizeDelta.x;
            float childBottom = child.anchoredPosition.y - childH * child.pivot.y;
            if (childBottom < bottom) bottom = childBottom;
            float childLeft = child.anchoredPosition.x - childW * child.pivot.x;
            float childRight = childLeft + childW;
            if (!spanned)
            {
                left = childLeft;
                right = childRight;
                spanned = true;
            }
            else
            {
                if (childLeft < left) left = childLeft;
                if (childRight > right) right = childRight;
            }
        }

        const float height = 248f;
        float width = Mathf.Max(360f, right - left);
        float centerX = spanned ? (left + right) * 0.5f : 0f;

        var font = LoadChineseFont();
        var panel = new GameObject("XiaozhiConfigPanel", typeof(RectTransform));
        panel.transform.SetParent(debug, false);
        var rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(centerX, bottom - 10f - height * 0.5f);

        var layoutGo = new GameObject("Layout", typeof(RectTransform));
        layoutGo.transform.SetParent(panel.transform, false);
        var layoutRect = layoutGo.GetComponent<RectTransform>();
        layoutRect.anchorMin = Vector2.zero;
        layoutRect.anchorMax = Vector2.one;
        layoutRect.offsetMin = new Vector2(4f, 4f);
        layoutRect.offsetMax = new Vector2(-4f, -4f);
        var layout = layoutGo.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;

        enabledToggle = CreateToggle(layoutGo.transform, font, "用小智回答聊天");
        enabledToggle.onValueChanged.AddListener(OnToggled);
        urlField = CreateLabeledField(layoutGo.transform, font, "语音地址", "ws:// 或 wss://");
        tokenField = CreateLabeledField(layoutGo.transform, font, "访问令牌", "没有就留空");
        deviceField = CreateLabeledField(layoutGo.transform, font, "设备号", "");
        clientField = CreateLabeledField(layoutGo.transform, font, "客户端号", "");
        urlField.onEndEdit.AddListener(_ => SaveFields());
        tokenField.onEndEdit.AddListener(_ => SaveFields());
        deviceField.onEndEdit.AddListener(_ => SaveFields());
        clientField.onEndEdit.AddListener(_ => SaveFields());

        var test = CreateButton(layoutGo.transform, font, "测试连接");
        var testElement = test.GetComponent<LayoutElement>();
        if (testElement != null) testElement.preferredWidth = 160f;
        test.onClick.AddListener(() =>
        {
            SaveFields();
            if (XiaozhiClient.Instance != null) XiaozhiClient.Instance.BeginHelloTest();
        });

        LoadFields();
        return true;
    }

    void LoadFields()
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null) return;
        XiaozhiClient.EnsureIds(data);
        if (enabledToggle != null) enabledToggle.SetIsOnWithoutNotify(data.enableXiaozhi);
        if (urlField != null) urlField.SetTextWithoutNotify(data.xiaozhiServerUrl ?? "");
        if (tokenField != null) tokenField.SetTextWithoutNotify(data.xiaozhiToken ?? "");
        if (deviceField != null) deviceField.SetTextWithoutNotify(data.xiaozhiDeviceId ?? "");
        if (clientField != null) clientField.SetTextWithoutNotify(data.xiaozhiClientId ?? "");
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
        if (deviceField != null && !deviceField.isFocused) deviceField.SetTextWithoutNotify(data.xiaozhiDeviceId ?? "");
        if (clientField != null && !clientField.isFocused) clientField.SetTextWithoutNotify(data.xiaozhiClientId ?? "");
    }

    static bool IsSettingsFooter(Transform footer)
    {
        var outer = footer.parent;
        return outer != null && outer.name == "OuterMenu" && outer.parent != null && outer.parent.name == "SettingsMenuCanvas";
    }

    static bool IsScene(GameObject go)
    {
        return go != null && go.scene.IsValid() && go.scene.isLoaded;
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
                "Noto Sans CJK SC"
            }, 16);
            if (font != null) return font;
        }
        catch (System.Exception)
        {
        }
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    static Text AddLabel(Transform parent, Font font, string value)
    {
        var go = new GameObject(value, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var element = go.AddComponent<LayoutElement>();
        element.minHeight = 24f;
        element.preferredHeight = 28f;
        var text = go.AddComponent<Text>();
        text.font = font;
        text.fontSize = 16;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft;
        text.text = value;
        text.raycastTarget = false;
        return text;
    }

    static Toggle CreateToggle(Transform parent, Font font, string label)
    {
        var go = new GameObject(label, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var element = go.AddComponent<LayoutElement>();
        element.minHeight = 28f;
        element.preferredHeight = 28f;
        var toggle = go.AddComponent<Toggle>();
        var box = new GameObject("Box", typeof(RectTransform));
        box.transform.SetParent(go.transform, false);
        var boxRect = box.GetComponent<RectTransform>();
        boxRect.anchorMin = new Vector2(0f, 0.5f);
        boxRect.anchorMax = new Vector2(0f, 0.5f);
        boxRect.pivot = new Vector2(0f, 0.5f);
        boxRect.anchoredPosition = new Vector2(0f, 0f);
        boxRect.sizeDelta = new Vector2(18f, 18f);
        box.AddComponent<Image>().color = new Color(0.75f, 0.78f, 0.84f, 1f);
        var mark = new GameObject("Mark", typeof(RectTransform));
        mark.transform.SetParent(box.transform, false);
        var markRect = mark.GetComponent<RectTransform>();
        markRect.anchorMin = new Vector2(0.2f, 0.2f);
        markRect.anchorMax = new Vector2(0.8f, 0.8f);
        markRect.offsetMin = Vector2.zero;
        markRect.offsetMax = Vector2.zero;
        mark.AddComponent<Image>().color = new Color(0.16f, 0.45f, 0.78f, 1f);
        toggle.targetGraphic = box.GetComponent<Image>();
        toggle.graphic = mark.GetComponent<Image>();
        var text = AddLabel(go.transform, font, label);
        var textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(26f, 0f);
        textRect.offsetMax = Vector2.zero;
        var textElement = text.GetComponent<LayoutElement>();
        if (textElement != null) Object.Destroy(textElement);
        return toggle;
    }

    static InputField CreateLabeledField(Transform parent, Font font, string label, string placeholder)
    {
        var row = new GameObject(label, typeof(RectTransform));
        row.transform.SetParent(parent, false);
        var element = row.AddComponent<LayoutElement>();
        element.minHeight = 32f;
        element.preferredHeight = 32f;
        var caption = AddLabel(row.transform, font, label);
        var captionRect = caption.rectTransform;
        captionRect.anchorMin = new Vector2(0f, 0f);
        captionRect.anchorMax = new Vector2(0f, 1f);
        captionRect.pivot = new Vector2(0f, 0.5f);
        captionRect.anchoredPosition = Vector2.zero;
        captionRect.sizeDelta = new Vector2(88f, 0f);
        var captionElement = caption.GetComponent<LayoutElement>();
        if (captionElement != null) Object.Destroy(captionElement);
        var field = CreateField(row.transform, font, placeholder);
        var fieldRect = field.GetComponent<RectTransform>();
        fieldRect.anchorMin = Vector2.zero;
        fieldRect.anchorMax = Vector2.one;
        fieldRect.offsetMin = new Vector2(92f, 0f);
        fieldRect.offsetMax = Vector2.zero;
        var fieldElement = field.GetComponent<LayoutElement>();
        if (fieldElement != null) Object.Destroy(fieldElement);
        return field;
    }

    static InputField CreateField(Transform parent, Font font, string placeholder)
    {
        var go = new GameObject(placeholder, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var element = go.AddComponent<LayoutElement>();
        element.minHeight = 32f;
        element.preferredHeight = 32f;
        go.AddComponent<Image>().color = new Color(0.95f, 0.96f, 0.98f, 1f);
        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        var textRect = textGo.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(8f, 4f);
        textRect.offsetMax = new Vector2(-8f, -4f);
        var text = textGo.AddComponent<Text>();
        text.font = font;
        text.fontSize = 15;
        text.color = new Color(0.1f, 0.12f, 0.16f, 1f);
        text.supportRichText = false;
        var phGo = new GameObject("Placeholder", typeof(RectTransform));
        phGo.transform.SetParent(go.transform, false);
        var phRect = phGo.GetComponent<RectTransform>();
        phRect.anchorMin = Vector2.zero;
        phRect.anchorMax = Vector2.one;
        phRect.offsetMin = new Vector2(8f, 4f);
        phRect.offsetMax = new Vector2(-8f, -4f);
        var ph = phGo.AddComponent<Text>();
        ph.font = font;
        ph.fontSize = 14;
        ph.fontStyle = FontStyle.Italic;
        ph.color = new Color(0.35f, 0.38f, 0.44f, 0.8f);
        ph.text = placeholder;
        var field = go.AddComponent<InputField>();
        field.textComponent = text;
        field.placeholder = ph;
        field.lineType = InputField.LineType.SingleLine;
        return field;
    }

    static Button CreateButton(Transform parent, Font font, string label)
    {
        var go = new GameObject(label, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var element = go.AddComponent<LayoutElement>();
        element.minHeight = 32f;
        element.preferredHeight = 32f;
        go.AddComponent<Image>().color = new Color(0.22f, 0.45f, 0.72f, 1f);
        var text = AddLabel(go.transform, font, label);
        text.alignment = TextAnchor.MiddleCenter;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        var textElement = text.GetComponent<LayoutElement>();
        if (textElement != null) Object.Destroy(textElement);
        return go.AddComponent<Button>();
    }
}
