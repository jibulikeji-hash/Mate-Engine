using UnityEngine;
using UnityEngine.UI;

public class XiaozhiMainPanel : MonoBehaviour
{
    Canvas canvas;
    Toggle enabledToggle;
    InputField urlField;
    InputField tokenField;
    InputField deviceField;
    InputField clientField;
    Text statusLine;
    Text heardLine;
    Text replyLine;
    bool fieldsReady;
    string shownStatus = "\0";
    string shownHeard = "\0";
    string shownReply = "\0";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var host = new GameObject(nameof(XiaozhiMainPanel));
        DontDestroyOnLoad(host);
        host.AddComponent<XiaozhiMainPanel>();
    }

    void Awake()
    {
        var canvasGo = new GameObject("XiaozhiMainCanvas");
        DontDestroyOnLoad(canvasGo);
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 200;
        canvas.planeDistance = 1f;
        BindCamera();
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1536f, 1024f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        var font = LoadChineseFont();
        var panel = CreateRect("Panel", canvasGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -16f), new Vector2(520f, 400f));
        panel.AddComponent<Image>().color = new Color(0.08f, 0.09f, 0.12f, 1f);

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

        statusLine = AddText(panel.transform, font, 15, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(12f, -254f), new Vector2(496f, 32f));
        heardLine = AddText(panel.transform, font, 15, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(12f, -288f), new Vector2(496f, 32f));
        replyLine = AddText(panel.transform, font, 15, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(12f, -322f), new Vector2(496f, 48f));
    }

    void BindCamera()
    {
        if (canvas == null) return;
        var cam = Camera.main;
        if (cam == null) return;
        canvas.worldCamera = cam;
        canvas.planeDistance = Mathf.Clamp(cam.nearClipPlane + 0.5f, 0.2f, cam.farClipPlane - 0.1f);
    }

    void Update()
    {
        if (canvas != null && canvas.worldCamera == null)
            BindCamera();
        if (!fieldsReady)
            fieldsReady = LoadFields();
        else
            PullIfIdle();

        var client = XiaozhiClient.Instance;
        string status;
        if (!XiaozhiClient.IsEnabled())
            status = "未开启。打开上面的「用小智回答聊天」。";
        else if (client == null)
            status = "小智还没启动。";
        else
            status = string.IsNullOrEmpty(client.Status) ? "未连接。" : client.Status;
        string heard = client != null && !string.IsNullOrEmpty(client.HeardText) ? client.HeardText : "（还没有识别到话）";
        string reply = client != null && !string.IsNullOrEmpty(client.ReplyText) ? client.ReplyText : "（还没有回话）";
        if (status == shownStatus && heard == shownHeard && reply == shownReply) return;
        shownStatus = status;
        shownHeard = heard;
        shownReply = reply;
        if (statusLine != null) statusLine.text = "连接：" + Trim(status, 80);
        if (heardLine != null) heardLine.text = "识别：" + Trim(heard, 80);
        if (replyLine != null) replyLine.text = "回话：" + Trim(reply, 120);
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

    static string Trim(string value, int max)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= max) return value;
        return value.Substring(0, max);
    }
}
