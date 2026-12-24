using UnityEngine;

namespace GGFramework.Demo
{
    internal static class ShowcaseFiles
    {
#if UNITY_ANDROID && GGF_ANDROID_REGRESSION && !UNITY_EDITOR
        // Android StreamingAssets are APK URLs. The local server and native Bundle loader need files.
        public static string Root => System.IO.Path.Combine(Application.temporaryCachePath, "ShowcaseFixtures");

        private static async System.Threading.Tasks.Task<byte[]> ReadAsync(string relative)
        {
            using var request = UnityEngine.Networking.UnityWebRequest.Get(
                Application.streamingAssetsPath + "/ShowcaseBundles/" + relative);
            request.timeout = 30;
            await request.SendWebRequest();
            if (request.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
                throw new System.IO.IOException("Cannot read packaged fixture " + relative);
            return request.downloadHandler.data;
        }

        internal static async System.Threading.Tasks.Task PrepareAsync()
        {
            var index = System.Text.Encoding.UTF8.GetString(await ReadAsync("android-index.txt")).TrimStart('\uFEFF');
            foreach (string line in index.Split('\n'))
            {
                string file = line.Trim();
                if (file.Length == 0) continue;
                if (file.Contains("..") || file.Contains("\\") || file.Contains(":") || file.StartsWith("/"))
                    throw new System.IO.InvalidDataException("Invalid fixture path");
                var path = System.IO.Path.Combine(Root, "ShowcaseBundles", file);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.WriteAllBytes(path, await ReadAsync(file));
            }
        }

#if DEVELOPMENT_BUILD && ENABLE_IL2CPP
        internal static async System.Threading.Tasks.Task<bool> TryVerifyAsync(StartupShowcase startup)
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent = activity.Call<AndroidJavaObject>("getIntent");
            var nonce = intent.Call<string>("getStringExtra", "ggf_run");
            if (!System.Guid.TryParseExact(nonce, "N", out _)) return false;
            using var files = activity.Call<AndroidJavaObject>("getFilesDir");
            var path = System.IO.Path.Combine(files.Call<string>("getAbsolutePath"), nonce + ".txt");
            string result;
            try
            {
                // The real startup suite unloads its own scene before returning.
                result = await startup.VerifyAsync();
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                result = "FAILURE\n" + e.GetType().Name;
            }
            using var process = new AndroidJavaClass("android.os.Process");
            int pid = process.CallStatic<int>("myPid");
            System.IO.File.WriteAllText(path + ".tmp", nonce + "\n" + pid + "\n" + Application.unityVersion + "\n" + result);
            System.IO.File.Move(path + ".tmp", path);
            Application.Quit();
            return true;
        }
#endif
#else
        public static string Root => Application.streamingAssetsPath;
#endif
    }
}
