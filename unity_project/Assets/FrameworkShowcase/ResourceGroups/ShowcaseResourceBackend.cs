using System;
using System.Collections;
using GGFramework.GGResource;
using Loxodon.Framework.Bundles;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GGFramework.Demo.ResourceGroups
{
    public partial class ResourceSystem
    {
        private NativeBundleLoader showcaseBackend;

#if UNITY_EDITOR
        private bool UseProjectSimulation => showcaseBackend == null && SimulationSetting.IsSimulationMode;
#endif

        internal void UseShowcaseBackend(NativeBundleLoader backend)
        {
            if (resources != null || showcaseBackend != null)
                throw new InvalidOperationException("The resource backend is already initialized.");
            showcaseBackend = backend ?? throw new ArgumentNullException(nameof(backend));
        }

        private bool TryReadShowcaseBundle(string bundleName, string assetName, Action<Object> onLoaded, Action<bool> onFinish)
        {
            if (showcaseBackend == null) return false;
            var bundle = showcaseBackend.GetLoadedBundle(bundleName);
            if (bundle == null) onFinish(false);
            else StartCoroutine(ReadShowcaseBundle(bundle, assetName, onLoaded, onFinish));
            return true;
        }

        private static IEnumerator ReadShowcaseBundle(AssetBundle bundle, string assetName,
            Action<Object> onLoaded, Action<bool> onFinish)
        {
            var request = assetName == null ? bundle.LoadAllAssetsAsync() : bundle.LoadAssetAsync(assetName);
            yield return request;
            bool succeeded = false;
            try
            {
                if (assetName == null)
                {
                    foreach (Object asset in request.allAssets) onLoaded?.Invoke(asset);
                    succeeded = true;
                }
                else if (request.asset != null)
                {
                    onLoaded?.Invoke(request.asset);
                    succeeded = true;
                }
            }
            finally
            {
                onFinish(succeeded);
            }
        }
    }
}
