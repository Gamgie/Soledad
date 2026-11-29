using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Splines;
using UnityEngine.Timeline;

namespace Soledad
{
    /// <summary>
    /// Turns a Spaceship camera take into an editable Spline camera ride (menu Soledad > Takes > Convert Camera Take To
    /// Spline Path): the take's path becomes the act's <see cref="ActCameraPath"/> spline with as few knots as possible
    /// (auto tangents, within <see cref="PositionTolerance"/>), its timing the Spline camera's progress keys, and its
    /// rotation <see cref="SplineCameraLook"/> world angles, both with as few keys as possible: keys placed one by one
    /// where the curve is worst, values and tangents solved by least squares over every sample (free tangents: the
    /// shape lives in the tangents, so few keys stay smooth and easy to edit), within <see cref="ProgressTolerance"/>
    /// and <see cref="AngleTolerance"/>. The look can be retimed (<see cref="LookRetimeSource"/> shown at
    /// <see cref="LookRetimeTarget"/>, eased in over <see cref="LookRetimeEaseStart"/>..<see cref="LookRetimeEaseEnd"/>,
    /// shifted by the same amount after). Written into the act Timeline: a
    /// "Spline Camera target" track in each camera group (clip &lt;Timeline&gt;_CameraPath.anim, shared), the Camera
    /// Controller keyed to Spline (followZOffset 0, the take's fov and noise), the take group muted (kept), and the act's
    /// FilmTimeline set to rideSpline. Uses the selected PlayableDirector, or the act Timeline of the open act scene that
    /// has an ActCameraPath; converts its last camera take group.
    /// </summary>
    static class TakeToCameraPath
    {
        const float SampleRate = 60f;
        public static float PositionTolerance = 0.5f;   // m, spline to recorded path
        public static float ProgressTolerance = 1f;     // m along the path, progress keys to the recorded timing
        public static float AngleTolerance = 3f;        // degrees per Euler angle
        // Retime the look (Timeline seconds): what the take looks at at Source is shown at Target; the shift eases in
        // over EaseStart..EaseEnd (smoothstep) and stays after. Source == Target: no retime.
        public static float LookRetimeSource, LookRetimeTarget, LookRetimeEaseStart, LookRetimeEaseEnd;

