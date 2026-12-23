using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

// Ranking opt-in is intentionally absent from the private cloud transport.
public sealed partial class AccountController : ICloudTransport
{
    float nextCloudCheck;
    int cloudRetry;
    bool checkingCloud;
    readonly HashSet<TaskCompletionSource<CloudReply>> cloudRequests = new HashSet<TaskCompletionSource<CloudReply>>();
    public string Owner => Configured && SignedIn ? uid : null;

    void CloudTick()
    {
        if (checkingCloud || service==null || !service.IsReady || !service.CloudEnabled || !SignedIn ||
            !Configured || service.CloudBusy || busy || saving || service.CloudSaveChanged ||
            service.CloudOwner!=uid || Time.unscaledTime<nextCloudCheck) return;
        _=CheckChangesAsync(service);
    }
    void WakeCloud() { if (!checkingCloud) nextCloudCheck=0; }
    void OnApplicationFocus(bool focused) { if(focused) WakeCloud(); }
    async Task CheckChangesAsync(SqlitePlayerService source)
    {
        checkingCloud=true;
        int queued=source.CloudPending;
        bool ok=false;
        try { ok=await source.SyncCloudAsync(); }
        catch (Exception e) { Debug.LogWarning("Cloud sync paused ("+e.GetType().Name+"). Local changes are retained."); }
        finally {
            checkingCloud=false;
            bool progressed=ok || queued>source.CloudPending;
            cloudRetry=progressed ? 0 : Math.Min(6,cloudRetry+1);
            float delay=progressed ? (source.CloudPending>0 ? .5f : source.SharedFocus!=null ? 4f : 15f)
                : Mathf.Pow(2,cloudRetry);
            nextCloudCheck=Time.unscaledTime+(Application.isFocused ? delay : Mathf.Max(30,delay));
        }
    }

    public Task<CloudReply> SendAsync(CloudRequest request)
    {
        if (!this || !isActiveAndEnabled || !Configured || !SignedIn)
            return Task.FromException<CloudReply>(new CloudFailure("Sign in with Google to sync.",401));
        var promise=new TaskCompletionSource<CloudReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        cloudRequests.Add(promise);
        StartCoroutine(SendCloud(request,promise));
        return promise.Task;
    }
    IEnumerator SendCloud(CloudRequest op,TaskCompletionSource<CloudReply> promise)
    {
        var owner=uid;
        int session=generation;
        try {
            string token=idToken;
            if (string.IsNullOrEmpty(token) || DateTimeOffset.UtcNow>=expiresAt.AddSeconds(-60)) {
                token=null;
                yield return AuthorizeRanking((_,account,access)=>{ if(account==owner) token=access; });
            }
            if (string.IsNullOrEmpty(token) || session!=generation || owner!=uid) {
                promise.TrySetException(new CloudFailure("Connect and sign in again to sync.",401));
                yield break;
            }
            var url="https://asia-southeast1-"+configuration.firebaseProjectId+".cloudfunctions.net/catQuestSync";
            var transport=new AccountHttp();
            AccountHttpResult result=null;
            yield return transport.Send(url,"POST",JsonUtility.ToJson(op),"application/json",token,r=>result=r);
            if (generation!=session || owner!=uid || result==null || result.transportError) {
                promise.TrySetException(new CloudFailure("Offline. Your changes are safe on this device."));
                yield break;
            }
            var reply=AccountRest.Parse<CloudReply>(result.body);
            if (!result.Success || reply==null)
                promise.TrySetException(new CloudFailure(string.IsNullOrWhiteSpace(reply?.message) ? result.Message : reply.message,result.code));
            else promise.TrySetResult(reply);
        } finally {
            cloudRequests.Remove(promise);
            if (!promise.Task.IsCompleted) promise.TrySetException(new CloudFailure("Sync interrupted. Retry when online."));
        }
    }
    void ReleaseCloud()
    {
        if(service!=null) {
            service.CloudChanged-=WakeCloud;
            if(ReferenceEquals(service.CloudTransport,this)) service.CloudTransport=null;
        }
        foreach(var p in cloudRequests) p.TrySetException(new CloudFailure("Sync interrupted. Sign in again."));
        cloudRequests.Clear();
    }
}
