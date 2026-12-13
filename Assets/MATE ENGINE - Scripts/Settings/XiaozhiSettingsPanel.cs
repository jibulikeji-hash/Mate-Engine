using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class XiaozhiSettingsPanel : MonoBehaviour
{
    static readonly string[] HiddenSections = { "= FOOD SYSTEM", "= MINECRAFT", "= STEAM DLC" };

    InputField urlField;
    InputField tokenField;
    InputField deviceField;
    InputField appsField;
    Toggle enabledToggle;
    Text statusLine;
    Text heardLine;
    Text replyLine;
    bool placed;
    float nextStatus;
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
        if (!placed || statusLine == null || Time.unscaledTime < nextStatus) return;
        nextStatus = Time.unscaledTime + 0.4f;
        RefreshStatus();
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
        Transform menu = null;
        var transforms = Resources.FindObjectsOfTypeAll<Transform>();
        for (int i = 0; i < transforms.Length; i++)
        {
            var t = transforms[i];
            if (!IsScene(t.gameObject) || t.name != "Main Menu") continue;
            if (t.parent != null && t.parent.name == "MenuPanel")
            {
                menu = t;
                break;
            }
        }
        if (menu == null) return false;
        if (menu.Find("XiaozhiConfigPanel") != null) return true;

        var font = LoadChineseFont();
        var panel = new GameObject("XiaozhiConfigPanel", typeof(RectTransform));
        panel.transform.SetParent(menu, false);
        var rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(-20f, -4100f);
        rect.sizeDelta = new Vector2(540f, 880f);
        panel.AddComponent<Image>().color = new Color(0.08f, 0.09f, 0.12f, 0.94f);

        var layoutGo = new GameObject("Layout", typeof(RectTransform));
        layoutGo.transform.SetParent(panel.transform, false);
        var layoutRect = layoutGo.GetComponent<RectTransform>();
        layoutRect.anchorMin = Vector2.zero;
        layoutRect.anchorMax = Vector2.one;
        layoutRect.offsetMin = new Vector2(14f, 14f);
        layoutRect.offsetMax = new Vector2(-14f, -14f);
        var layout = layoutGo.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;

        var title = AddLabel(layoutGo.transform, font, "小智");
        title.fontSize = 20;
        title.fontStyle = FontStyle.Bold;
        AddLabel(layoutGo.transform, font, "连上后一直听麦克风，直接说话即可。");
        AddHint(layoutGo.transform, font, "口令：「跳舞」跳舞，「待机」或「站好」站着，「停止」停下。");
        AddHint(layoutGo.transform, font, "「左走」或「向左」向左走，「右走」或「向右」向右走，「跑步」就跑。");
        AddHint(layoutGo.transform, font, "「打开记事本」「打开计算器」「打开浏览器」。其他程序填在下面。");

        enabledToggle = CreateToggle(layoutGo.transform, font, "用小智回答聊天");
        enabledToggle.onValueChanged.AddListener(OnToggled);
        urlField = CreateField(layoutGo.transform, font, "服务地址 ws:// 或 wss://");
        tokenField = CreateField(layoutGo.transform, font, "令牌，没有就留空");
        deviceField = CreateField(layoutGo.transform, font, "设备号");
        appsField = CreateField(layoutGo.transform, font, "额外程序：名字=路径，多个用分号");
        urlField.onEndEdit.AddListener(_ => SaveFields());
        tokenField.onEndEdit.AddListener(_ => SaveFields());
        deviceField.onEndEdit.AddListener(_ => SaveFields());
        appsField.onEndEdit.AddListener(_ => SaveFields());

        var test = CreateButton(layoutGo.transform, font, "测试连接");
        test.onClick.AddListener(() =>
        {
            SaveFields();
            if (XiaozhiClient.Instance != null) XiaozhiClient.Instance.BeginHelloTest();
        });

        statusLine = AddLabel(layoutGo.transform, font, "连接：");
        heardLine = AddLabel(layoutGo.transform, font, "识别：");
        replyLine = AddLabel(layoutGo.transform, font, "回话：");
        foreach (var line in new[] { statusLine, heardLine, replyLine })
        {
            line.horizontalOverflow = HorizontalWrapMode.Wrap;
            line.verticalOverflow = VerticalWrapMode.Truncate;
            var element = line.GetComponent<LayoutElement>();
            if (element != null)
            {
                element.minHeight = 36f;
                element.preferredHeight = 48f;
            }
        }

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
        if (appsField != null) appsField.SetTextWithoutNotify(data.xiaozhiApps ?? "");
        RefreshStatus();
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
        data.xiaozhiApps = appsField != null ? appsField.text.Trim() : "";
        data.enableXiaozhi = enabledToggle != null && enabledToggle.isOn;
        XiaozhiClient.EnsureIds(data);
        SaveLoadHandler.Instance.SaveToDisk();
        if (deviceField != null) deviceField.SetTextWithoutNotify(data.xiaozhiDeviceId ?? "");
    }

    void RefreshStatus()
    {
        var client = XiaozhiClient.Instance;
        string status = client != null ? client.Status : "小智还没启动。";
        string heard = client != null && !string.IsNullOrEmpty(client.HeardText) ? client.HeardText : "（还没有识别到话）";
        string reply = client != null && !string.IsNullOrEmpty(client.ReplyText) ? client.ReplyText : "（还没有回话）";
        if (statusLine != null) statusLine.text = "连接：" + status;
        if (heardLine != null) heardLine.text = "识别：" + heard;
        if (replyLine != null) replyLine.text = "回话：" + reply;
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

    static Text AddHint(Transform parent, Font font, string value)
    {
        var text = AddLabel(parent, font, value);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.alignment = TextAnchor.UpperLeft;
        var element = text.GetComponent<LayoutElement>();
        if (element != null)
        {
            element.minHeight = 40f;
            element.preferredHeight = 44f;
        }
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