        [MenuItem("Soledad/Takes/Convert Camera Take To Spline Path")]
        static void Convert()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("Convert Camera Take: not in Play mode."); return; }
            var path = Object.FindObjectsByType<ActCameraPath>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            if (path == null) { Debug.LogWarning("Convert Camera Take: no ActCameraPath in the open scenes (add one on a SplineContainer of the act)."); return; }
            var director = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<PlayableDirector>() : null;
            if (director == null) director = FindActDirector(path);
            if (director == null) { Debug.LogWarning("Convert Camera Take: select the act's Film Timeline (PlayableDirector)."); return; }
            Run(director, path);
        }

        // The FilmTimeline of the act whose root holds the path (root named "ActN_...")
        static PlayableDirector FindActDirector(ActCameraPath path)
        {
            string root = path.transform.root.name;
            if (root.Length < 4 || !root.StartsWith("Act") || !char.IsDigit(root[3])) return null;
            int act = root[3] - '0';
            foreach (var ft in Object.FindObjectsByType<FilmTimeline>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (ft.act == act) return ft.director;
            return null;
        }

        public static void Run(PlayableDirector director, ActCameraPath path)
        {
            var timeline = director.playableAsset as TimelineAsset;
            var controller = Object.FindFirstObjectByType<Oxipital.CameraController>(FindObjectsInactive.Include);
            var splineCamera = controller != null ? controller.splineCamera : null;
            if (timeline == null || splineCamera == null) { Debug.LogWarning("Convert Camera Take: no Timeline or no Spline camera."); return; }

            // ---- the last camera take: its Spaceship target clip (Transform position and Euler angles)
            AnimationTrack shipTrack = null, controllerTrack = null;
            GroupTrack take = null;
            foreach (var track in timeline.GetOutputTracks())
            {
                if (!(track is AnimationTrack at) || !TakeRecorder.IsTakeGroup(track.parent as TrackAsset)) continue;
                var bound = director.GetGenericBinding(track) as Component;
                if (bound == null) continue;
                if (bound.GetComponent<Oxipital.SpaceshipMovement>() != null && at.GetClips().Any())
                {
                    shipTrack = at;
                    take = track.parent as GroupTrack;
                }
            }
            if (shipTrack == null) { Debug.LogWarning("Convert Camera Take: no camera take on the Spaceship target in " + timeline.name + "."); return; }
            foreach (var track in take.GetChildTracks())
                if (track is AnimationTrack at && director.GetGenericBinding(track) is Component c && c.GetComponent<Oxipital.CameraController>() != null)
                    controllerTrack = at;

            var shipClip = shipTrack.GetClips().First();
            var anim = shipClip.animationClip;
            AnimationCurve Curve(AnimationClip clip, string property)
            {
                foreach (var b in AnimationUtility.GetCurveBindings(clip))
                    if (b.propertyName == property) return AnimationUtility.GetEditorCurve(clip, b);
                return null;
            }
            var px = Curve(anim, "m_LocalPosition.x"); var py = Curve(anim, "m_LocalPosition.y"); var pz = Curve(anim, "m_LocalPosition.z");
            var ex = Curve(anim, "localEulerAnglesRaw.x"); var ey = Curve(anim, "localEulerAnglesRaw.y"); var ez = Curve(anim, "localEulerAnglesRaw.z");
            if (px == null || ex == null) { Debug.LogWarning("Convert Camera Take: the take has no position or angles."); return; }
            var shipTransform = ((Component)director.GetGenericBinding(shipTrack)).transform;
            Transform parent = shipTransform.parent;

            // Samples over the take's keys, in Timeline time
            float lastKey = Mathf.Max(px.keys[px.length - 1].time, ex.keys[ex.length - 1].time);
            double start = shipClip.start, end = System.Math.Min(shipClip.start + lastKey - shipClip.clipIn, timeline.duration);
            int n = Mathf.Max(2, (int)((end - start) * SampleRate) + 1);
            var times = new double[n];
            var world = new Vector3[n];
            var euler = new Vector3[n];
            Quaternion parentRotation = parent != null ? parent.rotation : Quaternion.identity;
            bool parentLevel = Quaternion.Angle(parentRotation, Quaternion.identity) < 1e-3f;
            for (int i = 0; i < n; i++)
            {
                double t = start + (end - start) * i / (n - 1);
                float local = (float)(t - shipClip.start + shipClip.clipIn);
                times[i] = t;
                var lp = new Vector3(px.Evaluate(local), py.Evaluate(local), pz.Evaluate(local));
                world[i] = parent != null ? parent.TransformPoint(lp) : lp;
                // The look, retimed: sampled later in the take when Source > Target (the turn comes earlier)
                float shift = LookRetimeSource - LookRetimeTarget;
                float lookLocal = local;
                if (shift != 0f)
                {
                    float w = LookRetimeEaseEnd > LookRetimeEaseStart ? Mathf.Clamp01(((float)t - LookRetimeEaseStart) / (LookRetimeEaseEnd - LookRetimeEaseStart)) : ((float)t >= LookRetimeEaseStart ? 1f : 0f);
                    lookLocal = Mathf.Clamp(local + shift * w * w * (3f - 2f * w), 0f, lastKey);
                }
                var le = new Vector3(ex.Evaluate(lookLocal), ey.Evaluate(lookLocal), ez.Evaluate(lookLocal));
                euler[i] = parentLevel ? le : Unwrap((parentRotation * Quaternion.Euler(le)).eulerAngles, i > 0 ? euler[i - 1] : Vector3.zero, i > 0);
            }

            // ---- the spline (container space: its position and rotation, as SplineMovement samples it)
            var container = path.Container;
            Transform ct = container.transform;
            var points = new float3[n];
            for (int i = 0; i < n; i++) points[i] = Quaternion.Inverse(ct.rotation) * (world[i] - ct.position);
            var knots = FitKnots(points, out float maxError);
            Spline spline = Build(knots, points);

            Undo.RecordObject(container, "Convert Camera Take");
            var target = container.Splines.Count > 0 ? container.Spline : container.AddSpline();
            target.Clear();
            foreach (var k in knots) target.Add(new BezierKnot(points[k]), TangentMode.AutoSmooth);
            target.Closed = false;
            EditorUtility.SetDirty(container);
            EditorSceneManager.MarkSceneDirty(container.gameObject.scene);

            // ---- timing: progress of each sample on its own segment, then the fewest keys
            // Distance along the spline = the curves before + the length of this curve up to the point (measured: a
            // Bezier's parameter does not advance with distance, CurveToSplineT assumed it did and put the timing up to
            // 2 m off on long curves)
            spline = target;
            float length = spline.GetLength();
            var progress = new float[n];
            float before = 0f;
            for (int s = 0; s + 1 < knots.Count; s++)
            {
                var curve = spline.GetCurve(s);
                float curveLength = spline.GetCurveLength(s);
                float measured = LengthTo(curve, 1f);
                for (int i = knots[s]; i <= knots[s + 1]; i++)
                {
                    float u = i == knots[s] ? 0f : i == knots[s + 1] ? 1f : Nearest(curve, points[i], out _);
                    float along = measured > 0f ? LengthTo(curve, u) / measured * curveLength : 0f;
                    progress[i] = (before + along) / length;
                }
                before += curveLength;
            }
            var progressCurve = Reduce(times, progress, ProgressTolerance / Mathf.Max(length, 1e-3f));
            var pitch = Reduce(times, euler.Select(e => e.x).ToArray(), AngleTolerance);
            ReduceYawRoll(times, euler.Select(e => e.y).ToArray(), euler.Select(e => e.z).ToArray(), AngleTolerance, out var yaw, out var roll);

            // ---- the camera path clip, shared by the camera groups
            float duration = (float)timeline.duration;
            string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(timeline)).Replace('\\', '/');
            string clipPath = folder + "/" + timeline.name + "_CameraPath.anim";
            var pathClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (pathClip == null)
            {
                pathClip = new AnimationClip { name = timeline.name + "_CameraPath" };
                AssetDatabase.CreateAsset(pathClip, clipPath);
            }
            pathClip.ClearCurves();
            var sm = typeof(Oxipital.SplineMovement);
            var look = typeof(SplineCameraLook);
            Set(pathClip, sm, "useProgress", Constant(1f, duration));
            Set(pathClip, sm, "progress", progressCurve);
            Set(pathClip, sm, "rotationDamping", Constant(0f, duration));
            Set(pathClip, sm, "offset.x", Constant(0f, duration));
            Set(pathClip, sm, "offset.y", Constant(0f, duration));
            Set(pathClip, sm, "offset.z", Constant(0f, duration));
            Set(pathClip, sm, "driftPosition", Constant(0f, duration));
            Set(pathClip, sm, "driftRotation", Constant(0f, duration));
            Set(pathClip, look, "weight", Constant(1f, duration));
            Set(pathClip, look, "pitch", pitch);
            Set(pathClip, look, "yaw", yaw);
            Set(pathClip, look, "roll", roll);
            EditorUtility.SetDirty(pathClip);

            // ---- Spline camera target: the look component, a track per camera group; Camera Controller to Spline
            if (splineCamera.GetComponent<SplineCameraLook>() == null)
            {
                Undo.AddComponent<SplineCameraLook>(splineCamera.gameObject);
                EditorSceneManager.MarkSceneDirty(splineCamera.gameObject.scene);
            }
            var targetAnimator = splineCamera.GetComponent<Animator>() ?? Undo.AddComponent<Animator>(splineCamera.gameObject);
            var controllerAnimator = controller.GetComponent<Animator>() ?? Undo.AddComponent<Animator>(controller.gameObject);
            float fov = controller.fov, noiseGain = controller.cameraNoiseGain, noiseFrequency = controller.cameraNoiseFrequency;
            if (controllerTrack != null && controllerTrack.GetClips().Any())
            {
                var cc = controllerTrack.GetClips().First().animationClip;
                fov = First(Curve(cc, "fov"), fov);
                noiseGain = First(Curve(cc, "cameraNoiseGain"), noiseGain);
                noiseFrequency = First(Curve(cc, "cameraNoiseFrequency"), noiseFrequency);
            }

            Undo.RecordObject(timeline, "Convert Camera Take");
            foreach (var group in timeline.GetRootTracks().OfType<GroupTrack>())
            {
                if (group.name != Film.FlatCameraGroup && group.name != Film.DomeCameraGroup) continue;
                var track = group.GetChildTracks().OfType<AnimationTrack>().FirstOrDefault(t => t.name == "Spline Camera target")
                            ?? timeline.CreateTrack<AnimationTrack>(group, "Spline Camera target");
                foreach (var old in track.GetClips().ToList()) timeline.DeleteClip(old);
                var tc = track.CreateClip(pathClip);
                tc.start = 0;
                tc.duration = duration;
                tc.displayName = "Camera Path";
                SetInternal(tc, nameof(TimelineClip.preExtrapolationMode), TimelineClip.ClipExtrapolation.Hold);
                SetInternal(tc, nameof(TimelineClip.postExtrapolationMode), TimelineClip.ClipExtrapolation.Hold);
                director.SetGenericBinding(track, targetAnimator);

                var cameraTrack = group.GetChildTracks().OfType<AnimationTrack>().FirstOrDefault(t => t.name == "Camera Controller");
                if (cameraTrack != null)
                {
                    var infinite = cameraTrack.infiniteClip;
                    if (infinite == null)
                    {
                        infinite = new AnimationClip { name = "Recorded" };
                        AssetDatabase.AddObjectToAsset(infinite, timeline);
                        var so = new SerializedObject(cameraTrack);
                        so.FindProperty("m_InfiniteClip").objectReferenceValue = infinite;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                    var ccType = typeof(Oxipital.CameraController);
                    var typeBinding = EditorCurveBinding.DiscreteCurve("", ccType, "cameraType");
                    float splineBits = System.BitConverter.Int32BitsToSingle((int)Oxipital.CameraController.CameraMovementType.Spline);
                    var typeCurve = new AnimationCurve(new Keyframe(0f, splineBits));
                    AnimationUtility.SetEditorCurve(infinite, typeBinding, typeCurve);
                    Set(infinite, ccType, "followZOffset", Constant(0f, 0f));
                    Set(infinite, ccType, "fov", Constant(fov, 0f));
                    Set(infinite, ccType, "cameraNoiseGain", Constant(noiseGain, 0f));
                    Set(infinite, ccType, "cameraNoiseFrequency", Constant(noiseFrequency, 0f));
                    EditorUtility.SetDirty(infinite);
                    director.SetGenericBinding(cameraTrack, controllerAnimator);
                }
            }
            take.muted = true;
            EditorUtility.SetDirty(timeline);

            var film = director.GetComponent<FilmTimeline>();
            if (film != null && !film.rideSpline)
            {
                Undo.RecordObject(film, "Convert Camera Take");
                film.rideSpline = true;
                film.startDistance = 0f;
                EditorUtility.SetDirty(film);
            }
            EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            AssetDatabase.SaveAssets();
            if (director.playableGraph.IsValid()) director.RebuildGraph();

            Debug.Log($"Convert Camera Take: {take.name} ({n} samples, {length:0.0} m) -> {knots.Count} knots (max {maxError:0.000} m off), " +
                      $"progress {progressCurve.length} keys, look {pitch.length} / {yaw.length} / {roll.length} keys. {take.name} muted; " +
                      $"{clipPath}; save the scenes.", container);
        }

        // ---- spline fit: knots at recorded samples, auto tangents, fewest knots within the tolerance

        static List<int> FitKnots(float3[] p, out float maxError)
        {
            int n = p.Length;
            var knots = new List<int> { 0, n - 1 };
            // Add the worst sample of every segment out of tolerance, until all fit
            for (int pass = 0; pass < 200; pass++)
            {
                var spline = Build(knots, p);
                var add = new List<int>();
                for (int s = 0; s + 1 < knots.Count; s++)
                {
                    int worst = WorstSample(spline.GetCurve(s), p, knots[s], knots[s + 1], out float error);
                    if (error > PositionTolerance && worst > knots[s] && worst < knots[s + 1]) add.Add(worst);
                }
                if (add.Count == 0) break;
                knots.AddRange(add);
                knots.Sort();
            }
            // Then drop every knot whose removal keeps its neighbourhood within tolerance
            for (int k = 1; k < knots.Count - 1; k++)
            {
                var trial = new List<int>(knots);
                trial.RemoveAt(k);
                var spline = Build(trial, p);
                bool fits = true;
                for (int s = Mathf.Max(0, k - 3); s < Mathf.Min(trial.Count - 1, k + 2) && fits; s++)
                {
                    WorstSample(spline.GetCurve(s), p, trial[s], trial[s + 1], out float error);
                    fits = error <= PositionTolerance;
                }
                if (fits) { knots = trial; k--; }
            }
            var final = Build(knots, p);
            maxError = 0f;
            for (int s = 0; s + 1 < knots.Count; s++)
            {
                WorstSample(final.GetCurve(s), p, knots[s], knots[s + 1], out float error);
                maxError = Mathf.Max(maxError, error);
            }
            return knots;
        }

        static Spline Build(List<int> knots, float3[] p)
        {
            var s = new Spline();
            foreach (var k in knots) s.Add(new BezierKnot(p[k]), TangentMode.AutoSmooth);
            return s;
        }

        static int WorstSample(BezierCurve curve, float3[] p, int a, int b, out float worstError)
        {
            int worst = -1;
            worstError = 0f;
            for (int i = a + 1; i < b; i++)
            {
                Nearest(curve, p[i], out float d);
                if (d > worstError) { worstError = d; worst = i; }
            }
            return worst;
        }

        // Parameter of the point of the curve nearest to p (coarse search, then golden-section refinement)
        static float Nearest(BezierCurve curve, float3 p, out float distance)
        {
            const int Coarse = 24;
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i <= Coarse; i++)
            {
                float d = math.distancesq(CurveUtility.EvaluatePosition(curve, i / (float)Coarse), p);
                if (d < bestD) { bestD = d; best = i; }
            }
            float lo = Mathf.Max(0, best - 1) / (float)Coarse, hi = Mathf.Min(Coarse, best + 1) / (float)Coarse;
            const float g = 0.618034f;
            float x1 = hi - g * (hi - lo), x2 = lo + g * (hi - lo);
            float f1 = math.distancesq(CurveUtility.EvaluatePosition(curve, x1), p), f2 = math.distancesq(CurveUtility.EvaluatePosition(curve, x2), p);
            for (int it = 0; it < 30; it++)
            {
                if (f1 < f2) { hi = x2; x2 = x1; f2 = f1; x1 = hi - g * (hi - lo); f1 = math.distancesq(CurveUtility.EvaluatePosition(curve, x1), p); }
                else { lo = x1; x1 = x2; f1 = f2; x2 = lo + g * (hi - lo); f2 = math.distancesq(CurveUtility.EvaluatePosition(curve, x2), p); }
            }
            float u = 0.5f * (lo + hi);
            distance = math.distance(CurveUtility.EvaluatePosition(curve, u), p);
            return u;
        }

        // Length of a curve from its start to parameter u (polyline of 256 steps over the whole curve)
        static float LengthTo(BezierCurve curve, float u)
        {
            const int Steps = 256;
            int count = Mathf.Max(1, Mathf.CeilToInt(u * Steps));
            float length = 0f;
            float3 previous = CurveUtility.EvaluatePosition(curve, 0f);
            for (int i = 1; i <= count; i++)
            {
                float3 p = CurveUtility.EvaluatePosition(curve, u * i / count);
                length += math.distance(previous, p);
                previous = p;
            }
            return length;
        }

        // ---- curves: the fewest keys within the tolerance of every sample. Seeded with keys through the samples where
        // the curve is worst, then each key removed if the rest still fits once their values and slopes are solved by
        // least squares over all samples (Hermite segments, as AnimationCurve evaluates them): a few keys carry the
        // motion in their tangents (free, not broken). Key times snap to the Timeline's frames. The first and last
        // samples are held (weighted).

        const double FrameRate = 60.0;

        static AnimationCurve Reduce(double[] t, float[] v, float tolerance) => Reduce(t, new[] { v }, tolerance)[0];

        // Several channels on the same keys (each within the tolerance)
        static AnimationCurve[] Reduce(double[] t, float[][] channels, float tolerance)
        {
            int c = channels.Length;
            // Seed: keys through the samples (clamped auto tangents) added where a channel is worst, which always
            // converges; adding keys to a least-squares fit did not (its keys sit off the samples, and the worst sample
            // ended up next to the newest key, over and over)
            var keys = Interpolating(t, channels, tolerance);
            var values = new double[c][];
            var slopes = new double[c][];
            bool fits = true;
            for (int ch = 0; ch < c; ch++)
            {
                Solve(t, channels[ch], keys, out values[ch], out slopes[ch]);
                fits &= Worst(t, channels[ch], keys, values[ch], slopes[ch], tolerance) < 0;
            }
            if (!fits)
                for (int ch = 0; ch < c; ch++)
                {
                    // The least-squares fit misses somewhere: the seed's own keys (through the samples)
                    var seeded = Make(t, channels[ch], keys);
                    values[ch] = seeded.keys.Select(k => (double)k.value).ToArray();
                    slopes[ch] = seeded.keys.Select(k => (double)k.inTangent).ToArray();
                }
            for (int k = 1; k < keys.Count - 1; k++)
            {
                var trial = new List<int>(keys);
                trial.RemoveAt(k);
                var tv = new double[c][];
                var ts = new double[c][];
                bool ok = true;
                for (int ch = 0; ch < c && ok; ch++)
                {
                    Solve(t, channels[ch], trial, out tv[ch], out ts[ch]);
                    ok = Worst(t, channels[ch], trial, tv[ch], ts[ch], tolerance) < 0;
                }
                if (!ok) continue;
                keys = trial;
                values = tv;
                slopes = ts;
                k--;
            }
            var curves = new AnimationCurve[c];
            for (int ch = 0; ch < c; ch++)
            {
                var frames = new Keyframe[keys.Count];
                for (int k = 0; k < keys.Count; k++)
                    frames[k] = new Keyframe((float)KeyTime(t, keys[k]), (float)values[ch][k], (float)slopes[ch][k], (float)slopes[ch][k]);
                curves[ch] = Free(new AnimationCurve(frames));
            }
            return curves;
        }

        static AnimationCurve Free(AnimationCurve curve)
        {
            for (int k = 0; k < curve.length; k++)
            {
                AnimationUtility.SetKeyBroken(curve, k, false);
                AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.Free);
                AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.Free);
            }
            return curve;
        }

        // Yaw and roll fitted as their sum and difference on shared keys. Looking straight up or down (pitch near
        // +-90) only their sum (up) or difference (down) shows: the camera then swings yaw and roll by 120 degrees
        // against each other (Act 3, the turn, looking up), and two curves fitted apart missed by different amounts,
        // which showed as a wobble of the turn. Fitted as sum and difference, the hidden swing lives in one curve and
        // the visible part is one smooth fit; yaw and roll are exactly half their sum and difference (same keys).
        static void ReduceYawRoll(double[] t, float[] yaw, float[] roll, float tolerance, out AnimationCurve yawCurve, out AnimationCurve rollCurve)
        {
            int n = yaw.Length;
            var sum = new float[n];
            var difference = new float[n];
            for (int i = 0; i < n; i++) { sum[i] = yaw[i] + roll[i]; difference[i] = yaw[i] - roll[i]; }
            var fit = Reduce(t, new[] { sum, difference }, tolerance);
            var yk = new Keyframe[fit[0].length];
            var rk = new Keyframe[fit[0].length];
            for (int k = 0; k < yk.Length; k++)
            {
                Keyframe a = fit[0].keys[k], b = fit[1].keys[k];
                yk[k] = new Keyframe(a.time, 0.5f * (a.value + b.value), 0.5f * (a.inTangent + b.inTangent), 0.5f * (a.outTangent + b.outTangent));
                rk[k] = new Keyframe(a.time, 0.5f * (a.value - b.value), 0.5f * (a.inTangent - b.inTangent), 0.5f * (a.outTangent - b.outTangent));
            }
            yawCurve = Free(new AnimationCurve(yk));
            rollCurve = Free(new AnimationCurve(rk));
        }

        static List<int> Interpolating(double[] t, float[][] channels, float tolerance)
        {
            int n = channels[0].Length;
            var keep = new List<int> { 0, n - 1 };
            for (int pass = 0; pass < 500; pass++)
            {
                var curves = channels.Select(v => Make(t, v, keep)).ToArray();
                var add = new List<int>();
                for (int s = 0; s + 1 < keep.Count; s++)
                {
                    int worst = -1;
                    float worstError = tolerance;
                    for (int i = keep[s] + 1; i < keep[s + 1]; i++)
                        for (int ch = 0; ch < channels.Length; ch++)
                        {
                            float e = Mathf.Abs(curves[ch].Evaluate((float)t[i]) - channels[ch][i]);
                            if (e > worstError) { worstError = e; worst = i; }
                        }
                    if (worst >= 0) add.Add(worst);
                }
                if (add.Count == 0) break;
                keep.AddRange(add);
                keep.Sort();
            }
            return keep;
        }

        static AnimationCurve Make(double[] t, float[] v, List<int> keys)
        {
            var curve = new AnimationCurve(keys.Select(i => new Keyframe((float)KeyTime(t, i), v[i])).ToArray());
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            }
            return curve;
        }

        static double KeyTime(double[] t, int i) => i == 0 || i == t.Length - 1 ? t[i] : System.Math.Round(t[i] * FrameRate) / FrameRate;

        // Hermite basis of sample i in the segment of keys a..b
        static void Basis(double ti, double ta, double tb, out double h00, out double h10, out double h01, out double h11)
        {
            double dt = tb - ta, s = dt > 0 ? (ti - ta) / dt : 0, s2 = s * s, s3 = s2 * s;
            h00 = 2 * s3 - 3 * s2 + 1;
            h10 = (s3 - 2 * s2 + s) * dt;
            h01 = -2 * s3 + 3 * s2;
            h11 = (s3 - s2) * dt;
        }

        // Least squares: unknowns (value, slope) per key
        static void Solve(double[] t, float[] v, List<int> keys, out double[] values, out double[] slopes)
        {
            int m = keys.Count, size = 2 * m;
            var A = new double[size, size];
            var b = new double[size];
            int seg = 0;
            for (int i = 0; i < v.Length; i++)
            {
                while (seg < m - 2 && i > keys[seg + 1]) seg++;
                double ta = KeyTime(t, keys[seg]), tb = KeyTime(t, keys[seg + 1]);
                Basis(t[i], ta, tb, out double h00, out double h10, out double h01, out double h11);
                double w = i == 0 || i == v.Length - 1 ? 1000.0 : 1.0;
                int o = 2 * seg;
                double[] row = { h00, h10, h01, h11 };
                for (int r = 0; r < 4; r++)
                {
                    b[o + r] += w * row[r] * v[i];
                    for (int c = 0; c < 4; c++) A[o + r, o + c] += w * row[r] * row[c];
                }
            }
            for (int k = 0; k < m; k++) A[2 * k + 1, 2 * k + 1] += 1e-6;   // slopes of empty segments stay defined
            var x = SolveLinear(A, b);
            values = new double[m];
            slopes = new double[m];
            for (int k = 0; k < m; k++) { values[k] = x[2 * k]; slopes[k] = x[2 * k + 1]; }
        }

        // Sample with the largest error above the tolerance (-1 if all fit)
        static int Worst(double[] t, float[] v, List<int> keys, double[] values, double[] slopes, float tolerance)
        {
            int worst = -1, seg = 0;
            double worstError = tolerance;
            for (int i = 0; i < v.Length; i++)
            {
                while (seg < keys.Count - 2 && i > keys[seg + 1]) seg++;
                double ta = KeyTime(t, keys[seg]), tb = KeyTime(t, keys[seg + 1]);
                Basis(t[i], ta, tb, out double h00, out double h10, out double h01, out double h11);
                double f = h00 * values[seg] + h10 * slopes[seg] + h01 * values[seg + 1] + h11 * slopes[seg + 1];
                double e = System.Math.Abs(f - v[i]);
                if (e > worstError) { worstError = e; worst = i; }
            }
            return worst;
        }

        // Gaussian elimination with partial pivoting
        static double[] SolveLinear(double[,] A, double[] b)
        {
            int n = b.Length;
            for (int c = 0; c < n; c++)
            {
                int p = c;
                for (int r = c + 1; r < n; r++) if (System.Math.Abs(A[r, c]) > System.Math.Abs(A[p, c])) p = r;
                if (p != c)
                {
                    for (int k = 0; k < n; k++) { double tmp = A[c, k]; A[c, k] = A[p, k]; A[p, k] = tmp; }
                    double tb = b[c]; b[c] = b[p]; b[p] = tb;
                }
                double d = A[c, c];
                if (System.Math.Abs(d) < 1e-14) continue;
                for (int r = c + 1; r < n; r++)
                {
                    double f = A[r, c] / d;
                    if (f == 0) continue;
                    for (int k = c; k < n; k++) A[r, k] -= f * A[c, k];
                    b[r] -= f * b[c];
                }
            }
            var x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double s = b[r];
                for (int k = r + 1; k < n; k++) s -= A[r, k] * x[k];
                x[r] = System.Math.Abs(A[r, r]) < 1e-14 ? 0 : s / A[r, r];
            }
            return x;
        }

        static AnimationCurve Constant(float value, float duration)
        {
            var curve = duration > 0f ? new AnimationCurve(new Keyframe(0f, value), new Keyframe(duration, value)) : new AnimationCurve(new Keyframe(0f, value));
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
            }
            return curve;
        }

        static void Set(AnimationClip clip, System.Type type, string property, AnimationCurve curve) =>
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", type, property), curve);

        static float First(AnimationCurve curve, float fallback) => curve != null && curve.length > 0 ? curve.keys[0].value : fallback;

        static Vector3 Unwrap(Vector3 angles, Vector3 previous, bool hasPrevious)
        {
            if (!hasPrevious) return angles;
            return new Vector3(previous.x + Mathf.DeltaAngle(previous.x, angles.x), previous.y + Mathf.DeltaAngle(previous.y, angles.y), previous.z + Mathf.DeltaAngle(previous.z, angles.z));
        }

        static void SetInternal(object target, string property, object value)
        {
            target.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(target, value);
        }
    }
}
