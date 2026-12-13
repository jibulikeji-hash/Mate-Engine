using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

public static class XiaozhiApps
{
    public static bool TryOpen(string heard, out string note)
    {
        note = null;
        if (string.IsNullOrWhiteSpace(heard)) return false;
        string cleaned = StripPunctuation(heard);
        int at = cleaned.IndexOf("打开", StringComparison.Ordinal);
        if (at < 0) return false;

        string name = TrimEdges(cleaned.Substring(at + 2).Trim());
        if (name.Length == 0)
        {
            note = "打开失败：没有说出要打开的程序。可以说：打开记事本、打开计算器、打开浏览器。";
            return true;
        }

        if (!IsWindows())
        {
            note = "打开失败：当前不是 Windows，不能在桌面启动「" + name + "」。";
            return true;
        }

        if (!Resolve(name, out string file, out string label, out string error))
        {
            note = error;
            return true;
        }

        try
        {
            var info = new ProcessStartInfo();
            info.FileName = file;
            info.UseShellExecute = true;
            info.WindowStyle = ProcessWindowStyle.Normal;
            if (File.Exists(file))
            {
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) info.WorkingDirectory = dir;
            }
            Process.Start(info);
            note = "已打开" + label + "。";
            return true;
        }
        catch (Exception e)
        {
            string why = e.GetBaseException().Message;
            if (string.IsNullOrWhiteSpace(why)) why = e.GetType().Name;
            note = "打开" + label + "失败：" + why;
            return true;
        }
    }

    static bool Resolve(string name, out string file, out string label, out string error)
    {
        file = null;
        label = name;
        error = null;
        string key = Compact(name);

        if (Is(key, "记事本", "notepad"))
        {
            file = "notepad.exe";
            label = "记事本";
            return true;
        }
        if (Is(key, "计算器", "calc"))
        {
            file = "calc.exe";
            label = "计算器";
            return true;
        }
        if (Is(key, "浏览器", "browser"))
        {
            file = "https://www.bing.com";
            label = "浏览器";
            return true;
        }

        string bestName = null;
        string bestTarget = null;
        bool exact = false;
        var data = SaveLoadHandler.Instance != null ? SaveLoadHandler.Instance.data : null;
        ForEachApp(data != null ? data.xiaozhiApps : "", (entryName, target) =>
        {
            string entryKey = Compact(entryName);
            if (entryKey.Length == 0) return;
            bool same = string.Equals(key, entryKey, StringComparison.OrdinalIgnoreCase);
            bool contains = !same && entryKey.Length >= 2 && key.IndexOf(entryKey, StringComparison.OrdinalIgnoreCase) >= 0;
            if (!same && !contains) return;
            if (exact && !same) return;
            if (same && !exact)
            {
                exact = true;
                bestName = entryName;
                bestTarget = target;
                return;
            }
            if (bestName == null || entryKey.Length > Compact(bestName).Length)
            {
                bestName = entryName;
                bestTarget = target;
            }
        });

        if (bestTarget != null)
        {
            if (IsAbsolutePath(bestTarget) && !File.Exists(bestTarget))
            {
                error = "打开" + bestName + "失败：找不到文件 " + bestTarget;
                return false;
            }
            file = bestTarget;
            label = bestName;
            return true;
        }

        if (LooksLikePath(name))
        {
            string path = name.Trim().Trim('"');
            if (!File.Exists(path))
            {
                error = "打开失败：找不到文件 " + path;
                return false;
            }
            file = path;
            label = Path.GetFileName(path);
            return true;
        }

        error = "打开失败：没有找到「" + name + "」。在设置里填写「名字=路径」，多个用分号隔开。";
        return false;
    }

    static bool Is(string key, string chinese, string english)
    {
        return key == chinese || string.Equals(key, english, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsWindows()
    {
        return Application.platform == RuntimePlatform.WindowsPlayer
            || Application.platform == RuntimePlatform.WindowsEditor;
    }

    static bool LooksLikePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        string text = value.Trim().Trim('"');
        if (IsAbsolutePath(text)) return true;
        if (text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return true;
        if (text.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static bool IsAbsolutePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        string text = value.Trim().Trim('"');
        if (text.IndexOf(":\\", StringComparison.Ordinal) >= 0) return true;
        return text.StartsWith("\\\\", StringComparison.Ordinal);
    }

    static void ForEachApp(string raw, Action<string, string> visit)
    {
        if (string.IsNullOrWhiteSpace(raw) || visit == null) return;
        string[] parts = raw.Split(new[] { ';', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i].Trim();
            int eq = part.IndexOf('=');
            if (eq < 0) eq = part.IndexOf('＝');
            if (eq <= 0 || eq >= part.Length - 1) continue;
            string entryName = part.Substring(0, eq).Trim();
            string target = part.Substring(eq + 1).Trim().Trim('"');
            if (entryName.Length == 0 || target.Length == 0) continue;
            visit(entryName, target);
        }
    }

    static string TrimEdges(string name)
    {
        string[] tails = { "一下", "软件", "程序", "吧", "啊", "呀" };
        string[] heads = { "一下", "个" };
        bool changed = true;
        while (changed && name.Length > 0)
        {
            changed = false;
            for (int i = 0; i < heads.Length; i++)
            {
                if (!name.StartsWith(heads[i], StringComparison.Ordinal)) continue;
                name = name.Substring(heads[i].Length).Trim();
                changed = true;
                break;
            }
            for (int i = 0; i < tails.Length; i++)
            {
                if (!name.EndsWith(tails[i], StringComparison.Ordinal)) continue;
                name = name.Substring(0, name.Length - tails[i].Length).Trim();
                changed = true;
                break;
            }
        }
        return name;
    }

    static string StripPunctuation(string heard)
    {
        var sb = new StringBuilder();
        foreach (char c in heard.Trim())
        {
            if (c == '，' || c == '。' || c == '！' || c == '？' || c == '、' || c == '～' || c == '~' || c == '!' || c == '?' || c == ',')
                continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    static string Compact(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var sb = new StringBuilder();
        foreach (char c in value.Trim())
        {
            if (char.IsWhiteSpace(c)) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }
}
