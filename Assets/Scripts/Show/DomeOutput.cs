using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Soledad
{
    /// <summary>
    /// The DomeMaster of Oxipital's CameraProjection, for what needs it outside Oxipital (on the Film object, Play mode):
    /// - copied every frame into <see cref="target"/>, the render texture asset the Dome Recorder tracks record (the
    ///   projection's own texture only exists while it runs, a Recorder clip cannot point at it);
    /// - shown in the Game view (<see cref="showInGameView"/>), where nothing renders while a projection is on.
    /// The copy is made in the frame's own rendering, right after the projection has composed its image, so a recorded
    /// frame is that frame.
    /// It also turns the bloom off on the five renders of Dome180 / Dome210 for the acts that ask for it
    /// (<see cref="Film.domeBloom"/>), and gives the five renders one exposure, the one metered by the front render
    /// (what the camera looks at, as in 16:9): with an automatic exposure each metered its own and their borders showed.
    /// Does nothing while the projection is on Standard (16:9).
    /// </summary>
    [OSCQuery.DoNotExpose]
    [RequireComponent(typeof(Film))]
    [DefaultExecutionOrder(10001)]      // after CameraProjection (10000)
    public class DomeOutput : MonoBehaviour
    {
        [Tooltip("The render texture recorded by the Dome Recorder tracks. Give the projection (Main Camera) the same size.")]
        public RenderTexture target;
        [Tooltip("Show the dome image in the Game view.")]
        public bool showInGameView = true;

        [Header("Bloom of the whole dome (acts with Film > Dome Bloom off)")]
        [Tooltip("Strength of the glow, acts 1 to 5. 0 = none.")]
        [Range(0f, 5f)] public float[] bloomIntensity = { 1.5f, 0.5f, 1.5f, 1.5f, 1.5f };
        [Tooltip("What glows: 50 = pure white only, 10 = whites, 1 = bright greys.")]
        [Range(0f, 50f)] public float bloomThreshold = 12f;
        [Tooltip("Width of the glow.")]
        [Range(0f, 0.95f)] public float bloomScatter = 0.85f;
        public Shader bloomShader;

        Film _film;
        Camera _view;
        bool _subscribed;
        bool _bloom;
        readonly List<HDAdditionalCameraData> _faces = new();
        Material _bloomMaterial;
        const int BloomLevels = 8;
        readonly RenderTexture[] _levels = new RenderTexture[BloomLevels];
        static readonly int s_threshold = Shader.PropertyToID("_Threshold");
        static readonly int s_scatter = Shader.PropertyToID("_Scatter");
        static readonly int s_intensity = Shader.PropertyToID("_Intensity");
        static readonly int s_bloomTex = Shader.PropertyToID("_BloomTex");

        RenderTexture Output
        {
            get
            {
                var projection = _film != null ? _film.Projection : null;
                return projection != null ? projection.OutputTexture : null;
            }
        }

        void Awake() => _film = GetComponent<Film>();

        void OnDisable()
        {
            Subscribe(false);
            if (_view != null) Destroy(_view.gameObject);
            if (_bloomMaterial != null) Destroy(_bloomMaterial);
        }

        void LateUpdate()
        {
            bool on = Output != null;
            // Subscribed when the projection starts, so after it: the callbacks run in that order
            Subscribe(on);
            if (on) ApplyBloom();

            bool view = on && showInGameView;
            if (view && _view == null) _view = CreateView();
            if (_view != null && _view.enabled != view) _view.enabled = view;
        }

        // The projection's cameras (hidden, under Main Camera) come and go with its mode: looked up every frame, without
        // allocation. A single render (DomeWarp) keeps its bloom, it has no border.
        void ApplyBloom()
        {
            var projection = _film.Projection;
            bool several = projection.mode == Oxipital.CameraProjection.ProjectionMode.Dome180 ||
                           projection.mode == Oxipital.CameraProjection.ProjectionMode.Dome210;
            bool off = several && !_film.KeepBloom;
            _bloom = off;
            projection.GetComponentsInChildren(true, _faces);
            for (int i = 0; i < _faces.Count; i++)
            {
                var face = _faces[i];
                if (face.gameObject == projection.gameObject) continue;
                var mask = face.renderingPathCustomFrameSettingsOverrideMask;
                const uint bloom = (uint)FrameSettingsField.Bloom;
                if (mask.mask[bloom] == off) continue;
                if (off)
                {
                    face.customRenderingSettings = true;
                    face.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Bloom, false);
                }
                mask.mask[bloom] = off;
                face.renderingPathCustomFrameSettingsOverrideMask = mask;
            }
        }

        void Subscribe(bool on)
        {
            if (on == _subscribed) return;
            _subscribed = on;
            if (on) RenderPipelineManager.endContextRendering += Copy;
            else RenderPipelineManager.endContextRendering -= Copy;
        }

        void Copy(ScriptableRenderContext context, List<Camera> cameras)
        {
            var output = Output;
            if (output == null) return;
            ShareExposure();
            if (target == null) return;
            if (_bloom && BloomIntensity > 0f && EnsureBloom()) Bloom(output, target);
            else Graphics.Blit(output, target);
        }

        float BloomIntensity => _film.ActIndex < bloomIntensity.Length ? bloomIntensity[_film.ActIndex] : 0f;

        bool EnsureBloom()
        {
            if (_bloomMaterial != null) return true;
            if (bloomShader == null) bloomShader = Shader.Find("Hidden/Soledad/DomeBloom");
            if (bloomShader == null || !bloomShader.isSupported) return false;
            _bloomMaterial = new Material(bloomShader) { hideFlags = HideFlags.DontSave };
            return true;
        }

        // One bloom on the finished image, in place of the renders' own (see ApplyBloom): its glow has no border.
        // Written into the target, never into the projection's image, so it cannot add up when this runs twice a frame.
        void Bloom(RenderTexture source, RenderTexture destination)
        {
            _bloomMaterial.SetFloat(s_threshold, bloomThreshold);
            _bloomMaterial.SetFloat(s_scatter, bloomScatter);
            _bloomMaterial.SetFloat(s_intensity, BloomIntensity);
            int size = Mathf.Max(source.width / 2, 256);
            for (int i = 0; i < BloomLevels; i++, size /= 2)
            {
                _levels[i] = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                _levels[i].filterMode = FilterMode.Bilinear;
                _levels[i].wrapMode = TextureWrapMode.Clamp;
                Graphics.Blit(i == 0 ? source : _levels[i - 1], _levels[i], _bloomMaterial, i == 0 ? 0 : 1);
            }
            var up = _levels[BloomLevels - 1];
            for (int i = BloomLevels - 2; i >= 0; i--)
            {
                var level = RenderTexture.GetTemporary(_levels[i].width, _levels[i].height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                level.filterMode = FilterMode.Bilinear;
                level.wrapMode = TextureWrapMode.Clamp;
                _bloomMaterial.SetTexture(s_bloomTex, up);
                Graphics.Blit(_levels[i], level, _bloomMaterial, 2);
                RenderTexture.ReleaseTemporary(up);
                RenderTexture.ReleaseTemporary(_levels[i]);
                up = level;
            }
            _bloomMaterial.SetTexture(s_bloomTex, up);
            Graphics.Blit(source, destination, _bloomMaterial, 3);
            RenderTexture.ReleaseTemporary(up);
        }

        // HDRP meters an automatic exposure at the end of each camera's frame, into a 1x1 texture the camera uses the
        // next frame (and adapts from). The front render's one is copied over the others' before that: all the renders
        // use the same exposure, at every frame. A fixed exposure is written again at the start of the frame: no effect.
        void ShareExposure()
        {
            HDAdditionalCameraData front = null;
            for (int i = 0; i < _faces.Count; i++)
                if (Rendered(_faces[i]) && (front == null || _faces[i].transform.localRotation == Quaternion.identity)) front = _faces[i];
            var source = front != null ? ExposureOf(front) : null;
            if (source == null) return;
            for (int i = 0; i < _faces.Count; i++)
            {
                if (_faces[i] == front || !Rendered(_faces[i])) continue;
                var exposure = ExposureOf(_faces[i]);
                if (exposure != null) Graphics.CopyTexture(source, exposure);
            }
        }

        bool Rendered(HDAdditionalCameraData face) =>
            face != null && face.gameObject != _film.Projection.gameObject && face.TryGetComponent(out Camera camera) && camera.enabled;

        static RenderTexture ExposureOf(HDAdditionalCameraData face)
        {
            var texture = HDCamera.GetOrCreate(face.GetComponent<Camera>()).GetCurrentFrameRT((int)HDCameraFrameHistoryType.Exposure);
            return texture != null ? texture.rt : null;
        }

        // A camera on the screen that only draws the dome image, centred, black around (HDRP renders nothing for it).
        // It runs before the projection composes the frame, so the Game view is one frame behind; the copy is not.
        Camera CreateView()
        {
            var go = new GameObject("Dome View") { hideFlags = HideFlags.DontSave };
            var view = go.AddComponent<Camera>();
            view.cullingMask = 0;
            view.depth = 100;
            var data = go.AddComponent<HDAdditionalCameraData>();
            data.customRender += Draw;
            return view;
        }

        void Draw(ScriptableRenderContext context, HDCamera hdCamera)
        {
            var output = Output != null && target != null ? target : Output;
            var command = CommandBufferPool.Get("Dome View");
            command.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            command.ClearRenderTarget(true, true, Color.black);
            if (output != null)
            {
                Rect screen = hdCamera.camera.pixelRect;
                float scale = Mathf.Min(screen.width / output.width, screen.height / output.height);
                float width = output.width * scale, height = output.height * scale;
                command.SetViewport(new Rect(screen.center.x - width * 0.5f, screen.center.y - height * 0.5f, width, height));
                // The screen's rows run the other way from a render texture's: HDRP flips its own final image too
                Blitter.BlitQuad(command, output, new Vector4(1f, -1f, 0f, 1f), new Vector4(1f, 1f, 0f, 0f), 0, true);
            }
            context.ExecuteCommandBuffer(command);
            CommandBufferPool.Release(command);
        }
    }
}
