using UnityEngine;
using UnityEngine.UI;

public class XiaozhiMainPanel : MonoBehaviour
{
    Canvas canvas;
    Text statusLine;
    Text heardLine;
    Text replyLine;
    Text urlLine;
    Text deviceLine;
    string shownStatus = "\0";
    string shownHeard = "\0";
    string shownReply = "\0";
    string shownUrl = "\0";
    string shownDevice = "\0";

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
        var panel = CreateRect("Panel", canvasGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -16f), new Vector2(480f, 250f));
        var background = panel.AddComponent<Image>();
        background.color = new Color(0.08f, 0.09f, 0.12f, 1f);

        var title = AddText(panel.transform, font, 18, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(12f, -8f), new Vector2(456f, 24f));
        title.text = "小智";

        statusLine = AddText(panel.transform, font, 15, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(12f, -34f), new Vector2(456f, 32f));
        heardLine = AddText(panel.transform, font, 15, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(12f, -68f), new Vector2(456f, 32f));
        replyLine = AddText(panel.transform, font, 15, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(12f, -102f), new Vector2(456f, 40f));
        urlLine = AddText(panel.transform, font, 15, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(12f, -144f), new Vector2(456f, 36f));
        deviceLine = AddText(panel.transform, font, 15, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(12f, -182f), new Vector2(456f, 32f));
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

        var client = XiaozhiClient.Instance;
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        string status;
        if (!XiaozhiClient.IsEnabled())
            status = "未开启。到设置的「动作 / 小智」打开「用小智回答聊天」。";
        else if (client == null)
            status = "小智还没启动。";
        else
            status = string.IsNullOrEmpty(client.Status) ? "未连接。" : client.Status;
        string heard = client != null && !string.IsNullOrEmpty(client.HeardText) ? client.HeardText : "（还没有识别到话）";
        string reply = client != null && !string.IsNullOrEmpty(client.ReplyText) ? client.ReplyText : "（还没有回话）";
        string url = data != null && !string.IsNullOrWhiteSpace(data.xiaozhiServerUrl) ? data.xiaozhiServerUrl.Trim() : "（未填写）";
        string device = data != null && !string.IsNullOrWhiteSpace(data.xiaozhiDeviceId) ? data.xiaozhiDeviceId.Trim() : "（未填写）";
        if (status == shownStatus && heard == shownHeard && reply == shownReply && url == shownUrl && device == shownDevice) return;
        shownStatus = status;
        shownHeard = heard;
        shownReply = reply;
        shownUrl = url;
        shownDevice = device;
        if (statusLine != null) statusLine.text = "连接：" + Trim(status, 80);
        if (heardLine != null) heardLine.text = "识别：" + Trim(heard, 80);
        if (replyLine != null) replyLine.text = "回话：" + Trim(reply, 120);
        if (urlLine != null) urlLine.text = "地址：" + Trim(url, 90);
        if (deviceLine != null) deviceLine.text = "设备：" + Trim(device, 80);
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
