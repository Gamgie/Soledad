using Oxipital;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.VFX;

namespace Soledad
{
    // Root of an act scene. ShowController moves it into Soledad_Main and crossfades its weight between acts.
    // The weight scales every Volume under the act (fog, volumetrics, colour look), so two acts blend during a
    // transition. Act-specific scripts can read weight to fade their own content.
    // Forces: the Ballet only feeds its force groups to the Orb Groups of its own Orb Groups manager, so the act
    // forwards them (the same buffers, by name: "Force Group 1", ...) to every Orb Group under the act. Each group's
    // forceWeight still says how much the forces move it (0 = not at all).
    // An act can also hold its own Force Groups (Force Group prefab instances anywhere under the act, named after the
    // VFX slot they fill: "Force Group 1" to "Force Group 4"), saved in the act scene so they are the same at every
    // Play and out of Chataigne's reach (the act is hidden from OSCQuery). They feed the act's Orb Groups only, and
    // take the slot of their name: the Ballet's force group of the same name is then not forwarded.
    // An ActForceMask on an Orb Group picks the slots it gets: the others get an empty force buffer (no force).
    [DisallowMultipleComponent]
    public class Act : MonoBehaviour
    {
        [Tooltip("0 = hidden, 1 = fully shown. Set by ShowController during transitions.")]
        [Range(0f, 1f)]
        public float weight = 1f;

        [Tooltip("Feed the Ballet's force groups (Chataigne) to the Orb Groups under this act, except the slots taken by the act's own Force Groups.")]
        public bool linkForces = true;

        [Tooltip("Feed the act's own Force Groups (under the act, named \"Force Group 1\" to \"Force Group 4\") to the Orb Groups under this act.")]
        public bool actForces = true;

        Volume[] _volumes;
        float[] _baseWeights;
        float _appliedWeight = -1f;

        VisualEffect[] _orbVfx;
        ActForceMask[] _orbMasks;   // per Orb Group, null = every slot
        GraphicsBuffer _emptyForce; // fed to masked slots: dancer count 0, every intensity 0
        const int EmptyForceSize = 64; // floats; the force buffer's group header ends at 2 + 42 + 3
        Transform _forceRoot;
        StandardForceGroup[] _forces = new StandardForceGroup[0];
        bool[] _forceTaken = new bool[0]; // the act has its own force group of that name
        int[] _forceIds = new int[0], _forceIdsB = new int[0], _forceSlots = new int[0];
        int _forceChildCount = -1;
        bool _takenForActForces;

        StandardForceGroup[] _localForces;
        string[] _localForceNames;
        int[] _localForceIds, _localForceIdsB, _localForceSlots;

        /// <summary>The act's own Force Groups (under the act), found on Awake.</summary>
        public StandardForceGroup[] LocalForces => _localForces;

        void Awake()
        {
            _volumes = GetComponentsInChildren<Volume>(true);
            _baseWeights = new float[_volumes.Length];
            for (int i = 0; i < _volumes.Length; i++)
                _baseWeights[i] = _volumes[i].weight;

            var groups = GetComponentsInChildren<OrbGroup>(true);
            _orbVfx = new VisualEffect[groups.Length];
            _orbMasks = new ActForceMask[groups.Length];
            for (int i = 0; i < groups.Length; i++)
            {
                _orbVfx[i] = groups[i].GetComponent<VisualEffect>();
                _orbMasks[i] = groups[i].GetComponent<ActForceMask>();
            }

            _localForces = GetComponentsInChildren<StandardForceGroup>(true);
            _localForceNames = new string[_localForces.Length];
            _localForceIds = new int[_localForces.Length];
            _localForceIdsB = new int[_localForces.Length];
            _localForceSlots = new int[_localForces.Length];
            for (int i = 0; i < _localForces.Length; i++)
            {
                _localForceNames[i] = _localForces[i].gameObject.name;
                _localForceIds[i] = Shader.PropertyToID(_localForceNames[i]);
                _localForceIdsB[i] = Shader.PropertyToID(_localForceNames[i] + "B");
                _localForceSlots[i] = SlotOf(_localForceNames[i]);
            }
        }

