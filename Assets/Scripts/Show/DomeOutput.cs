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
    /// (<see cref="Film.domeBloom"/>). Does nothing while the projection is on Standard (16:9).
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

        Film _film;
        Camera _view;
        bool _subscribed;
        readonly List<HDAdditionalCameraData> _faces = new();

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
            if (output == null || target == null) return;
            Graphics.Blit(output, target);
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
            var output = Output;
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
