using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

public class XiaozhiClient : MonoBehaviour
{
    public static XiaozhiClient Instance { get; private set; }

    public string Status { get; set; } = "未连接。还没有对任何小智服务器做过连通测试。";
    public string HeardText { get; private set; } = "";
    public string ReplyText { get; private set; } = "";
    public bool HelloReceived { get; private set; }
    public int OpusPackets { get; private set; }
    public int ServerSampleRate { get; private set; } = 24000;
    public bool TtsActive { get; private set; }
    public string LastEmotion { get; private set; } = "";
    public bool ListenOpen => listenState == 2;
    public bool AcceptMic => keepListening && uplinkOpen && listenState == 2 && !TtsActive;
    public readonly ConcurrentQueue<byte[]> DownlinkOpus = new ConcurrentQueue<byte[]>();

    volatile bool keepListening;
    volatile bool uplinkOpen;
    int listenState;
    float nextListenAttempt;

    ClientWebSocket socket;
    CancellationTokenSource cts;
    string sessionId;
    string openUrl;
    readonly ConcurrentQueue<Action> main = new ConcurrentQueue<Action>();
    TaskCompletionSource<bool> helloWait;

    Action<string> pendingPartial;
    Action pendingDone;
    Action<string> pendingError;
    readonly StringBuilder reply = new StringBuilder();
    string appLine = "";
    float replyDeadline;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var host = new GameObject(nameof(XiaozhiClient));
        DontDestroyOnLoad(host);
        host.AddComponent<XiaozhiClient>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        keepListening = false;
        CloseSocket();
        Interlocked.Exchange(ref listenState, 0);
    }

    void Update()
    {
        while (main.TryDequeue(out var action))
            action();

        if (pendingDone != null && replyDeadline > 0f && Time.unscaledTime > replyDeadline)
            FinishReply("等待小智回复超时。45 秒内没有收到语音结束信号。");

        PollContinuous();
    }

    void PollContinuous()
    {
        if (!IsEnabled())
        {
            if (keepListening || listenState != 0)
                StopContinuous();
            return;
        }
        if (listenState != 0 || Time.unscaledTime < nextListenAttempt)
            return;
        nextListenAttempt = Time.unscaledTime + 2f;
        BeginContinuous();
    }

    public static bool IsEnabled()
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        return data != null && data.enableXiaozhi;
    }

    public static void EnsureIds(SaveLoadHandler.SettingsData data)
    {
        if (data == null) return;
        bool changed = false;
        if (string.IsNullOrWhiteSpace(data.xiaozhiDeviceId))
        {
            data.xiaozhiDeviceId = ToDeviceId(SystemInfo.deviceUniqueIdentifier);
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(data.xiaozhiClientId))
        {
            data.xiaozhiClientId = Guid.NewGuid().ToString();
            changed = true;
        }
        if (changed && SaveLoadHandler.Instance != null)
            SaveLoadHandler.Instance.SaveToDisk();
    }

    public void BeginHelloTest()
    {
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null)
        {
            Status = "设置还没加载，不能连接。";
            return;
        }
        EnsureIds(data);
        string url = (data.xiaozhiServerUrl ?? "").Trim();
        if (!LooksLikeWebSocket(url, out var why))
        {
            Status = why;
            HelloReceived = false;
            return;
        }
        Status = "正在连接 " + url;
        HelloReceived = false;
        _ = ConnectHelloOnly(url, data.xiaozhiToken ?? "", data.xiaozhiDeviceId, data.xiaozhiClientId);
    }

    public bool TrySendChat(string text, Action<string> onPartial, Action onDone, Action<string> onError)
    {
        if (!IsEnabled()) return false;
        var data = SaveLoadHandler.Instance.data;
        EnsureIds(data);
        string url = (data.xiaozhiServerUrl ?? "").Trim();
        pendingPartial = onPartial;
        pendingDone = onDone;
        pendingError = onError;
        reply.Clear();
        appLine = "";
        ReplyText = "";
        replyDeadline = Time.unscaledTime + 45f;
        if (!LooksLikeWebSocket(url, out var why))
        {
            FinishReply(why);
            return true;
        }
        Status = "正在把这句话发给小智";
        _ = ConnectAndSend(url, data.xiaozhiToken ?? "", data.xiaozhiDeviceId, data.xiaozhiClientId, text);
        return true;
    }

    public void BeginContinuous()
    {
        if (!IsEnabled())
        {
            Status = "先打开「用小智回答聊天」。连上后会一直听麦克风。";
            return;
        }
        if (Interlocked.CompareExchange(ref listenState, 1, 0) != 0)
            return;
        keepListening = true;
        uplinkOpen = false;
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        if (data == null)
        {
            keepListening = false;
            Interlocked.Exchange(ref listenState, 0);
            Status = "设置还没加载，不能连接。";
            return;
        }
        EnsureIds(data);
        string url = (data.xiaozhiServerUrl ?? "").Trim();
        if (!LooksLikeWebSocket(url, out var why))
        {
            keepListening = false;
            Interlocked.Exchange(ref listenState, 0);
            nextListenAttempt = Time.unscaledTime + 2f;
            Status = why;
            return;
        }
        Status = "正在连接，准备听麦克风";
        _ = StartListening(url, data.xiaozhiToken ?? "", data.xiaozhiDeviceId, data.xiaozhiClientId);
    }

    public void StopContinuous()
    {
        keepListening = false;
        uplinkOpen = false;
        nextListenAttempt = Time.unscaledTime + 2f;
        if (Interlocked.CompareExchange(ref listenState, 0, 2) == 2)
            _ = StopListening();
        else
            Interlocked.Exchange(ref listenState, 0);
    }

    public void SendOpusFrame(byte[] packet, int length)
    {
        if (packet == null || length <= 0 || socket == null || socket.State != WebSocketState.Open || cts == null)
            return;
        var copy = new byte[length];
        Buffer.BlockCopy(packet, 0, copy, 0, length);
        var ws = socket;
        var token = cts.Token;
        _ = ws.SendAsync(new ArraySegment<byte>(copy), WebSocketMessageType.Binary, true, token);
    }

    async Task StartListening(string url, string token, string deviceId, string clientId)
    {
        try
        {
            await EnsureOpen(url, token, deviceId, clientId);
            if (!HelloReceived)
            {
                bool ok = await SendHelloAndWait();
                if (!ok)
                {
                    Interlocked.Exchange(ref listenState, 0);
                    uplinkOpen = false;
                    Post(() =>
                    {
                        nextListenAttempt = Time.unscaledTime + 2f;
                        Status = "没有收到握手回应，不能发送语音。请核对地址、设备 ID、客户端 ID，云端还要访问令牌。";
                    });
                    return;
                }
            }
            if (!keepListening)
            {
                Interlocked.Exchange(ref listenState, 0);
                uplinkOpen = false;
                return;
            }
            await SendListenStart();
            Interlocked.Exchange(ref listenState, 2);
            if (!keepListening)
            {
                uplinkOpen = false;
                Interlocked.Exchange(ref listenState, 0);
                await SendListenStop();
                return;
            }
            uplinkOpen = true;
            Post(() => Status = "正在听麦克风，直接说话即可。");
        }
        catch (Exception e)
        {
            uplinkOpen = false;
            Interlocked.Exchange(ref listenState, 0);
            Post(() =>
            {
                nextListenAttempt = Time.unscaledTime + 2f;
                Status = "语音通道失败：" + Describe(e);
            });
        }
    }

    async Task ResumeListening()
    {
        if (!keepListening || listenState != 2)
            return;
        try
        {
            await SendListenStart();
            if (!keepListening)
            {
                uplinkOpen = false;
                return;
            }
            uplinkOpen = true;
            Post(() => Status = "正在听麦克风，直接说话即可。");
        }
        catch (Exception e)
        {
            uplinkOpen = false;
            Interlocked.Exchange(ref listenState, 0);
            Post(() =>
            {
                nextListenAttempt = Time.unscaledTime + 2f;
                Status = "继续听麦克风失败：" + Describe(e);
            });
        }
    }

    Task SendListenStart()
    {
        return SendJson(new JObject
        {
            ["session_id"] = sessionId ?? "",
            ["type"] = "listen",
            ["state"] = "start",
            ["mode"] = "auto"
        });
    }

    Task SendListenStop()
    {
        return SendJson(new JObject
        {
            ["session_id"] = sessionId ?? "",
            ["type"] = "listen",
            ["state"] = "stop"
        });
    }

    async Task StopListening()
    {
        try
        {
            await SendListenStop();
            Post(() => Status = "已停止听麦克风。");
        }
        catch (Exception e)
        {
            Post(() => Status = "停止录音失败：" + Describe(e));
        }
    }

    async Task ConnectHelloOnly(string url, string token, string deviceId, string clientId)
    {
        try
        {
            await EnsureOpen(url, token, deviceId, clientId);
            bool ok = await SendHelloAndWait();
            Post(() =>
            {
                if (ok)
                    Status = "已连上。会话号=" + (sessionId ?? "(空)") + "。正在听麦克风，直接说话即可。回话会播放并驱动口型。";
                else if (string.IsNullOrEmpty(Status) || Status.StartsWith("正在连接", StringComparison.Ordinal))
                    Status = "连接已打开，但 8 秒内没有收到服务器的握手回应。请核对地址、设备 ID、客户端 ID，云端还要访问令牌。";
            });
        }
        catch (Exception e)
        {
            Post(() =>
            {
                HelloReceived = false;
                Status = "连接失败：" + Describe(e);
            });
        }
    }

    async Task ConnectAndSend(string url, string token, string deviceId, string clientId, string userText)
    {
        try
        {
            await EnsureOpen(url, token, deviceId, clientId);
            if (!HelloReceived)
            {
                bool ok = await SendHelloAndWait();
                if (!ok)
                {
                    Post(() => FinishReply(Status));
                    return;
                }
            }

            var listen = new JObject
            {
                ["session_id"] = sessionId ?? "",
                ["type"] = "listen",
                ["state"] = "detect",
                ["text"] = userText ?? ""
            };
            await SendJson(listen);
            Post(() => Status = "文字已发送。正在等待小智的回复。");
        }
        catch (Exception e)
        {
            Post(() => FinishReply("发送失败：" + Describe(e)));
        }
    }

    async Task EnsureOpen(string url, string token, string deviceId, string clientId)
    {
        if (socket != null && socket.State == WebSocketState.Open && string.Equals(openUrl, url, StringComparison.OrdinalIgnoreCase))
            return;

        CloseSocket();
        cts = new CancellationTokenSource();
        socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Protocol-Version", "1");
        socket.Options.SetRequestHeader("Device-Id", deviceId ?? "");
        socket.Options.SetRequestHeader("Client-Id", clientId ?? "");
        if (!string.IsNullOrWhiteSpace(token))
            socket.Options.SetRequestHeader("Authorization", "Bearer " + token.Trim());

        HelloReceived = false;
        sessionId = null;
        OpusPackets = 0;
        ServerSampleRate = 24000;
        TtsActive = false;
        LastEmotion = "";
        while (DownlinkOpus.TryDequeue(out _)) { }
        openUrl = url;
        var ws = socket;
        var tokenSource = cts;
        await ws.ConnectAsync(new Uri(url), tokenSource.Token);
        _ = ReceiveLoop(ws, tokenSource.Token);
        Post(() => Status = "连接已打开，正在打招呼");
    }

    async Task<bool> SendHelloAndWait()
    {
        helloWait = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var hello = new JObject
        {
            ["type"] = "hello",
            ["version"] = 1,
            ["transport"] = "websocket",
            ["audio_params"] = new JObject
            {
                ["format"] = "opus",
                ["sample_rate"] = 16000,
                ["channels"] = 1,
                ["frame_duration"] = 60
            }
        };
        await SendJson(hello);
        var finished = await Task.WhenAny(helloWait.Task, Task.Delay(8000, cts.Token));
        return finished == helloWait.Task && helloWait.Task.Result;
    }

    async Task SendJson(JObject payload)
    {
        if (socket == null || socket.State != WebSocketState.Open)
            throw new IOException("连接未打开");
        byte[] bytes = Encoding.UTF8.GetBytes(payload.ToString(Newtonsoft.Json.Formatting.None));
        await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token);
    }

    async Task ReceiveLoop(ClientWebSocket ws, CancellationToken token)
    {
        var buffer = new byte[16384];
        var stream = new MemoryStream();
        try
        {
            while (ws != null && ws.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                stream.SetLength(0);
                WebSocketReceiveResult result;
                do
                {
                    result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        Post(() =>
                        {
                            if (socket != ws) return;
                            uplinkOpen = false;
                            TtsActive = false;
                            Interlocked.Exchange(ref listenState, 0);
                            nextListenAttempt = Time.unscaledTime + 2f;
                            Status = "服务器关闭了连接。";
                        });
                        return;
                    }
                    stream.Write(buffer, 0, result.Count);
                }
                while (!result.EndOfMessage);

                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    var packet = stream.ToArray();
                    OpusPackets++;
                    DownlinkOpus.Enqueue(packet);
                    if (OpusPackets == 1 || OpusPackets % 25 == 0)
                    {
                        int count = OpusPackets;
                        Post(() => Status = "正在接收语音，已收到 " + count + " 个语音包。");
                    }
                    continue;
                }

                string text = Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
                HandleText(text);
            }
        }
        catch (Exception e)
        {
            if (!token.IsCancellationRequested)
            {
                Post(() =>
                {
                    if (socket != ws) return;
                    uplinkOpen = false;
                    TtsActive = false;
                    Interlocked.Exchange(ref listenState, 0);
                    nextListenAttempt = Time.unscaledTime + 2f;
                    Status = "接收中断：" + Describe(e);
                    if (pendingDone != null)
                        FinishReply(Status);
                });
            }
        }
    }

    void HandleText(string text)
    {
        JObject msg;
        try
        {
            msg = JObject.Parse(text);
        }
        catch
        {
            Post(() => Status = "服务器返回的不是可读消息：" + Trim(text, 180));
            return;
        }

        string type = msg.Value<string>("type") ?? "";
        if (type == "hello")
        {
            sessionId = msg.Value<string>("session_id");
            HelloReceived = true;
            var audio = msg["audio_params"] as JObject;
            var rateToken = audio != null ? audio["sample_rate"] : null;
            if (rateToken != null && int.TryParse(rateToken.ToString(), out int rate) && rate >= 8000 && rate <= 48000)
                ServerSampleRate = rate;
            helloWait?.TrySetResult(true);
            int announced = ServerSampleRate;
            string helloLine = "已连上。会话号=" + (sessionId ?? "(空)") + "，下行采样率 " + announced;
            Debug.Log("[XiaozhiServer] " + helloLine);
            Post(() => Status = helloLine);
            return;
        }

        if (type == "tts")
        {
            string state = msg.Value<string>("state") ?? "";
            string line = msg.Value<string>("text");
            if (state == "start" || state == "sentence_start")
            {
                TtsActive = true;
                uplinkOpen = false;
            }
            if (state == "sentence_start" && !string.IsNullOrEmpty(line))
            {
                Debug.Log("[XiaozhiServer] " + line);
                Post(() =>
                {
                    if (reply.Length > 0) reply.Append('\n');
                    reply.Append(line);
                    PublishReply();
                });
            }
            else if (state == "stop")
            {
                TtsActive = false;
                bool resume = keepListening;
                Post(() =>
                {
                    FinishReply(null);
                    if (resume && keepListening)
                        _ = ResumeListening();
                });
            }
            return;
        }

        if (type == "llm")
        {
            string line = msg.Value<string>("text");
            string emotion = msg.Value<string>("emotion");
            if (!string.IsNullOrEmpty(emotion))
                LastEmotion = emotion;
            Post(() =>
            {
                if (!string.IsNullOrEmpty(line))
                {
                    if (reply.Length > 0) reply.Append('\n');
                    reply.Append(line);
                    PublishReply();
                }
                if (!string.IsNullOrEmpty(emotion))
                    LastEmotion = emotion;
            });
            return;
        }

        if (type == "stt")
        {
            string heard = FirstText(msg, "text", "content", "result");
            if (string.IsNullOrWhiteSpace(heard)) return;
            string line = heard.Trim();
            bool duringReply = TtsActive;
            Post(() => AcceptHeard(line, duringReply));
            return;
        }

        Post(() => Status = "收到未处理消息，类型=" + type);
    }

    public void AcceptHeard(string line, bool duringReply)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        line = line.Trim();
        if (duringReply)
        {
            Debug.Log("[XiaozhiServer] 回话还在播放，这段识别不改动作，也不覆盖刚才听到的话：" + line);
            return;
        }
        Debug.Log("[XiaozhiServer] 识别「" + line + "」");
        HeardText = line;
        reply.Clear();
        appLine = "";
        if (XiaozhiApps.TryOpen(line, out string note))
            appLine = note ?? "";
        string motion = XiaozhiMotion.Apply(line);
        Debug.Log("[XiaozhiMotion] " + motion);
        PublishReply();
    }

    void PublishReply()
    {
        if (string.IsNullOrEmpty(appLine))
            ReplyText = reply.ToString();
        else if (reply.Length == 0)
            ReplyText = appLine;
        else
            ReplyText = appLine + "\n" + reply;
        pendingPartial?.Invoke(ReplyText);
    }

    void FinishReply(string error)
    {
        replyDeadline = 0f;
        var done = pendingDone;
        var fail = pendingError;
        pendingPartial = null;
        pendingDone = null;
        pendingError = null;
        if (!string.IsNullOrEmpty(error))
        {
            Status = error;
            fail?.Invoke(error);
        }
        else if (reply.Length == 0 && OpusPackets == 0)
        {
            Status = "对话结束，但没有收到可显示的文本，也没有收到语音包。";
            fail?.Invoke(Status);
        }
        else if (reply.Length == 0)
        {
            Status = "收到语音回复。";
        }
        done?.Invoke();
    }

    void CloseSocket()
    {
        try { cts?.Cancel(); } catch { }
        try { socket?.Abort(); } catch { }
        try { socket?.Dispose(); } catch { }
        socket = null;
        cts = null;
        HelloReceived = false;
        sessionId = null;
        openUrl = null;
        TtsActive = false;
        uplinkOpen = false;
        if (listenState == 2)
        {
            Interlocked.Exchange(ref listenState, 0);
            nextListenAttempt = Time.unscaledTime + 2f;
        }
        helloWait?.TrySetResult(false);
    }

    void Post(Action action)
    {
        if (action != null) main.Enqueue(action);
    }

    static string FirstText(JObject msg, params string[] keys)
    {
        if (msg == null || keys == null) return null;
        for (int i = 0; i < keys.Length; i++)
        {
            var token = msg[keys[i]];
            if (token == null || token.Type == JTokenType.Null) continue;
            string value = token.Type == JTokenType.String ? token.Value<string>() : token.ToString();
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }

    static bool LooksLikeWebSocket(string url, out string why)
    {
        why = null;
        if (string.IsNullOrWhiteSpace(url))
        {
            why = "缺少小智服务地址。在设置里填写 ws:// 或 wss:// 开头的地址。";
            return false;
        }
        if (!url.StartsWith("ws://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
        {
            why = "地址要以 ws:// 或 wss:// 开头。当前填的是：" + url;
            return false;
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out _))
        {
            why = "这个地址无法解析：" + url;
            return false;
        }
        return true;
    }

    static string ToDeviceId(string seed)
    {
        if (string.IsNullOrEmpty(seed)) seed = Guid.NewGuid().ToString("N");
        var hex = new StringBuilder();
        foreach (char c in seed)
        {
            if (Uri.IsHexDigit(c)) hex.Append(char.ToLowerInvariant(c));
            if (hex.Length >= 12) break;
        }
        while (hex.Length < 12) hex.Append('0');
        var raw = hex.ToString(0, 12);
        return raw.Substring(0, 2) + ":" + raw.Substring(2, 2) + ":" + raw.Substring(4, 2) + ":" +
               raw.Substring(6, 2) + ":" + raw.Substring(8, 2) + ":" + raw.Substring(10, 2);
    }

    static string Describe(Exception e)
    {
        if (e == null) return "未知错误";
        var msg = e.GetBaseException().Message;
        return string.IsNullOrWhiteSpace(msg) ? e.GetType().Name : msg;
    }

    static string Trim(string value, int max)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= max) return value;
        return value.Substring(0, max);
    }
}

