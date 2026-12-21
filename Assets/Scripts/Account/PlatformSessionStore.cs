#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR || UNITY_STANDALONE_OSX && !UNITY_EDITOR || UNITY_EDITOR_OSX
using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

// Never fall back to a plaintext refresh token if the OS vault is unavailable.
internal static class PlatformSessionStore
{
    internal static AccountCredential Read(string target)
    {
        try {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var plugin=new AndroidJavaClass("com.catquest.account.GoogleAccount");
            using var context=Activity();
            string json=plugin.CallStatic<string>("load",context,target);
#else
            string json=Keychain.Read(target);
#endif
            if (string.IsNullOrEmpty(json)) return null;
            var value=JsonUtility.FromJson<AccountCredential>(json);
            return string.IsNullOrEmpty(value?.uid) || string.IsNullOrEmpty(value.refreshToken) ? null : value;
        }
        catch (Exception error) { Unavailable(error); return null; }
    }

    internal static bool Write(string target,AccountCredential credential)
    {
        try {
            string json=JsonUtility.ToJson(credential);
#if UNITY_ANDROID && !UNITY_EDITOR
            using var plugin=new AndroidJavaClass("com.catquest.account.GoogleAccount");
            using var context=Activity();
            return plugin.CallStatic<bool>("save",context,target,json);
#else
            return Keychain.Write(target,json);
#endif
        }
        catch (Exception error) { Unavailable(error); return false; }
    }

    internal static bool Delete(string target)
    {
        try {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var plugin=new AndroidJavaClass("com.catquest.account.GoogleAccount");
            using var context=Activity();
            return plugin.CallStatic<bool>("forget",context,target);
#else
            return Keychain.Delete(target);
#endif
        }
        catch (Exception error) { Unavailable(error); return false; }
    }

    static void Unavailable(Exception error)
    {
        Debug.LogWarning("Account credential storage unavailable ("+error.GetType().Name+").");
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaObject Activity()
    {
        using var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        return unity.GetStatic<AndroidJavaObject>("currentActivity");
    }
#else
    // Use the OS Keychain directly so that macOS builds produced on Windows
    // do not depend on an extra native bundle or the command-line security tool.
    static class Keychain
    {
        const string Security="/System/Library/Frameworks/Security.framework/Security";
        const string Core="/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        const string SystemLibrary="/usr/lib/libSystem.B.dylib";
        const int ItemMissing=-25300;
        const uint Utf8=0x08000100;
        [DllImport(SystemLibrary)] static extern IntPtr dlopen(string path,int flags);
        [DllImport(SystemLibrary)] static extern IntPtr dlsym(IntPtr handle,string name);
        [DllImport(Core)] static extern void CFRelease(IntPtr value);
        [DllImport(Core)] static extern IntPtr CFDictionaryCreateMutable(IntPtr allocator,IntPtr capacity,IntPtr keys,IntPtr values);
        [DllImport(Core)] static extern void CFDictionarySetValue(IntPtr dictionary,IntPtr key,IntPtr value);
        [DllImport(Core)] static extern IntPtr CFStringCreateWithCString(IntPtr allocator,string value,uint encoding);
        [DllImport(Core)] static extern IntPtr CFDataCreate(IntPtr allocator,byte[] data,IntPtr length);
        [DllImport(Core)] static extern IntPtr CFDataGetLength(IntPtr data);
        [DllImport(Core)] static extern IntPtr CFDataGetBytePtr(IntPtr data);
        [DllImport(Security)] static extern int SecItemCopyMatching(IntPtr query,out IntPtr result);
        [DllImport(Security)] static extern int SecItemAdd(IntPtr attributes,IntPtr result);
        [DllImport(Security)] static extern int SecItemUpdate(IntPtr query,IntPtr attributes);
        [DllImport(Security)] static extern int SecItemDelete(IntPtr query);
        static readonly IntPtr security=dlopen(Security,1);
        static readonly IntPtr core=dlopen(Core,1);

        static IntPtr Symbol(string name)
        {
            var handle=name.StartsWith("kCF",StringComparison.Ordinal)?core:security;
            if (handle==IntPtr.Zero) throw new DllNotFoundException();
            var address=dlsym(handle,name);
            if (address==IntPtr.Zero) throw new EntryPointNotFoundException(name);
            return Marshal.ReadIntPtr(address);
        }
        static IntPtr Dictionary() => CFDictionaryCreateMutable(IntPtr.Zero,IntPtr.Zero,
            dlsym(core,"kCFTypeDictionaryKeyCallBacks"),dlsym(core,"kCFTypeDictionaryValueCallBacks"));

        static void Set(IntPtr q,string key,IntPtr value)
        {
            if(value==IntPtr.Zero || q==IntPtr.Zero) throw new InvalidOperationException("Keychain item unavailable.");
            CFDictionarySetValue(q,Symbol(key),value);
        }
        static void Text(IntPtr q,string key,string value)
        {
            IntPtr text=CFStringCreateWithCString(IntPtr.Zero,value,Utf8);
            try { Set(q,key,text); }
            finally { if (text!=IntPtr.Zero) CFRelease(text); }
        }
        static IntPtr Query(string target)
        {
            IntPtr q=Dictionary();
            try {
                Set(q,"kSecClass",Symbol("kSecClassGenericPassword"));
                Text(q,"kSecAttrService","CatQuest.Firebase");
                Text(q,"kSecAttrAccount",target);
                return q;
            } catch { if(q!=IntPtr.Zero) CFRelease(q); throw; }
        }
        internal static string Read(string target)
        {
            IntPtr q=Query(target);
            try {
                Set(q,"kSecReturnData",Symbol("kCFBooleanTrue"));
                if (SecItemCopyMatching(q,out IntPtr value)!=0 || value==IntPtr.Zero) return null;
                try {
                    long length=CFDataGetLength(value).ToInt64();
                    if (length<=0 || length>16384) return null;
                    var bytes=new byte[(int)length];
                    try {
                        Marshal.Copy(CFDataGetBytePtr(value),bytes,0,bytes.Length);
                        return Encoding.UTF8.GetString(bytes);
                    } finally { Array.Clear(bytes,0,bytes.Length); }
                } finally { CFRelease(value); }
            } finally { CFRelease(q); }
        }
        internal static bool Write(string target,string json)
        {
            IntPtr q=Query(target), change=Dictionary();
            byte[] bytes=Encoding.UTF8.GetBytes(json);
            IntPtr data=IntPtr.Zero;
            try {
                data=CFDataCreate(IntPtr.Zero,bytes,(IntPtr)bytes.Length);
                Set(change,"kSecValueData",data);
                int status=SecItemUpdate(q,change);
                if(status!=ItemMissing) return status==0;
                Set(q,"kSecValueData",data);
#if UNITY_IOS && !UNITY_EDITOR
                Set(q,"kSecAttrAccessible",Symbol("kSecAttrAccessibleWhenUnlockedThisDeviceOnly"));
#endif
                return SecItemAdd(q,IntPtr.Zero)==0;
            } finally {
                Array.Clear(bytes,0,bytes.Length);
                if(data!=IntPtr.Zero) CFRelease(data);
                CFRelease(q); CFRelease(change);
            }
        }
        internal static bool Delete(string target)
        {
            IntPtr q=Query(target);
            try { int status=SecItemDelete(q); return status==0 || status==ItemMissing; }
            finally { CFRelease(q); }
        }
    }
#endif
}
#endif
