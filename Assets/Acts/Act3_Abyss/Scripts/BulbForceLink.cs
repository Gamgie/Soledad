using Oxipital;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// Act 3: puts one dancer of a force group (Force Group 2) on each rising bulb, through the group's
    /// <see cref="ManualDancePattern"/>, so each light pushes the particles around it as it rises. Bulb N of the
    /// spawner's pool drives dancer N (pos N) for the whole session, so a dancer never jumps from one bulb to another;
    /// a slot whose bulb is not in flight (or with no bulb) goes to <see cref="parkedPosition"/>, out of the way.
    /// The manual positions are written in the group's pattern units (group local space divided by its pattern size,
    /// as the group scales the sum of its patterns by patternSize), so they land on the bulbs whatever the group's
    /// transform and size. Expects the manual pattern at weight 1 and the other patterns at weight 0 (Add or Replace).
    /// Play mode only. Written in LateUpdate, after the bulbs moved: the force follows one frame later.
    /// </summary>
    [RequireComponent(typeof(BulbSpawner))]
    public class BulbForceLink : MonoBehaviour
    {
        const int MaxDancers = 16;      // DancerGroup and ManualDancePattern: pos1 .. pos16

        [Tooltip("The force group whose dancers follow the bulbs (Particles/Force Group 2).")]
        public StandardForceGroup forceGroup;
        [Tooltip("Where a dancer without a bulb in flight waits (world, m).")]
        public Vector3 parkedPosition = new Vector3(100f, 100f, 100f);
        [Tooltip("Keep the force group's count equal to the spawner's maxBulbs (at most 16).")]
        public bool matchCount = true;

        BulbSpawner _spawner;
        ManualDancePattern _manual;

        void Awake()
        {
            _spawner = GetComponent<BulbSpawner>();
            if (forceGroup != null) _manual = forceGroup.GetComponent<ManualDancePattern>();
            if (forceGroup != null && _manual == null)
                Debug.LogWarning("BulbForceLink: " + forceGroup.name + " has no ManualDancePattern.", this);
            if (_spawner.maxBulbs > MaxDancers)
                Debug.LogWarning($"BulbForceLink: {_spawner.maxBulbs} bulbs, a force group has {MaxDancers} dancers at most: bulbs beyond {MaxDancers} push nothing.", this);
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || forceGroup == null || _manual == null) return;
            if (matchCount)
            {
                float want = Mathf.Min(_spawner.maxBulbs, MaxDancers);
                if (forceGroup.count != want) forceGroup.count = want;
            }

            var bulbs = _spawner.Bulbs;
            Transform group = forceGroup.transform;
            float size = forceGroup.patternSize;
            float spread = forceGroup.patternSizeSpread;
            float count = Mathf.Max(forceGroup.count, 1e-3f);
            for (int i = 0; i < MaxDancers; i++)
            {
                RisingBulb bulb = i < bulbs.Count ? bulbs[i] : null;
                Vector3 world = bulb != null && bulb.gameObject.activeInHierarchy ? bulb.transform.position : parkedPosition;
                // The group scales dancer i's pattern position by patternSize x lerp(1, i / count, patternSizeSpread)
                float scale = size * Mathf.Lerp(1f, i / count, spread);
                Vector3 pattern = Mathf.Abs(scale) > 1e-5f ? group.InverseTransformPoint(world) / scale : Vector3.zero;
                SetPosition(i, pattern);
            }
        }

        void SetPosition(int i, Vector3 p)
        {
            switch (i)
            {
                case 0: _manual.pos1 = p; break;
                case 1: _manual.pos2 = p; break;
                case 2: _manual.pos3 = p; break;
                case 3: _manual.pos4 = p; break;
                case 4: _manual.pos5 = p; break;
                case 5: _manual.pos6 = p; break;
                case 6: _manual.pos7 = p; break;
                case 7: _manual.pos8 = p; break;
                case 8: _manual.pos9 = p; break;
                case 9: _manual.pos10 = p; break;
                case 10: _manual.pos11 = p; break;
                case 11: _manual.pos12 = p; break;
                case 12: _manual.pos13 = p; break;
                case 13: _manual.pos14 = p; break;
                case 14: _manual.pos15 = p; break;
                case 15: _manual.pos16 = p; break;
            }
        }
    }
}
