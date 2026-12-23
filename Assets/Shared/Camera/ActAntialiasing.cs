using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Soledad
{
    /// <summary>
    /// The cameras' anti-aliasing for one act: put it anywhere under the act root. While the act is shown (Play mode),
    /// with <see cref="antialiasing"/> off every HDRP camera of Soledad_Main (Main Camera, and in Dome the cameras
    /// Oxipital's CameraProjection creates under it) renders with no anti-aliasing; on, they get their own mode back
    /// (TAA for Main Camera; the projection's cameras take Main Camera's).
    /// When the act is disabled (another act shown, Play stopped) the cameras get their own mode back.
    /// <see cref="antialiasing"/> is [Animate] (in Assets/Shared: it goes to the controller of every act whose scene
    /// uses this, e.g. Show/Act5Controller.ActAntialiasing_antialiasing), so the act's Timeline keys it and it is
    /// right from the first frame of every launch.
    /// Edit mode: nothing is applied (Soledad_Main must not save an act's values).
    /// </summary>
    [DisallowMultipleComponent]
    public class ActAntialiasing : MonoBehaviour
    {
        [Animate] [Tooltip("Off: no anti-aliasing on the cameras while the act is shown. On: their own mode.")]
        public bool antialiasing;

        readonly Dictionary<HDAdditionalCameraData, HDAdditionalCameraData.AntialiasingMode> _original = new();
        readonly List<HDAdditionalCameraData> _cameras = new();
        readonly List<HDAdditionalCameraData> _children = new();

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            _cameras.Clear();
            _original.Clear();
            // The act root is moved under Root Scene (next to Cameras) in Play mode: look for an Act, not the root.
            foreach (var data in FindObjectsByType<HDAdditionalCameraData>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                // Cameras of an act (none at present) are left alone: only those of the main scene.
                if (data.GetComponentInParent<Act>(true) != null) continue;
                _cameras.Add(data);
                _original[data] = data.antialiasing;
            }
            Apply();
        }

        void OnDisable()
        {
            foreach (var data in _cameras)
                if (data != null && _original.TryGetValue(data, out var mode)) Set(data, mode);
            _cameras.Clear();
            _original.Clear();
        }

        void LateUpdate() => Apply();

        void Apply()
        {
            if (!Application.isPlaying) return;
            for (int i = 0; i < _cameras.Count; i++)
            {
                var data = _cameras[i];
                if (data == null) continue;
                var mode = antialiasing ? _original[data] : HDAdditionalCameraData.AntialiasingMode.None;
                Set(data, mode);
            }
        }

        // The camera and those under it: the projection's face cameras are created during Play, copy the main camera's
        // settings only then, and are hidden (DontSave), so FindObjectsByType never returns them.
        void Set(HDAdditionalCameraData data, HDAdditionalCameraData.AntialiasingMode mode)
        {
            data.GetComponentsInChildren(true, _children);
            for (int i = 0; i < _children.Count; i++)
                if (_children[i].antialiasing != mode) _children[i].antialiasing = mode;
        }
    }
}
