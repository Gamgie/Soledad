using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

namespace Soledad
{
    /// <summary>
    /// An act's camera path (on a SplineContainer of the act scene, e.g. Act3_Abyss/Camera Path). In Play mode, while
    /// the act is shown, it hands the spline to the Spline camera of Soledad_Main (without ground); the act's
    /// FilmTimeline (rideSpline) then switches the camera to Spline and the Timeline rides it by progress.
    /// Outside Play mode, while a Timeline preview drives the Spline camera by progress, it puts the camera's target at
    /// that progress on the path (and at its <see cref="SplineCameraLook"/> rotation, or along the path) and shows its
    /// Cinemachine camera solo, so scrubbing the Timeline flies the Game view; the target's own pose comes back after.
    /// Edit the path by moving its knots (auto tangents): the progress keys keep their place in time along the new
    /// shape, the look keys keep their angles.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(SplineContainer))]
    public class ActCameraPath : MonoBehaviour
    {
        [Tooltip("Show the Timeline's progress on the path in the Game view outside Play mode.")]
        public bool previewInEditor = true;

        SplineContainer _container;
        Oxipital.CameraController _controller;
        Oxipital.SplineMovement _bound;

        public SplineContainer Container => _container != null ? _container : (_container = GetComponent<SplineContainer>());

        void OnEnable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorPreview;
            if (!Application.isPlaying) UnityEditor.EditorApplication.update += EditorPreview;
#endif
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorPreview;
            StopPreview();
#endif
            if (_bound != null && _bound.spline == Container) _bound.SetSpline(null, false);
            _bound = null;
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            if (_controller == null) _controller = FindFirstObjectByType<Oxipital.CameraController>(FindObjectsInactive.Include);
            var cam = _controller != null ? _controller.splineCamera : null;
            if (cam == null || Container == null || Container.Splines.Count == 0) return;
            if (cam.spline != Container)
            {
                cam.SetSpline(Container, false);
                cam.SetGround(null);
                _bound = cam;
            }
        }

#if UNITY_EDITOR
        Oxipital.CameraController _previewController;
        Oxipital.SplineMovement _previewCamera;
        Unity.Cinemachine.CinemachineCamera _previewVcam;
        double _nextSearch;
        bool _previewing;
        Vector3 _savedPosition, _lastPosition;
        Quaternion _savedRotation, _lastRotation;

        void EditorPreview()
        {
            if (this == null || Application.isPlaying) return;
            if (_previewController == null && UnityEditor.EditorApplication.timeSinceStartup >= _nextSearch)
            {
                _nextSearch = UnityEditor.EditorApplication.timeSinceStartup + 1.0;
                _previewController = FindFirstObjectByType<Oxipital.CameraController>(FindObjectsInactive.Include);
            }
            var cam = _previewController != null ? _previewController.splineCamera : null;
            var s = Container != null && Container.Splines.Count > 0 ? Container.Spline : null;
            if (!previewInEditor || !isActiveAndEnabled || cam == null || !cam.useProgress || s == null || s.Count < 2)
            {
                StopPreview();
                return;
            }
            float length = s.GetLength();
            if (length <= 0f) return;
            float t = s.ConvertIndexUnit(Mathf.Clamp01(cam.progress) * length, PathIndexUnit.Distance, PathIndexUnit.Normalized);
            SplineUtility.Evaluate(s, t, out float3 p, out float3 tangent, out float3 _);
            Transform c = Container.transform;
            Vector3 position = c.position + c.rotation * (Vector3)p + c.rotation * cam.offset;
            Vector3 forward = c.rotation * (Vector3)tangent;
            Quaternion rotation = forward.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(forward, Vector3.up) : cam.transform.rotation;
            var look = cam.GetComponent<SplineCameraLook>();
            if (look != null && look.weight > 0f) rotation = Quaternion.Slerp(rotation, look.Rotation, look.weight);

            if (!_previewing || _previewCamera != cam)
            {
                StopPreview();
                _previewCamera = cam;
                _savedPosition = cam.transform.position;
                _savedRotation = cam.transform.rotation;
                _previewVcam = null;
                foreach (var vcam in FindObjectsByType<Unity.Cinemachine.CinemachineCamera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (vcam.Follow == cam.transform) { _previewVcam = vcam; break; }
                if (_previewVcam != null) Unity.Cinemachine.CinemachineCore.SoloCamera = _previewVcam;
                _previewing = true;
                _lastPosition = new Vector3(float.NaN, 0f, 0f);
            }
            if (position == _lastPosition && rotation == _lastRotation) return;
            _lastPosition = position;
            _lastRotation = rotation;
            cam.transform.SetPositionAndRotation(position, rotation);
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            UnityEditor.SceneView.RepaintAll();
        }

        void StopPreview()
        {
            if (!_previewing) return;
            _previewing = false;
            if (_previewVcam != null && ReferenceEquals(Unity.Cinemachine.CinemachineCore.SoloCamera, _previewVcam))
                Unity.Cinemachine.CinemachineCore.SoloCamera = null;
            if (_previewCamera != null) _previewCamera.transform.SetPositionAndRotation(_savedPosition, _savedRotation);
            _previewCamera = null;
            _previewVcam = null;
            if (!Application.isPlaying) UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
        }
#endif
    }
}
