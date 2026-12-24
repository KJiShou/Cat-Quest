using System;
using System.Collections;
using CatQuest.Updates;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

// Reuse the authored Settings row. Android handles installation and signature checks.
public sealed class AndroidUpdateButton : MonoBehaviour
{
    [Serializable] sealed class Asset { public string name; }
    [Serializable] sealed class Release { public string tag_name; public Asset[] assets; }
    const string Latest = "https://api.github.com/repos/KJiShou/Cat-Quest/releases/latest";
    Button button;
    TMP_Text label;
    string download;

    public void Bind(Button target, TMP_Text text)
    {
        button = target;
        label = text;
        button.onClick.AddListener(Activate);
        ResetLabel();
    }

    void ResetLabel()
    {
        download = null;
        label.text = "Check updates  ·  v" + Application.version;
        button.interactable = true;
    }

    void OnDisable()
    {
        StopAllCoroutines();
        if (button && label) ResetLabel();
    }

    void Activate()
    {
        if (download != null) Application.OpenURL(download);
        else StartCoroutine(Check());
    }

    IEnumerator Check()
    {
        button.interactable = false;
        label.text = "Checking for updates...";
        using var request = UnityWebRequest.Get(Latest);
        request.timeout = 15;
        request.redirectLimit = 0;
        request.SetRequestHeader("Cache-Control", "no-cache");
        yield return request.SendWebRequest();
        button.interactable = true;
        label.text = "Check failed · Retry";
        if (request.result != UnityWebRequest.Result.Success) yield break;
        try
        {
            label.text = Describe(request.downloadHandler.text, Application.version, out download);
        }
        catch (Exception error)
        {
            Debug.LogWarning("Android update check: " + error.GetType().Name);
        }
    }

    internal static string Describe(string json, string installed, out string url)
    {
        url = null;
        var release = JsonUtility.FromJson<Release>(json);
        if (release?.tag_name == null || !release.tag_name.StartsWith("v", StringComparison.Ordinal))
            throw new FormatException();
        var version = release.tag_name.Substring(1);
        var parsed = UpdateRules.VersionOf(version);
        if (parsed.ToString(3) != version) throw new FormatException();
        if (!UpdateRules.IsNewer(version, installed)) return "Up to date · v" + installed;
        var file = "CatQuest-" + version + "-android-arm64.apk";
        if (release.assets == null || !Array.Exists(release.assets, a => a?.name == file))
            return "APK pending · Retry";
        url = UpdateRules.Repository + "/releases/download/v" + version + "/" + file;
        return "Download v" + version + " · APK";
    }
}