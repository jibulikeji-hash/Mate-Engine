using System;
using System.Collections;
using System.IO;
using Concentus.Enums;
using Concentus.Structs;
using UnityEngine;

[DefaultExecutionOrder(-100)]
public class XiaozhiVoice : MonoBehaviour
{
    const int MicRate = 16000;
    const int FrameSamples = 960;
    const KeyCode TalkKey = KeyCode.V;

    OpusEncoder encoder;
    OpusDecoder decoder;
    int decoderRate;
    AudioSource speaker;
    AudioClip speakerClip;
    float[] ring;
    int ringRead;
    int ringWrite;
    int ringCount;
    readonly object audioLock = new object();

    string micDevice;
    AudioClip micClip;
    int micPos;
    bool micOn;
    bool holding;
    readonly float[] micFrame = new float[FrameSamples];
    readonly short[] micPcm = new short[FrameSamples];
    readonly byte[] opusPacket = new byte[400];
    readonly float[] decoded = new float[5760];

    const string MouthShotPath = "/cursor/stores/self/docs/mate-engine-xiaozhi-mouth-open.png";

    float mouth;
    float mouthPeak;
    float shotPeak;
    bool shotQueued;
    bool mouthWasOpen;
    bool probeSent;
    bool loggedDownlink;
    float traceUntil;
    float nextEnvLog;
    float emotionUntil;
    string shownEmotion = "";
    bool drivingTalk;
    GameObject cachedModel;
    UniversalBlendshapes face;
    Animator avatar;
    bool hasTalking;
    float nextAvatarScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var host = XiaozhiClient.Instance != null ? XiaozhiClient.Instance.gameObject : null;
        if (host == null)
        {
            host = new GameObject(nameof(XiaozhiVoice));
            DontDestroyOnLoad(host);
        }
        if (host.GetComponent<XiaozhiVoice>() == null)
            host.AddComponent<XiaozhiVoice>();
    }

    void Awake()
    {
        speaker = gameObject.AddComponent<AudioSource>();
        speaker.playOnAwake = false;
        speaker.loop = true;
        speaker.spatialBlend = 0f;
    }

    void OnDestroy()
    {
        StopMic();
        if (speakerClip != null) Destroy(speakerClip);
    }

    void Update()
    {
        var client = XiaozhiClient.Instance;
        if (client == null || !XiaozhiClient.IsEnabled())
        {
            if (holding)
            {
                holding = false;
                StopMic();
                client?.EndHoldToTalk();
            }
            ReleaseCharacter();
            return;
        }

        bool want = Input.GetKey(TalkKey) && !client.TtsActive;
        if (want && !holding)
        {
            holding = true;
            client.BeginHoldToTalk();
        }
        if (want && client.ListenOpen)
        {
            try
            {
                if (!PumpMic(client))
                {
                    holding = false;
                    client.EndHoldToTalk();
                }
            }
            catch (Exception e)
            {
                StopMic();
                holding = false;
                client.EndHoldToTalk();
                client.Status = "读麦克风或编码失败：" + e.Message;
            }
        }
        if (!want && holding)
        {
            holding = false;
            StopMic();
            client.EndHoldToTalk();
        }

        DrainDownlink(client);
        DriveCharacter(client);
    }

    bool PumpMic(XiaozhiClient client)
    {
        if (!micOn && !StartMic(client))
            return false;
        if (micClip == null || encoder == null)
            return false;

        while (AvailableMicSamples() >= FrameSamples)
        {
            ReadMicFrame(micFrame);
            for (int i = 0; i < FrameSamples; i++)
            {
                float s = Mathf.Clamp(micFrame[i], -1f, 1f);
                micPcm[i] = (short)Mathf.RoundToInt(s * 32767f);
            }
            int length = encoder.Encode(micPcm, 0, FrameSamples, opusPacket, 0, opusPacket.Length);
            if (length > 0)
                client.SendOpusFrame(opusPacket, length);
        }
        return true;
    }

    bool StartMic(XiaozhiClient client)
    {
        if (Microphone.devices == null || Microphone.devices.Length == 0)
        {
            client.Status = "没有找到麦克风，不能把语音发给小智。";
            return false;
        }
        micDevice = Microphone.devices[0];
        micClip = Microphone.Start(micDevice, true, 1, MicRate);
        micPos = 0;
        encoder = new OpusEncoder(MicRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
        encoder.Bitrate = 24000;
        micOn = micClip != null;
        return micOn;
    }

    void StopMic()
    {
        if (!string.IsNullOrEmpty(micDevice) && Microphone.IsRecording(micDevice))
            Microphone.End(micDevice);
        micClip = null;
        micOn = false;
        encoder = null;
        micPos = 0;
    }

    int AvailableMicSamples()
    {
        if (micClip == null || string.IsNullOrEmpty(micDevice)) return 0;
        int pos = Microphone.GetPosition(micDevice);
        if (pos < 0 || pos == micPos) return 0;
        if (pos > micPos) return pos - micPos;
        return micClip.samples - micPos + pos;
    }

    void ReadMicFrame(float[] dst)
    {
        int first = Mathf.Min(dst.Length, micClip.samples - micPos);
        if (first == dst.Length)
        {
            micClip.GetData(dst, micPos);
            micPos += dst.Length;
            if (micPos >= micClip.samples) micPos = 0;
            return;
        }
        var head = new float[first];
        var tail = new float[dst.Length - first];
        micClip.GetData(head, micPos);
        micClip.GetData(tail, 0);
        Array.Copy(head, 0, dst, 0, first);
        Array.Copy(tail, 0, dst, first, tail.Length);
        micPos = tail.Length;
    }

    void DrainDownlink(XiaozhiClient client)
    {
        int played = 0;
        float energy = 0f;
        while (client.DownlinkOpus.TryDequeue(out var packet))
        {
            if (packet == null || packet.Length == 0) continue;
            int samples = DecodePacket(client, packet);
            if (samples <= 0) continue;
            EnqueuePlayback(decoded, samples);
            for (int i = 0; i < samples; i++)
                energy += decoded[i] * decoded[i];
            played += samples;
        }
        if (played > 0 && !loggedDownlink)
        {
            loggedDownlink = true;
            float rms = Mathf.Sqrt(energy / played);
            Debug.Log("[XiaozhiMouth] downlink samples=" + played + " rms=" + rms.ToString("0.000") + " face=" + (face != null));
        }
    }

    void PeekLevel(out float rms, out float peak)
    {
        rms = 0f;
        peak = 0f;
        lock (audioLock)
        {
            if (ring == null || ringCount <= 0) return;
            int n = ringCount < 480 ? ringCount : 480;
            double energy = 0;
            int idx = ringRead;
            for (int i = 0; i < n; i++)
            {
                float s = ring[idx];
                float abs = s < 0f ? -s : s;
                if (abs > peak) peak = abs;
                energy += s * s;
                idx++;
                if (idx >= ring.Length) idx = 0;
            }
            rms = (float)Math.Sqrt(energy / n);
        }
    }

    void FollowVolume(bool receiving)
    {
        PeekLevel(out float rms, out float peak);
        float target = 0f;
        if (receiving)
            target = Mathf.Clamp01(Mathf.Max(rms * 16f, peak * 2.6f));
        mouth = Mathf.Lerp(mouth, target, 0.72f);
        if (Time.unscaledTime >= nextEnvLog && (mouth > 0.03f || target > 0.03f))
        {
            nextEnvLog = Time.unscaledTime + 0.12f;
            Debug.Log("[XiaozhiMouth] env rms=" + rms.ToString("0.000") + " peak=" + peak.ToString("0.000") + " A=" + mouth.ToString("0.000"));
        }
    }

    int DecodePacket(XiaozhiClient client, byte[] packet)
    {
        int preferred = client.ServerSampleRate;
        if (preferred < 8000 || preferred > 48000) preferred = 24000;
        int[] rates = { preferred, decoderRate, 24000, 16000, 48000 };
        for (int i = 0; i < rates.Length; i++)
        {
            int rate = rates[i];
            if (rate < 8000 || rate > 48000) continue;
            if (decoder != null && rate == decoderRate && i > 0) continue;
            try
            {
                EnsureDecoder(rate);
                return decoder.Decode(packet, 0, packet.Length, decoded, 0, decoded.Length, false);
            }
            catch (Exception)
            {
                decoder = null;
                decoderRate = 0;
            }
        }
        return 0;
    }

    void EnsureDecoder(int rate)
    {
        if (decoder != null && decoderRate == rate && speakerClip != null)
            return;
        decoder = new OpusDecoder(rate, 1);
        decoderRate = rate;
        lock (audioLock)
        {
            ring = new float[rate * 3];
            ringRead = 0;
            ringWrite = 0;
            ringCount = 0;
        }
        if (speaker.isPlaying) speaker.Stop();
        if (speakerClip != null) Destroy(speakerClip);
        speakerClip = AudioClip.Create("XiaozhiTts", rate, 1, rate, true, OnSpeakerRead);
        speaker.clip = speakerClip;
        speaker.Play();
    }

    void EnqueuePlayback(float[] src, int count)
    {
        lock (audioLock)
        {
            if (ring == null) return;
            for (int i = 0; i < count; i++)
            {
                ring[ringWrite] = src[i];
                ringWrite++;
                if (ringWrite >= ring.Length) ringWrite = 0;
                if (ringCount < ring.Length) ringCount++;
                else
                {
                    ringRead++;
                    if (ringRead >= ring.Length) ringRead = 0;
                }
            }
        }
    }

    void OnSpeakerRead(float[] data)
    {
        lock (audioLock)
        {
            for (int i = 0; i < data.Length; i++)
            {
                if (ring != null && ringCount > 0)
                {
                    data[i] = ring[ringRead];
                    ringRead++;
                    if (ringRead >= ring.Length) ringRead = 0;
                    ringCount--;
                }
                else
                {
                    data[i] = 0f;
                }
            }
        }
    }

    void DriveCharacter(XiaozhiClient client)
    {
        if (Time.unscaledTime >= nextAvatarScan)
        {
            nextAvatarScan = Time.unscaledTime + 1f;
            RefreshAvatar();
        }

        int buffered;
        lock (audioLock) buffered = ringCount;
        bool receiving = client.TtsActive || buffered > 0;
        FollowVolume(receiving);
        bool talking = receiving || mouth > 0.02f;
        if (talking) traceUntil = Time.unscaledTime + 0.4f;
        NoteMouth(talking);
        if (face != null && mouth > shotPeak + 0.02f && mouth >= 0.35f)
        {
            shotPeak = mouth;
            if (!shotQueued)
            {
                shotQueued = true;
                StartCoroutine(ShootPeak());
            }
        }
        MaybeProbe(client);

        string emotion = client.LastEmotion ?? "";
        if (!string.Equals(emotion, shownEmotion, StringComparison.Ordinal))
        {
            shownEmotion = emotion;
            emotionUntil = string.IsNullOrEmpty(emotion) ? 0f : Time.unscaledTime + 2.5f;
            ApplyEmotion(emotion);
        }
        else if (emotionUntil > 0f && Time.unscaledTime > emotionUntil)
        {
            emotionUntil = 0f;
            ClearEmotion();
        }

        if (talking)
        {
            SetTalking(true);
            drivingTalk = true;
        }
        else if (drivingTalk)
        {
            SetTalking(false);
            drivingTalk = false;
            if (face != null) face.A = 0f;
        }
    }

    void LateUpdate()
    {
        if (face == null) return;
        bool hold = Time.unscaledTime < traceUntil;
        UniversalBlendshapes.TraceA = hold || mouth > 0.02f;
        if (hold || mouth > 0f)
            face.A = mouth;
    }

    IEnumerator ShootPeak()
    {
        yield return new WaitForEndOfFrame();
        float shown = face != null ? face.A : mouth;
        try
        {
            int bytes = WriteHeadShot();
            Debug.Log("[XiaozhiMouth] shot A=" + shown.ToString("0.000") + " bytes=" + bytes);
        }
        catch (Exception e)
        {
            Debug.Log("[XiaozhiMouth] shot failed " + e.GetType().Name + " " + e.Message);
        }
        shotQueued = false;
    }

    int WriteHeadShot()
    {
        Transform head = null;
        if (avatar != null && avatar.isHuman)
            head = avatar.GetBoneTransform(HumanBodyBones.Head);
        if (head == null)
            throw new InvalidOperationException("no head bone");
        Camera src = null;
        float best = 50f;
        var cams = Camera.allCameras;
        for (int i = 0; i < cams.Length; i++)
        {
            var c = cams[i];
            if (c == null || !c.enabled || c.targetTexture != null) continue;
            float ang = Vector3.Angle(c.transform.forward, head.position - c.transform.position);
            if (ang < best)
            {
                best = ang;
                src = c;
            }
        }
        var rt = new RenderTexture(768, 768, 24);
        var go = new GameObject("XiaozhiMouthCam");
        var cam = go.AddComponent<Camera>();
        if (src != null) cam.CopyFrom(src);
        cam.enabled = false;
        cam.targetTexture = rt;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.45f, 0.85f, 1f);
        Vector3 aim = head.position + Vector3.up * 0.05f;
        Vector3 from = src != null ? src.transform.position : aim - head.forward;
        Vector3 back = from - aim;
        if (back.sqrMagnitude < 0.0001f) back = -head.forward;
        cam.orthographic = false;
        cam.transform.position = aim + back.normalized * 0.75f;
        cam.transform.LookAt(aim, Vector3.up);
        cam.fieldOfView = 26f;
        cam.nearClipPlane = 0.05f;
        Debug.Log("[XiaozhiMouth] camDist=" + Vector3.Distance(cam.transform.position, head.position).ToString("0.00") + " ortho=" + cam.orthographic);
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        byte[] png = tex.EncodeToPNG();
        File.WriteAllBytes(MouthShotPath, png);
        Destroy(tex);
        Destroy(go);
        rt.Release();
        Destroy(rt);
        return png.Length;
    }

    void NoteMouth(bool talking)
    {
        float applied = face != null ? face.A : mouth;
        if (!mouthWasOpen && applied >= 0.05f)
        {
            mouthWasOpen = true;
            mouthPeak = applied;
            Debug.Log("[XiaozhiMouth] setA open " + applied.ToString("0.000"));
        }
        else if (mouthWasOpen)
        {
            if (applied > mouthPeak) mouthPeak = applied;
            if (applied < 0.02f && !talking)
            {
                Debug.Log("[XiaozhiMouth] setA close peak=" + mouthPeak.ToString("0.000"));
                mouthWasOpen = false;
                mouthPeak = 0f;
            }
        }
    }

    void MaybeProbe(XiaozhiClient client)
    {
        if (probeSent) return;
        string say = Environment.GetEnvironmentVariable("MATE_XIAOZHI_SAY");
        if (string.IsNullOrEmpty(say)) return;
        if (face == null && Time.unscaledTime < 40f) return;
        if (!XiaozhiClient.IsEnabled()) return;
        probeSent = true;
        Debug.Log("[XiaozhiMouth] send \"" + say + "\" face=" + (face != null));
        client.TrySendChat(say, null, null, null);
    }

    void ReleaseCharacter()
    {
        mouth = 0f;
        if (drivingTalk)
        {
            SetTalking(false);
            drivingTalk = false;
            if (face != null) face.A = 0f;
        }
        if (emotionUntil > 0f)
        {
            emotionUntil = 0f;
            ClearEmotion();
        }
    }

    void RefreshAvatar()
    {
        GameObject model = null;
        var loaders = Resources.FindObjectsOfTypeAll<VRMLoader>();
        for (int i = 0; i < loaders.Length; i++)
        {
            var loader = loaders[i];
            if (loader == null || !loader.gameObject.scene.IsValid()) continue;
            model = loader.GetCurrentModel();
            if (model != null) break;
        }
        if (model == cachedModel && face != null) return;
        cachedModel = model;
        face = null;
        avatar = null;
        hasTalking = false;
        if (model == null)
            model = FindActiveNamed("CustomVRM(Clone)");
        if (model == null)
            model = FindActiveNamed("VRMModel");
        if (model == null) return;
        face = model.GetComponent<UniversalBlendshapes>();
        if (face == null) face = model.GetComponentInChildren<UniversalBlendshapes>(true);
        if (face == null)
        {
            var proxy = model.GetComponent<VRM.VRMBlendShapeProxy>();
            if (proxy == null) proxy = model.GetComponentInChildren<VRM.VRMBlendShapeProxy>(true);
            var host = proxy != null ? proxy.gameObject : model;
            face = host.GetComponent<UniversalBlendshapes>();
            if (face == null) face = host.AddComponent<UniversalBlendshapes>();
        }
        avatar = model.GetComponent<Animator>();
        if (avatar == null) avatar = model.GetComponentInChildren<Animator>(true);
        if (avatar == null) return;
        var parameters = avatar.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].name == "isTalking" && parameters[i].type == AnimatorControllerParameterType.Bool)
            {
                hasTalking = true;
                break;
            }
        }
    }

    static GameObject FindActiveNamed(string name)
    {
        var transforms = Resources.FindObjectsOfTypeAll<Transform>();
        for (int i = 0; i < transforms.Length; i++)
        {
            var t = transforms[i];
            if (t == null || t.name != name) continue;
            if (!t.gameObject.scene.IsValid() || !t.gameObject.activeInHierarchy) continue;
            return t.gameObject;
        }
        return null;
    }

    void ApplyEmotion(string raw)
    {
        if (face == null) return;
        ClearEmotion();
        string emotion = (raw ?? "").ToLowerInvariant();
        if (emotion.Contains("happy") || emotion.Contains("laugh") || emotion.Contains("smile") || emotion.Contains("joy"))
            face.Joy = 0.8f;
        else if (emotion.Contains("angry") || emotion.Contains("anger"))
            face.Angry = 0.8f;
        else if (emotion.Contains("sad") || emotion.Contains("cry"))
            face.Sorrow = 0.8f;
        else if (emotion.Contains("relax") || emotion.Contains("fun"))
            face.Fun = 0.6f;
    }

    void ClearEmotion()
    {
        if (face == null) return;
        face.Joy = 0f;
        face.Angry = 0f;
        face.Sorrow = 0f;
        face.Fun = 0f;
    }

    void SetTalking(bool talking)
    {
        if (!hasTalking || avatar == null) return;
        avatar.SetBool("isTalking", talking);
    }
}
