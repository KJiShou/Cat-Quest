using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using CatQuest.Updates;
using UnityEngine;

// The native driver retains Sparkle's replies while the Unity panel is closed.
// Poll only during an active operation, on the Unity main thread.
internal static class MacUpdates
{
    const string Library = "@executable_path/../Frameworks/MacUpdates.dylib";
    [DllImport(Library)] static extern void CQCheck();
    [DllImport(Library)] static extern IntPtr CQPoll();
    [DllImport(Library)] static extern void CQClear();
    [DllImport(Library)] static extern void CQPrepare(string archive);
    [DllImport(Library)] static extern void CQFinish(int install);

    [Serializable] sealed class Result
    {
        public bool current = false, authorized = false;
        public string error = null;
    }

    static async Task<string> Receive()
    {
        IntPtr pointer;
        while ((pointer = CQPoll()) == IntPtr.Zero) await Task.Delay(100);
        try { return Marshal.PtrToStringUTF8(pointer); }
        finally { CQClear(); }
    }

    internal static async Task<ReleaseManifest> Check()
    {
        if (Application.isEditor || !File.Exists(Path.Combine(Application.dataPath, "Frameworks/MacUpdates.dylib")))
            throw new IOException("Install the packaged Mac release to check for updates.");
        CQCheck();
        var json = await Receive();
        var result = JsonUtility.FromJson<Result>(json);
        if (result.error != null && result.error.Length > 0) throw new IOException(result.error);
        if (result.current) return null;
        try
        {
            var release = JsonUtility.FromJson<ReleaseManifest>(json);
            release.format = 1;
            UpdateRules.Validate(release);
            string expected = $"{UpdateRules.Repository}/releases/download/v{release.version}/CatQuest-{release.version}-mac-arm64.zip";
            if (release.url != expected || !UpdateRules.IsNewer(release.version, Application.version))
                throw new IOException("Unexpected Mac release version or download URL.");
            return release;
        }
        catch { CQFinish(0); throw; }
    }

    internal static async Task Prepare(string archive)
    {
        if (!File.Exists(archive)) throw new IOException("Download expired. Check again.");
        // Sparkle accepts only HTTP(S) requests. Give it a single local copy of
        // the staged bytes, without another GitHub download or a file server.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(1);
        try
        {
            string path = "/" + Guid.NewGuid().ToString("N") + "/package.zip";
            var transfer = Task.Run(() => Transfer(listener, path, archive));
            CQPrepare("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + path);
            var result = JsonUtility.FromJson<Result>(await Receive());
            if (!result.authorized) throw new IOException(result.error ?? "Installation cancelled.");
            await transfer;
        }
        finally { listener.Stop(); }
    }

    static void Transfer(TcpListener listener, string path, string archive)
    {
        try
        {
            using var client = listener.AcceptTcpClient();
            listener.Stop();
            client.ReceiveTimeout = 5000;
            client.SendTimeout = 30000;
            using var stream = client.GetStream();
            var header = new byte[8192];
            int count = 0;
            while (count < header.Length)
            {
                int n = stream.Read(header, count, header.Length - count);
                if (n == 0) return;
                count += n;
                string request = Encoding.ASCII.GetString(header, 0, count);
                if (!request.Contains("\r\n\r\n")) continue;
                if (!request.StartsWith("GET " + path + " HTTP/1.1\r\n", StringComparison.Ordinal)) return;
                using var file = File.OpenRead(archive);
                var response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/zip\r\n" +
                    "Cache-Control: no-store\r\nConnection: close\r\nContent-Length: " + file.Length + "\r\n\r\n");
                stream.Write(response, 0, response.Length);
                file.CopyTo(stream);
                return;
            }
        }
        catch (SocketException) { } // Closing the listener cancels an unused request.
        catch (ObjectDisposedException) { }
        catch (IOException) { } // Sparkle reports incomplete or invalid archives to the UI.
    }

    internal static void Finish(bool install) => CQFinish(install ? 1 : 0);
}