public static class XiaozhiMotion
{
    static readonly string[] StopPhrases = { "停止跳舞", "别跳了", "不要跳", "别跳", "停下", "停止", "停一下" };
    static readonly string[] IdlePhrases = { "待机", "站好", "休息", "发呆" };
    static readonly string[] DancePhrases = { "跳一支舞", "跳一段舞", "跳支舞", "跳只舞", "跳个舞", "跳舞", "舞蹈" };

    public enum Kind { None, Dance, Idle, Stop, WalkLeft, WalkRight, RunLeft, RunRight, Run }

    public static Kind Match(string heard)
    {
        string text = Compact(heard);
        if (text.Length == 0) return Kind.None;
        if (Has(text, StopPhrases)) return Kind.Stop;
        if (Has(text, IdlePhrases)) return Kind.Idle;
        if (Has(text, DancePhrases) || JumpThenDance(text)) return Kind.Dance;

        bool run = text.Contains("跑");
        int leftAt = FirstIndex(text, "向左", "左走", "往左");
        int rightAt = FirstIndex(text, "向右", "右走", "往右");
        if (leftAt < 0 && text.Contains("左") && (text.Contains("走") || run)) leftAt = text.IndexOf("左", StringComparison.Ordinal);
        if (rightAt < 0 && text.Contains("右") && (text.Contains("走") || run)) rightAt = text.IndexOf("右", StringComparison.Ordinal);
        bool left = leftAt >= 0;
        bool right = rightAt >= 0;
        if (left && right)
        {
            if (leftAt <= rightAt) right = false;
            else left = false;
        }
        if (run && left) return Kind.RunLeft;
        if (run && right) return Kind.RunRight;
        if (run) return Kind.Run;
        if (left) return Kind.WalkLeft;
        if (right) return Kind.WalkRight;
        return Kind.None;
    }

