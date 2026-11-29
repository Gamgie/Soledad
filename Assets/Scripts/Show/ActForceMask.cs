using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// On an Orb Group under an act: which force slots of the OrbVFX ("Force Group 1" to "Force Group 4") the
    /// <see cref="Act"/> feeds to this group (the act's own Force Groups and the Ballet's forwarded ones alike). A slot
    /// that is off gets an empty force buffer (no dancer, every intensity 0) instead, so that force does not touch
    /// these particles. Without this component the group gets every slot. Play mode only, like the force links.
    /// Stopgap until Oxipital has a weight per force slot on the Orb Group: it relies on the force buffer's layout
    /// (dancer count first, every value 0 = no force).
    /// </summary>
    [DisallowMultipleComponent]
    public class ActForceMask : MonoBehaviour
    {
        [Tooltip("Feed Force Group 1 to this Orb Group.")]
        public bool forceGroup1 = true;
        [Tooltip("Feed Force Group 2 to this Orb Group.")]
        public bool forceGroup2 = true;
        [Tooltip("Feed Force Group 3 to this Orb Group.")]
        public bool forceGroup3 = true;
        [Tooltip("Feed Force Group 4 to this Orb Group.")]
        public bool forceGroup4 = true;

        /// <summary>Whether slot <paramref name="slot"/> (1 to 4) reaches this group; other slots always do.</summary>
        public bool Feeds(int slot)
        {
            switch (slot)
            {
                case 1: return forceGroup1;
                case 2: return forceGroup2;
                case 3: return forceGroup3;
                case 4: return forceGroup4;
                default: return true;
            }
        }
    }
}
