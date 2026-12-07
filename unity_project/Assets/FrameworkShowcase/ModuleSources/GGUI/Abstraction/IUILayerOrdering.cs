using UnityEngine;

namespace GGFramework.GGUI
{
    /// <summary>
    /// Optional backend capability for applying a logical layer to the panels inside its prefabs.
    /// Existing IUIImplementation implementations do not need to implement this interface.
    /// </summary>
    public interface IUILayerOrdering
    {
        void RefreshLayerGroup(GameObject layerGroup, int logicalDepth);
    }
}