    public static string Apply(string heard)
    {
        string shown = string.IsNullOrWhiteSpace(heard) ? "" : heard.Trim();
        Kind kind = Match(shown);
        if (kind == Kind.None)
            return "听到「" + shown + "」。没有对应动作。可以说：跳舞、跳支舞、跳个舞、待机、停止、左走、右走、跑步。";

        if (kind == Kind.WalkLeft || kind == Kind.WalkRight || kind == Kind.Run || kind == Kind.RunLeft || kind == Kind.RunRight)
            return ApplyLocomotion(shown, kind);

        int moved = 0;
        var avatars = Resources.FindObjectsOfTypeAll<AvatarAnimatorController>();
        for (int i = 0; i < avatars.Length; i++)
        {
            var avatar = avatars[i];
            if (!InScene(avatar) || !avatar.gameObject.activeInHierarchy) continue;
            bool ok = kind == Kind.Dance ? avatar.VoiceDance() : kind == Kind.Idle ? avatar.VoiceIdle() : avatar.VoiceStop();
            if (ok) moved++;
        }

        if (moved == 0)
            return "听到「" + shown + "」。场景里没有找到角色，动作没有执行。";

        AvatarLocomotionController.VoiceHaltAll();

        int stoppedPacks = 0;
        var dances = Resources.FindObjectsOfTypeAll<CustomDancePlayer.AvatarDanceHandler>();
        for (int i = 0; i < dances.Length; i++)
        {
            var dance = dances[i];
            if (!InScene(dance) || !dance.IsPlaying) continue;
            dance.StopPlay();
            stoppedPacks++;
        }

        if (kind == Kind.Dance)
            return stoppedPacks > 0
                ? "听到「" + shown + "」。角色开始跳舞，并停掉正在播放的舞蹈包。"
                : "听到「" + shown + "」。角色开始跳舞。";
        if (kind == Kind.Idle)
            return stoppedPacks > 0
                ? "听到「" + shown + "」。角色回到待机，并停掉正在播放的舞蹈包。"
                : "听到「" + shown + "」。角色回到待机。";
        return stoppedPacks > 0
            ? "听到「" + shown + "」。角色已停止，并停掉正在播放的舞蹈包。"
            : "听到「" + shown + "」。角色已停止。";
    }

