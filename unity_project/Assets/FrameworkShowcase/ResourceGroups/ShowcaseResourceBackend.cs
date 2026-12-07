using System;
using Loxodon.Framework.Bundles;

namespace GGFramework.Demo.ResourceGroups
{
    public partial class ResourceSystem
    {
        private bool hasShowcaseBackend;

#if UNITY_EDITOR
        private bool UseProjectSimulation => !hasShowcaseBackend && SimulationSetting.IsSimulationMode;
#endif

        internal void UseShowcaseBackend(BundleResources backend)
        {
            if (resources != null) throw new InvalidOperationException("The resource backend is already initialized.");
            resources = backend ?? throw new ArgumentNullException(nameof(backend));
            hasShowcaseBackend = true;
        }
    }
}
