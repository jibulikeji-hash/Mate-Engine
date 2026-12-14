using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class VoiceDanceProbe
{
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/MATE ENGINE - Scenes/Mate Engine Main.unity");
        var avatars = Object.FindObjectsByType<AvatarAnimatorController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        AvatarAnimatorController target = null;
        for (int i = 0; i < avatars.Length; i++)
        {
            if (avatars[i] != null && avatars[i].gameObject.name == "VRMModel")
            {
                target = avatars[i];
                break;
            }
        }
        if (target == null && avatars.Length > 0) target = avatars[0];
        if (target == null)
        {
            File.WriteAllText("/tmp/dance-probe-result.txt", "result=not-dancing\nreason=no avatar\n");
            EditorApplication.Exit(1);
            return;
        }

        var host = new GameObject("probe-client");
        var client = host.AddComponent<XiaozhiClient>();
        string before = target.VoiceStateLabel();
        client.AcceptHeard("你跳支舞", false);
        client.AcceptHeard("你先站好", true);
        var animator = target.GetComponent<Animator>();
        var update = typeof(AvatarAnimatorController).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int i = 0; i < 12; i++)
        {
            update?.Invoke(target, null);
            if (animator != null) animator.Update(0.2f);
        }
        string after = target.VoiceStateLabel();
        var sb = new StringBuilder();
        sb.Append("phrase=你跳支舞\n");
        sb.Append("heard=").Append(client.HeardText).Append('\n');
        sb.Append("before ").Append(before).Append('\n');
        sb.Append(target.gameObject.name).Append(' ').Append(after).Append('\n');
        bool dancing = after.Contains("state=Dance");
        sb.Append(dancing ? "result=dancing\n" : "result=not-dancing\n");
        File.WriteAllText("/tmp/dance-probe-result.txt", sb.ToString());
        Debug.Log("[DanceProbe]\n" + sb);
        EditorApplication.Exit(dancing ? 0 : 1);
    }
}
