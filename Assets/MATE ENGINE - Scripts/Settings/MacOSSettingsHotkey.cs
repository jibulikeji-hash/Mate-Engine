using UnityEngine;
using UnityEngine.SceneManagement;

public class MacOSSettingsHotkey : MonoBehaviour
{
    const string SettingsObjectName = "SettingsMenuCanvas";
    GameObject settingsCanvas;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Application.platform != RuntimePlatform.OSXEditor &&
            Application.platform != RuntimePlatform.OSXPlayer)
            return;

        var host = new GameObject(nameof(MacOSSettingsHotkey));
        DontDestroyOnLoad(host);
        host.AddComponent<MacOSSettingsHotkey>();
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
    }

    void Update()
    {
        if (!Input.GetKeyDown(KeyCode.M)) return;
        var canvas = FindSettingsCanvas();
        if (canvas == null) return;
        canvas.SetActive(!canvas.activeSelf);
    }

    GameObject FindSettingsCanvas()
    {
        if (settingsCanvas != null) return settingsCanvas;

        var transforms = Resources.FindObjectsOfTypeAll<Transform>();
        for (int i = 0; i < transforms.Length; i++)
        {
            var t = transforms[i];
            if (t == null || t.name != SettingsObjectName) continue;
            if (!t.gameObject.scene.IsValid()) continue;
            if ((t.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0) continue;
            settingsCanvas = t.gameObject;
            return settingsCanvas;
        }
        return null;
    }
}
