using System;
using System.Text.RegularExpressions;
using UnityEngine;

[CreateAssetMenu(menuName = "Cat Quest/Account Connection", fileName = "AccountConnectionConfig")]
public sealed class AccountConnectionConfig : ScriptableObject
{
    public string firebaseProjectId;
    public string firebaseApiKey;
    public string googleDesktopClientId;
    [Tooltip("Optional desktop OAuth client secret only. Never a service-account or web-server secret.")]
    public string googleDesktopClientSecret;
    [Tooltip("Web OAuth client ID used as the audience of Android and iOS ID tokens. No web client secret.")]
    public string googleWebClientId;
    [Tooltip("iOS OAuth client ID registered for the player bundle identifier.")]
    public string googleIosClientId;

    public string IosScheme => "com.googleusercontent.apps."+(googleIosClientId??"").Split('.')[0];
    static bool Client(string id) => id!=null && Regex.IsMatch(id,"^[a-zA-Z0-9_-]+[.]apps[.]googleusercontent[.]com$");

    bool ValidPlatformClient
    {
        get {
#if UNITY_ANDROID && !UNITY_EDITOR
            return Client(googleWebClientId);
#elif UNITY_IOS && !UNITY_EDITOR
            return Client(googleIosClientId) && Client(googleWebClientId);
#else
            return Client(googleDesktopClientId);
#endif
        }
    }

    public bool IsConfigured => ConfigurationError == null;
    public string ConfigurationError
    {
        get
        {
            if (string.IsNullOrWhiteSpace(firebaseProjectId) || string.IsNullOrWhiteSpace(firebaseApiKey) ||
                !ValidPlatformClient)
                return "Google sign-in is not available yet. Local tasks and progress remain available.";
            if (!Regex.IsMatch(firebaseProjectId, "^[a-z][a-z0-9-]{4,28}[a-z0-9]$") ||
                !Regex.IsMatch(firebaseApiKey, "^[A-Za-z0-9_-]+$"))
                return "Google sign-in is unavailable in this build. Local tasks and progress remain available.";
            return null;
        }
    }
}