    static string ApplyLocomotion(string shown, Kind kind)
    {
        int moved = 0;
        var avatars = Resources.FindObjectsOfTypeAll<AvatarAnimatorController>();
        for (int i = 0; i < avatars.Length; i++)
        {
            var avatar = avatars[i];
            if (!InScene(avatar)) continue;
            if (avatar.VoiceIdle()) moved++;
        }
        if (moved == 0)
            return "听到「" + shown + "」。场景里没有找到角色，动作没有执行。";

        int stoppedPacks = StopDancePacks();
        bool run = kind == Kind.Run || kind == Kind.RunLeft || kind == Kind.RunRight;
        int dir = kind == Kind.WalkLeft || kind == Kind.RunLeft ? -1 : kind == Kind.WalkRight || kind == Kind.RunRight ? 1 : 0;
        int resolved = AvatarLocomotionController.VoiceMoveAll(dir, run);
        if (resolved == 0)
            return "听到「" + shown + "」。场景里没有找到角色，动作没有执行。";

        string way = resolved < 0 ? "向左" : "向右";
        string action = run ? "跑" : "走";
        string pack = stoppedPacks > 0 ? "，并停掉正在播放的舞蹈包" : "";
        return "听到「" + shown + "」。角色" + way + action + pack + "。";
    }

