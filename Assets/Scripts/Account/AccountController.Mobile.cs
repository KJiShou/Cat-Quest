#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using System;
using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Scripting;

// The native UI returns only a Google ID token. The existing Firebase exchange
// verifies it and gives all four platforms the same Firebase identity.
public sealed partial class AccountController
{
    string pendingSignIn;
    string mobileReply;

    [Preserve]
    public void OnGoogleSignIn(string message)
    {
        if (pendingSignIn!=null && message!=null &&
            message.StartsWith(pendingSignIn+"|",StringComparison.Ordinal))
            mobileReply=message.Substring(pendingSignIn.Length+1);
    }

    IEnumerator NativeGoogleSignIn(Action<string> complete)
    {
        string request=Guid.NewGuid().ToString("N");
        string nonce=Guid.NewGuid().ToString("N");
        pendingSignIn=request;
        mobileReply=null;
        SetStatus("Choose a Google account to continue.");
        try {
#if UNITY_ANDROID
            using var login=new AndroidJavaClass("com.catquest.account.GoogleAccount");
            using var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity=unity.GetStatic<AndroidJavaObject>("currentActivity");
            login.CallStatic("signIn",activity,gameObject.name,request,configuration.googleWebClientId,nonce);
#elif UNITY_IOS
            Application.deepLinkActivated+=ReceiveGoogleUrl;
            CQGoogleStart(gameObject.name,request,nonce);
#endif
            double timeout=Time.realtimeSinceStartupAsDouble+180;
            while (mobileReply==null && pendingSignIn==request && Time.realtimeSinceStartupAsDouble<timeout)
                yield return null;
            if (pendingSignIn!=request) yield break;
            if (mobileReply=="cancel") SetStatus("Google sign-in cancelled.");
            else if (AccountRest.ValidGoogleToken(mobileReply,configuration.googleWebClientId,nonce))
                complete(mobileReply);
            else SetStatus("Google sign-in could not finish. Check your connection and try again.");
        } finally {
            if (pendingSignIn==request) CancelNativeLogin();
        }
    }

    void CancelNativeLogin()
    {
        if (pendingSignIn==null) return;
        string id=pendingSignIn;
        pendingSignIn=mobileReply=null;
#if UNITY_ANDROID
        try {
            using var login=new AndroidJavaClass("com.catquest.account.GoogleAccount");
            login.CallStatic("cancel",id);
        } catch(AndroidJavaException) { Debug.LogWarning("Google account picker was no longer available."); }
#elif UNITY_IOS
        Application.deepLinkActivated-=ReceiveGoogleUrl;
#endif
    }
#if UNITY_IOS
    [DllImport("__Internal")] static extern void CQGoogleStart(string recipient,string request,string nonce);
    [DllImport("__Internal")] static extern void CQGoogleUrl(string url);
    [DllImport("__Internal")] static extern void CQGoogleForget();
    void ReceiveGoogleUrl(string url)
    {
        var scheme=configuration.IosScheme;
        if(pendingSignIn!=null && url!=null && url.StartsWith(scheme+":",StringComparison.OrdinalIgnoreCase))
            CQGoogleUrl(url);
    }
#endif
}
#endif