        void OnEnable() => _appliedWeight = -1f;

        void OnDestroy()
        {
            _emptyForce?.Release();
            _emptyForce = null;
        }

        /// <summary>The slot number at the end of a force group's name ("Force Group 2" = 2), 0 if none.</summary>
        static int SlotOf(string name)
        {
            int end = name.Length, start = end;
            while (start > 0 && char.IsDigit(name[start - 1])) start--;
            return start < end && int.TryParse(name.Substring(start), out int slot) ? slot : 0;
        }

        void Update()
        {
            if (Application.isPlaying && _orbVfx.Length > 0)
            {
                if (linkForces) LinkBalletForces();
                if (actForces) LinkActForces();
            }

            if (weight == _appliedWeight) return;
            _appliedWeight = weight;
            for (int i = 0; i < _volumes.Length; i++)
                if (_volumes[i] != null)
                    _volumes[i].weight = _baseWeights[i] * weight;
        }

        void LinkActForces()
        {
            for (int f = 0; f < _localForces.Length; f++)
            {
                var force = _localForces[f];
                if (force == null || !force.isActiveAndEnabled) continue;
                SetForce(force.buffer, _localForceIds[f], _localForceIdsB[f], _localForceSlots[f]);
            }
        }

        void LinkBalletForces()
        {
            if (_forceRoot == null)
            {
                var manager = FindFirstObjectByType<StandardForceManager>();
                if (manager == null) return;
                _forceRoot = manager.transform;
                _forceChildCount = -1;
            }
            // The force groups change only when Chataigne changes their count (allocation then only)
            if (_forceRoot.childCount != _forceChildCount || actForces != _takenForActForces) CollectForces();

            for (int f = 0; f < _forces.Length; f++)
            {
                var force = _forces[f];
                if (force == null) { _forceChildCount = -1; continue; }
                if (_forceTaken[f]) continue;
                SetForce(force.buffer, _forceIds[f], _forceIdsB[f], _forceSlots[f]);
            }
        }

        void SetForce(GraphicsBuffer buffer, int id, int idB, int slot)
        {
            if (buffer == null || !buffer.IsValid()) return;
            for (int v = 0; v < _orbVfx.Length; v++)
            {
                var vfx = _orbVfx[v];
                if (vfx == null) continue;
                var mask = _orbMasks[v];
                var b = mask == null || mask.Feeds(slot) ? buffer : EmptyForce();
                if (vfx.HasGraphicsBuffer(id)) vfx.SetGraphicsBuffer(id, b);
                if (vfx.HasGraphicsBuffer(idB)) vfx.SetGraphicsBuffer(idB, b);
            }
        }

        GraphicsBuffer EmptyForce()
        {
            if (_emptyForce == null || !_emptyForce.IsValid())
            {
                _emptyForce = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EmptyForceSize, sizeof(float));
                _emptyForce.SetData(new float[EmptyForceSize]); // once
            }
            return _emptyForce;
        }

        void CollectForces()
        {
            _forceChildCount = _forceRoot.childCount;
            _takenForActForces = actForces;
            _forces = _forceRoot.GetComponentsInChildren<StandardForceGroup>();
            _forceTaken = new bool[_forces.Length];
            _forceIds = new int[_forces.Length];
            _forceIdsB = new int[_forces.Length];
            _forceSlots = new int[_forces.Length];
            for (int i = 0; i < _forces.Length; i++)
            {
                string name = _forces[i].gameObject.name;
                _forceIds[i] = Shader.PropertyToID(name);
                _forceIdsB[i] = Shader.PropertyToID(name + "B");
                _forceSlots[i] = SlotOf(name);
                if (actForces)
                    for (int l = 0; l < _localForceNames.Length; l++)
                        if (_localForceNames[l] == name && _localForces[l] != null) _forceTaken[i] = true;
            }
        }
    }
}