    static int StopDancePacks()
    {
        int stoppedPacks = 0;
        var dances = Resources.FindObjectsOfTypeAll<CustomDancePlayer.AvatarDanceHandler>();
        for (int i = 0; i < dances.Length; i++)
        {
            var dance = dances[i];
            if (!InScene(dance) || !dance.IsPlaying) continue;
            dance.StopPlay();
            stoppedPacks++;
        }
        return stoppedPacks;
    }

    static int FirstIndex(string text, params string[] phrases)
    {
        int best = -1;
        for (int i = 0; i < phrases.Length; i++)
        {
            int at = text.IndexOf(phrases[i], StringComparison.Ordinal);
            if (at >= 0 && (best < 0 || at < best)) best = at;
        }
        return best;
    }

    static bool JumpThenDance(string text)
    {
        int from = 0;
        while (from < text.Length)
        {
            int jump = text.IndexOf('跳', from);
            if (jump < 0) return false;
            int dance = text.IndexOf('舞', jump + 1);
            if (dance >= 0 && dance - jump - 1 <= 3) return true;
            from = jump + 1;
        }
        return false;
    }

    static bool Has(string text, string[] phrases)
    {
        for (int i = 0; i < phrases.Length; i++)
            if (text.Contains(phrases[i])) return true;
        return false;
    }

    static string Compact(string heard)
    {
        if (string.IsNullOrWhiteSpace(heard)) return "";
        var sb = new StringBuilder();
        foreach (char c in heard.Trim())
        {
            if (char.IsWhiteSpace(c)) continue;
            if (c == '，' || c == '。' || c == '！' || c == '？' || c == ',' || c == '.' || c == '!' || c == '?' || c == '、' || c == '～' || c == '~')
                continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    static bool InScene(Component component)
    {
        if (component == null) return false;
        if (!component.gameObject.scene.IsValid()) return false;
        if (component.hideFlags == HideFlags.HideInHierarchy) return false;
        return true;
    }
}
