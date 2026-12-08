using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private void ReadGroupBundle(string bundleName, string assetName, Action<Object> loaded, Action<Exception> done)
        {
            var bundle = groupBackend.GetLoadedBundle(bundleName);
            if (bundle == null) done(new IOException("Bundle is unavailable: " + bundleName));
            else StartCoroutine(ReadGroupBundleAssets(bundle, assetName, loaded, done));
        }

        private static IEnumerator ReadGroupBundleAssets(AssetBundle bundle, string assetName,
            Action<Object> loaded, Action<Exception> done)
        {
            var request = assetName == null ? bundle.LoadAllAssetsAsync() : bundle.LoadAssetAsync(assetName);
            yield return request;
            Exception failure = null;
            try
            {
                if (assetName == null)
                {
                    foreach (Object asset in request.allAssets) loaded(asset);
                }
                else if (request.asset != null) loaded(request.asset);
                else failure = new IOException("Asset is unavailable: " + assetName);
            }
            catch (Exception error) { failure = error; }
            done(failure);
        }
    }
}
