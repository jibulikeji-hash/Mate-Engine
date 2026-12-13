using System.Collections.Generic;
using CustomDancePlayer;
using SFB;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MateExtraSettings : MonoBehaviour
{
    const string SettingsObjectName = "SettingsMenuCanvas";

    GameObject settingsCanvas;
    GameObject panel;
    Text statusText;
    InputField urlField;
    InputField tokenField;
    InputField deviceField;
    InputField clientField;
    InputField appsField;
    Toggle xiaozhiToggle;
    RectTransform danceContent;
    Font font;
    float nextStatus;
    string notice = "";
    readonly List<AvatarDanceHandler.DanceModInfo> mods = new List<AvatarDanceHandler.DanceModInfo>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var host = new GameObject(nameof(MateExtraSettings));
        DontDestroyOnLoad(host);
        host.AddComponent<MateExtraSettings>();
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
        settingsCanvas = null;
        panel = null;
    }

    void Update()
    {
        if (panel == null)
        {
            var general = FindNamedRect("= GENERAL");
            var debug = FindNamedRect("= DEBUG");
            var placed = debug != null ? debug.Find("XiaozhiConfigPanel") as RectTransform : null;
            if (general == null || debug == null || placed == null) return;
            Build(general, debug, placed);
            return;
        }
        if (!panel.activeSelf || statusText == null || Time.unscaledTime < nextStatus) return;
        nextStatus = Time.unscaledTime + 0.5f;
        RefreshStatus();
    }

    void Build(RectTransform general, RectTransform debug, RectTransform placedFields)
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var open = CreateButton(general, "动作 / 小智", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-40f, 0f), new Vector2(148f, 30f));
        open.transform.SetAsLastSibling();
        open.onClick.AddListener(TogglePanel);

        float bottom = placedFields.anchoredPosition.y - placedFields.sizeDelta.y * placedFields.pivot.y;
        float width = Mathf.Max(360f, placedFields.sizeDelta.x);
        const float height = 700f;
        float y = bottom - 12f - height * 0.5f;
        panel = CreateRect("MateExtraPanel", debug, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(placedFields.anchoredPosition.x, y), new Vector2(width, height));
        panel.transform.SetAsLastSibling();
        var panelImage = panel.AddComponent<Image>();
        panelImage.color = new Color(0.08f, 0.09f, 0.12f, 0.94f);

        var layoutGo = CreateRect("Layout", panel.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        var layoutRect = layoutGo.GetComponent<RectTransform>();
        layoutRect.offsetMin = new Vector2(12f, 12f);
        layoutRect.offsetMax = new Vector2(-12f, -12f);
        var layout = layoutGo.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;

        AddLabel(layoutGo.transform, "自定义动作（沿用原来的舞蹈包）");
        var import = CreateLayoutButton(layoutGo.transform, "导入 .me / .unity3d");
        import.onClick.AddListener(ImportDance);
        AddLabel(layoutGo.transform, "导入后出现在下面。勾选启用，点播放。");

        var scroll = CreateRect("DanceScroll", layoutGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var scrollLayout = scroll.AddComponent<LayoutElement>();
        scrollLayout.minHeight = 160f;
        scrollLayout.preferredHeight = 180f;
        scroll.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);
        var scrollRect = scroll.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        var viewport = CreateRect("Viewport", scroll.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        viewport.AddComponent<Mask>().showMaskGraphic = false;
        viewport.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
        var content = CreateRect("Content", viewport.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 40f));
        danceContent = content.GetComponent<RectTransform>();
        danceContent.pivot = new Vector2(0.5f, 1f);
        var contentLayout = content.AddComponent<VerticalLayoutGroup>();
        contentLayout.spacing = 4f;
        contentLayout.childControlHeight = true;
        contentLayout.childControlWidth = true;
        contentLayout.childForceExpandHeight = false;
        contentLayout.childForceExpandWidth = true;
        var fitter = content.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scrollRect.viewport = viewport.GetComponent<RectTransform>();
        scrollRect.content = danceContent;

        AddLabel(layoutGo.transform, "小智 AI（WebSocket）。打开开关并连上后会一直听麦克风，直接说话即可。回话会出声，并让角色张嘴。");
        var danceHint = AddLabel(layoutGo.transform, "口令：「跳舞」「你跳支舞」「跳支舞」或「跳个舞」都跳舞，「待机」或「站好」站着，「停止」停下。");
        var moveHint = AddLabel(layoutGo.transform, "「左走」或「向左」向左走，「右走」或「向右」向右走，「跑步」就跑。");
        var openHint = AddLabel(layoutGo.transform, "「打开记事本」「打开计算器」「打开浏览器」。其他程序填在下面。");
        foreach (var hint in new[] { danceHint, moveHint, openHint })
        {
            var element = hint.GetComponent<LayoutElement>();
            if (element != null)
            {
                element.minHeight = 36f;
                element.preferredHeight = hint == danceHint ? 72f : 44f;
            }
        }
        xiaozhiToggle = CreateToggle(layoutGo.transform, "用小智回答聊天");
        xiaozhiToggle.onValueChanged.AddListener(OnXiaozhiToggled);
        urlField = CreateField(layoutGo.transform, "服务地址 ws:// 或 wss://");
        tokenField = CreateField(layoutGo.transform, "访问令牌，没有就留空");
        deviceField = CreateField(layoutGo.transform, "设备 ID");
        clientField = CreateField(layoutGo.transform, "客户端 ID");
        appsField = CreateField(layoutGo.transform, "额外程序：名字=路径，多个用分号");
        urlField.onEndEdit.AddListener(_ => SaveXiaozhiFields());
        tokenField.onEndEdit.AddListener(_ => SaveXiaozhiFields());
        deviceField.onEndEdit.AddListener(_ => SaveXiaozhiFields());
        clientField.onEndEdit.AddListener(_ => SaveXiaozhiFields());
        appsField.onEndEdit.AddListener(_ => SaveXiaozhiFields());

        var test = CreateLayoutButton(layoutGo.transform, "测试小智连接");
        test.onClick.AddListener(() =>
        {
            SaveXiaozhiFields();
            if (XiaozhiClient.Instance != null) XiaozhiClient.Instance.BeginHelloTest();
        });
        statusText = AddLabel(layoutGo.transform, "");
        var statusLayout = statusText.GetComponent<LayoutElement>();
        if (statusLayout != null)
        {
            statusLayout.minHeight = 140f;
            statusLayout.preferredHeight = 180f;
        }
        statusText.horizontalOverflow = HorizontalWrapMode.Wrap;
        statusText.verticalOverflow = VerticalWrapMode.Overflow;

        LoadFields();
        RebuildDances();
    }

    void TogglePanel()
    {
        if (panel == null) return;
        panel.SetActive(!panel.activeSelf);
        if (panel.activeSelf)
        {
            LoadFields();
            RebuildDances();
        }
    }

    void LoadFields()
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null) return;
        XiaozhiClient.EnsureIds(data);
        if (xiaozhiToggle != null) xiaozhiToggle.SetIsOnWithoutNotify(data.enableXiaozhi);
        if (urlField != null) urlField.SetTextWithoutNotify(data.xiaozhiServerUrl ?? "");
        if (tokenField != null) tokenField.SetTextWithoutNotify(data.xiaozhiToken ?? "");
        if (deviceField != null) deviceField.SetTextWithoutNotify(data.xiaozhiDeviceId ?? "");
        if (clientField != null) clientField.SetTextWithoutNotify(data.xiaozhiClientId ?? "");
        if (appsField != null) appsField.SetTextWithoutNotify(data.xiaozhiApps ?? "");
        RefreshStatus();
    }

    void OnXiaozhiToggled(bool on)
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null) return;
        data.enableXiaozhi = on;
        SaveLoadHandler.Instance.SaveToDisk();
    }

    void SaveXiaozhiFields()
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null) return;
        data.xiaozhiServerUrl = urlField != null ? urlField.text.Trim() : "";
        data.xiaozhiToken = tokenField != null ? tokenField.text.Trim() : "";
        data.xiaozhiDeviceId = deviceField != null ? deviceField.text.Trim() : "";
        data.xiaozhiClientId = clientField != null ? clientField.text.Trim() : "";
        data.xiaozhiApps = appsField != null ? appsField.text.Trim() : "";
        data.enableXiaozhi = xiaozhiToggle != null && xiaozhiToggle.isOn;
        XiaozhiClient.EnsureIds(data);
        SaveLoadHandler.Instance.SaveToDisk();
        if (deviceField != null) deviceField.SetTextWithoutNotify(data.xiaozhiDeviceId ?? "");
        if (clientField != null) clientField.SetTextWithoutNotify(data.xiaozhiClientId ?? "");
    }

    void RefreshStatus()
    {
        if (statusText == null) return;
        var client = XiaozhiClient.Instance;
        string live = client != null ? client.Status : "小智组件还没启动。";
        string heard = client != null && !string.IsNullOrEmpty(client.HeardText) ? client.HeardText : "（还没有识别到话）";
        string answer = client != null && !string.IsNullOrEmpty(client.ReplyText) ? client.ReplyText : "（还没有回话）";
        var dance = FindDance();
        string folder = dance != null ? dance.ModsDirectoryPath : "(打开主场景后才能看到动作目录)";
        statusText.text = (string.IsNullOrEmpty(notice) ? "" : notice + "\n") + "动作目录：\n" + folder + "\n\n连接：" + live + "\n识别：" + heard + "\n回话：" + answer;
    }

    void ImportDance()
    {
        var filters = new[] { new ExtensionFilter("Mate 舞蹈包", "me", "unity3d") };
        string[] paths = StandaloneFileBrowser.OpenFilePanel("导入动作", "", filters, true);
        if (paths == null || paths.Length == 0) return;
        var dance = FindDance();
        if (dance == null)
        {
            if (statusText != null) statusText.text = "场景里没有舞蹈组件，不能登记这些动作。";
            return;
        }
        var notes = new List<string>();
        for (int i = 0; i < paths.Length; i++)
        {
            if (string.IsNullOrEmpty(paths[i])) continue;
            dance.ImportModFile(paths[i], out var message);
            if (!string.IsNullOrEmpty(message)) notes.Add(message);
        }
        RebuildDances();
        notice = string.Join("\n", notes);
        RefreshStatus();
    }

    void RebuildDances()
    {
        if (danceContent == null) return;
        for (int i = danceContent.childCount - 1; i >= 0; i--)
            Destroy(danceContent.GetChild(i).gameObject);

        var dance = FindDance();
        if (dance == null)
        {
            AddLabel(danceContent, "还没找到舞蹈播放器。");
            return;
        }
        dance.CopyAllMods(mods);
        if (mods.Count == 0)
        {
            AddLabel(danceContent, "还没有额外动作。内置舞蹈仍用原来的跳舞开关。");
            return;
        }
        for (int i = 0; i < mods.Count; i++)
        {
            var info = mods[i];
            var row = CreateRect("Mod_" + info.id, danceContent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 4f;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandHeight = false;
            rowLayout.childForceExpandWidth = false;
            var rowElement = row.AddComponent<LayoutElement>();
            rowElement.minHeight = 28f;
            rowElement.preferredHeight = 28f;

            var toggle = CreateToggle(row.transform, info.id);
            var toggleElement = toggle.GetComponent<LayoutElement>();
            if (toggleElement != null) toggleElement.flexibleWidth = 1f;
            toggle.SetIsOnWithoutNotify(info.enabled);
            var id = info.id;
            toggle.onValueChanged.AddListener(on =>
            {
                var handler = FindDance();
                if (handler != null) handler.SetModEnabled(id, on);
            });
            var label = toggle.GetComponentInChildren<Text>();
            if (label != null)
            {
                var labelElement = label.gameObject.AddComponent<LayoutElement>();
                labelElement.flexibleWidth = 1f;
                labelElement.minWidth = 120f;
            }
            var play = CreateLayoutButton(row.transform, "播放");
            var playElement = play.gameObject.AddComponent<LayoutElement>();
            playElement.minWidth = 64f;
            playElement.preferredWidth = 64f;
            play.onClick.AddListener(() =>
            {
                var handler = FindDance();
                if (handler == null) return;
                handler.SetModEnabled(id, true);
                if (!handler.PlayByTitle(id) && statusText != null)
                    statusText.text = "没能播放 " + id + "。确认角色正在场景里，并且包里有动画。";
            });
        }
    }

    AvatarDanceHandler FindDance()
    {
        var all = Resources.FindObjectsOfTypeAll<AvatarDanceHandler>();
        for (int i = 0; i < all.Length; i++)
        {
            var handler = all[i];
            if (handler == null) continue;
            if (!handler.gameObject.scene.IsValid()) continue;
            return handler;
        }
        return null;
    }

    RectTransform FindNamedRect(string objectName)
    {
        var all = Resources.FindObjectsOfTypeAll<RectTransform>();
        for (int i = 0; i < all.Length; i++)
        {
            var t = all[i];
            if (t == null || t.name != objectName) continue;
            if (!t.gameObject.scene.IsValid()) continue;
            if (t.hideFlags == HideFlags.HideInHierarchy) continue;
            return t;
        }
        return null;
    }

    GameObject FindSettingsCanvas()
    {
        if (settingsCanvas != null) return settingsCanvas;
        var all = Resources.FindObjectsOfTypeAll<Transform>();
        for (int i = 0; i < all.Length; i++)
        {
            var t = all[i];
            if (t == null || t.name != SettingsObjectName) continue;
            if (!t.gameObject.scene.IsValid()) continue;
            if (t.hideFlags == HideFlags.HideInHierarchy) continue;
            settingsCanvas = t.gameObject;
            return settingsCanvas;
        }
        return null;
    }

    Text AddLabel(Transform parent, string value)
    {
        var go = CreateRect("Label", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var element = go.AddComponent<LayoutElement>();
        element.minHeight = 22f;
        element.preferredHeight = 36f;
        var text = go.AddComponent<Text>();
        text.font = font;
        text.fontSize = 14;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = value;
        return text;
    }

    Toggle CreateToggle(Transform parent, string label)
    {
        var go = CreateRect("Toggle", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var element = go.AddComponent<LayoutElement>();
        element.minHeight = 24f;
        element.preferredHeight = 24f;
        var toggle = go.AddComponent<Toggle>();
        var box = CreateRect("Box", go.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(18f, 18f));
        box.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.85f);
        var mark = CreateRect("Mark", box.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 12f));
        mark.AddComponent<Image>().color = new Color(0.2f, 0.75f, 0.4f, 1f);
        var textGo = CreateRect("Label", go.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(28f, 0f), new Vector2(-4f, 0f));
        var text = textGo.AddComponent<Text>();
        text.font = font;
        text.fontSize = 14;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft;
        text.text = label;
        toggle.targetGraphic = box.GetComponent<Image>();
        toggle.graphic = mark.GetComponent<Image>();
        return toggle;
    }

    InputField CreateField(Transform parent, string placeholder)
    {
        var go = CreateRect("Field", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var element = go.AddComponent<LayoutElement>();
        element.minHeight = 28f;
        element.preferredHeight = 28f;
        go.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.92f);
        var textGo = CreateRect("Text", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var textRect = textGo.GetComponent<RectTransform>();
        textRect.offsetMin = new Vector2(6f, 2f);
        textRect.offsetMax = new Vector2(-6f, -2f);
        var text = textGo.AddComponent<Text>();
        text.font = font;
        text.fontSize = 14;
        text.color = Color.black;
        text.supportRichText = false;
        var phGo = CreateRect("Placeholder", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var phRect = phGo.GetComponent<RectTransform>();
        phRect.offsetMin = new Vector2(6f, 2f);
        phRect.offsetMax = new Vector2(-6f, -2f);
        var ph = phGo.AddComponent<Text>();
        ph.font = font;
        ph.fontSize = 14;
        ph.fontStyle = FontStyle.Italic;
        ph.color = new Color(0f, 0f, 0f, 0.45f);
        ph.text = placeholder;
        var field = go.AddComponent<InputField>();
        field.textComponent = text;
        field.placeholder = ph;
        field.lineType = InputField.LineType.SingleLine;
        return field;
    }

    Button CreateLayoutButton(Transform parent, string label)
    {
        var go = CreateRect(label, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var element = go.AddComponent<LayoutElement>();
        element.minHeight = 28f;
        element.preferredHeight = 28f;
        go.AddComponent<Image>().color = new Color(0.22f, 0.45f, 0.72f, 1f);
        var text = AddLabel(go.transform, label);
        text.alignment = TextAnchor.MiddleCenter;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        var textElement = text.GetComponent<LayoutElement>();
        if (textElement != null) textElement.preferredHeight = 28f;
        return go.AddComponent<Button>();
    }

    Button CreateButton(Transform parent, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size)
    {
        var go = CreateRect(label, parent, anchorMin, anchorMax, anchoredPos, size);
        go.AddComponent<Image>().color = new Color(0.22f, 0.45f, 0.72f, 1f);
        var textGo = CreateRect("Text", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var text = textGo.AddComponent<Text>();
        text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 14;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        text.text = label;
        return go.AddComponent<Button>();
    }

    GameObject CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeOrOffset)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(anchorMin.x, anchorMax.y);
        if (anchorMin == anchorMax)
        {
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = sizeOrOffset;
        }
        else
        {
            rect.offsetMin = anchoredPos;
            rect.offsetMax = sizeOrOffset;
        }
        return go;
    }
}
