using System.Collections.Generic;
using Oxipital;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// A smooth change of look for an Orb Group, made at spawn: two Orb Groups emit the same particles, A with its look
    /// and B with another one (render type, colour, size, hdr...: B's Appearance settings). <see cref="blend"/> shares
    /// the spawn between them: 0 = all of it from A, 1 = all from B, in between both spawn in proportion. Particles
    /// already alive keep the look they were born with and die at the end of their life, so changing the blend changes
    /// the look over one particle life, particle by particle (opaque to additive: the opaque grains thin out while the
    /// additive ones take their place). Animate the blend for a slower, mixed transition.
    /// The spawn of the pair is A's dancer intensity as set by whoever drives it (EarthParticles, the Inspector): this
    /// script runs after them (execution order -40) and splits it, A = spawn x (1 - blend), B = spawn x blend.
    /// Everything but the look is A's: in the Editor, a change to A's settings in Play mode (Inspector, Keep Play
    /// Values) is copied to B (all but its Appearance section and dancer intensity), and the Inspector's
    /// "Copy A's settings to B" does it in edit mode. B's own Transform and dance patterns are set once, by "Create B
    /// from A" (a duplicate of A next to it). With <see cref="shareAlpha"/>, B takes A's alpha every frame (EarthParticles
    /// fades the Earth through A's alpha).
    /// With <see cref="disableEmptyGroup"/>, the group the blend no longer feeds (A at 1, B at 0) is turned off once
    /// its last particle has died, and turned back on when the blend moves towards it again.
    /// Finite life only: with infinite life, the dancer intensity is a particle count and lowering it kills particles
    /// at once. Edit mode writes nothing (the groups only run in Play mode).
    /// </summary>
    [DefaultExecutionOrder(-40)]   // after the act scripts that set A's intensity (-50), before the Oxipital groups (0)
    public class OrbRenderBlend : MonoBehaviour
    {
        [Tooltip("The group whose look the particles start with (blend 0). Its dancer intensity is the pair's spawn.")]
        public OrbGroup groupA;
        [Tooltip("The group with the other look (blend 1): a duplicate of A with other Appearance settings.")]
        public OrbGroup groupB;

        [Animate] [Tooltip("Share of the spawn given to B: 0 = A's look, 1 = B's look. Alive particles keep theirs.")]
        [Range(0f, 1f)] public float blend = 0f;

        [Tooltip("B takes A's alpha every frame (Play mode).")]
        public bool shareAlpha = true;

        [Tooltip("Editor, Play mode: copy A's settings (all but Appearance) to B when A changes.")]
        public bool syncSettings = true;

        [Tooltip("Play mode: once the blend sits at 1 (or 0) and the group no longer spawning has no particle left, " +
                 "its GameObject is turned off (no GPU cost); it comes back as soon as the blend moves towards it.")]
        public bool disableEmptyGroup = true;
        [Tooltip("Seconds the unused group must stay empty before it is turned off.")]
        [Min(0f)] public float emptyDelay = 0.5f;

        /// <summary>Enabled blends, for the editor's settings sync.</summary>
        public static readonly List<OrbRenderBlend> Enabled = new();

        float _spawn = -1f;      // the pair's spawn (A's intensity before the split)
        float _writtenA = -1f;   // what this script last wrote into A's intensity
        float _emptyA, _emptyB;  // seconds each group has had no particle while not spawning
        UnityEngine.VFX.VisualEffect _vfxA, _vfxB;

        /// <summary>The pair's spawn, for a script that drives it every frame. Setting A's dancer intensity alone is
        /// not enough at blend 1: this script then always writes 0 there, so a spawn reaching exactly 0 looked
        /// unchanged and B kept spawning the last value above 0 for ever (a few grains left at the end of Act 5).</summary>
        public void SetSpawn(float spawn)
        {
            _spawn = _writtenA = spawn;
            if (groupA != null) groupA.dancerIntensity = spawn;
        }

        void OnEnable() => Enabled.Add(this);
        void OnDisable()
        {
            Enabled.Remove(this);
            // The groups turned off by this script come back
            if (Application.isPlaying)
            {
                if (groupA != null && !groupA.gameObject.activeSelf) groupA.gameObject.SetActive(true);
                if (groupB != null && !groupB.gameObject.activeSelf) groupB.gameObject.SetActive(true);
            }
            // Give A its whole spawn back, so the group alone behaves as before
            if (Application.isPlaying && groupA != null && _spawn >= 0f && Mathf.Approximately(groupA.dancerIntensity, _writtenA))
                groupA.dancerIntensity = _spawn;
            _spawn = _writtenA = -1f;
        }

        void Update()
        {
            if (!Application.isPlaying || groupA == null || groupB == null) return;

            // A's intensity changed since this script wrote it: someone set the pair's spawn
            if (_spawn < 0f || !Mathf.Approximately(groupA.dancerIntensity, _writtenA)) _spawn = groupA.dancerIntensity;

            float b = Mathf.Clamp01(blend);
            _writtenA = _spawn * (1f - b);
            groupA.dancerIntensity = _writtenA;
            groupB.dancerIntensity = _spawn * b;
            if (shareAlpha) groupB.alpha = groupA.alpha;

            if (disableEmptyGroup)
            {
                UpdateUnused(groupA, ref _vfxA, ref _emptyA, b >= 1f);
                UpdateUnused(groupB, ref _vfxB, ref _emptyB, b <= 0f);
            }
            else
            {
                if (!groupA.gameObject.activeSelf) groupA.gameObject.SetActive(true);
                if (!groupB.gameObject.activeSelf) groupB.gameObject.SetActive(true);
            }
        }

        // A group the blend gives no spawn is turned off once its last particles have died, back on when it spawns again
        void UpdateUnused(OrbGroup group, ref UnityEngine.VFX.VisualEffect vfx, ref float empty, bool unused)
        {
            var go = group.gameObject;
            if (!unused)
            {
                empty = 0f;
                if (!go.activeSelf) go.SetActive(true);
                return;
            }
            if (!go.activeSelf) return;
            if (vfx == null) vfx = group.GetComponent<UnityEngine.VFX.VisualEffect>();
            // Time since the group stopped spawning. Its particle count (-1 while the VFX gives none, e.g. a group
            // that never spawned): at 0 it is off after emptyDelay, unknown after a whole particle life (x 1.2), never
            // while particles are alive.
            empty += Time.deltaTime;
            int alive = vfx != null ? vfx.aliveParticleCount : -1;
            bool done = alive == 0 ? empty >= emptyDelay : alive < 0 && empty >= group.life * 1.2f + emptyDelay;
            if (done) go.SetActive(false);
        }
    }
}
