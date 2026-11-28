using System.Collections.Generic;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// Act 3: light bulbs rising from the deep. Launches <see cref="RisingBulb"/>s at <see cref="spawnRate"/> per second,
    /// each from one of the spawn points (the children of this object, placed by hand on the cave floor: move, add or
    /// remove them freely) offset by up to <see cref="spawnRadius"/>, with its own life, rise speed and drift drawn
    /// between the min and max values. The bulbs are pooled (created when the act starts, up to <see cref="maxBulbs"/>,
    /// reused, never destroyed during the show). Play mode only.
    /// Deterministic: the same at every Play, whatever the frame rate. Time is the film clock
    /// (<see cref="FilmTimeline.TryGetClock"/>: the act Timeline's time, 0 until it starts) or, with no Timeline (live
    /// show), game time. Each launch happens at its exact time within the frame (the spawn rate integrated between
    /// frames, taken as linear from one frame's value to the next), each bulb is placed from its age on that clock
    /// (nothing accumulated per frame), a full pool delays a launch to the exact end of the first bulb to finish, and
    /// the bulb used is the free one with the lowest index. Random draws come from a seeded generator, in launch order.
    /// Jumping back in time (Timeline scrubbed back) starts over from there, with nothing in flight.
    /// </summary>
    [DefaultExecutionOrder(-10)]   // before the bulbs
    public class BulbSpawner : MonoBehaviour
    {
        [Tooltip("The bulb to launch (Prefabs/Rising Bulb).")]
        public RisingBulb bulbPrefab;

        [Header("Spawn")]
        [Animate] [Tooltip("Bulbs launched per second.")]
        [Range(0f, 20f)] public float spawnRate = 0.5f;
        [Tooltip("Random offset around the spawn point (m, horizontal).")]
        public float spawnRadius = 1.5f;
        [Tooltip("Most bulbs alive at once, live. When reached, a launch waits for the first bulb to finish. Lowered: bulbs in flight end their life.")]
        [Min(0)] public int maxBulbs = 48;
        public int seed = 0;

        [Header("Random per bulb (min, max)")]
        [Animate] [Tooltip("Seconds from launch to the end of the fade out.")]
        public float lifeMin = 25f;
        [Animate] public float lifeMax = 45f;
        [Animate] [Tooltip("Rising speed (m/s).")]
        public float riseSpeedMin = 1.5f;
        [Animate] public float riseSpeedMax = 3.5f;
        [Animate] [Tooltip("Sideways drift (m, on X and Z).")]
        public float driftMin = 0.5f;
        [Animate] public float driftMax = 3f;

        [Header("Look (all bulbs, live)")]
        [ColorUsage(false)] public Color color = new Color(1f, 0.38f, 0.16f);
        [Tooltip("Luminous power of each bulb (lumen) at full life.")]
        public float intensity = 6000f;
        [Tooltip("Distance each light reaches (m).")]
        public float range = 25f;
        [Tooltip("Bulb diameter (m) at full life.")]
        public float size = 0.5f;
        [Tooltip("Bulb brightness for the light's colour.")]
        public float meshEmission = 6f;
        public bool volumetric = true;
        public float volumetricIntensity = 1.5f;
        [Tooltip("Costly: each shadowed point light redraws the scene 6 times.")]
        public bool shadows = false;

        /// <summary>Every pooled bulb, in pool order (a bulb keeps its index for the whole Play session); active = in flight.</summary>
        public IReadOnlyList<RisingBulb> Bulbs => _all;

        /// <summary>Launch time of pooled bulb <paramref name="index"/> on the spawner's clock (s).</summary>
        public double LaunchTimeOf(int index) => _launchTime[index];

        /// <summary>Bulbs launched since the start (or the last jump back).</summary>
        public int Launched => _launched;

        readonly List<RisingBulb> _all = new List<RisingBulb>();
        readonly List<Transform> _points = new List<Transform>();
        // Per pooled bulb (same index as _all): its launch and end times on the spawner's clock (s)
        readonly List<double> _launchTime = new List<double>();
        readonly List<double> _endTime = new List<double>();
        // Launch requests (times) waiting for a free bulb, in order
        readonly List<double> _requests = new List<double>();
        static readonly System.Action<RisingBulb> NoFinish = b => { };
        Transform _pool;
        Unity.Mathematics.Random _random;
        float _pending;
        float _lastRate;
        int _launched;
        double _clock;
        double _gameClock;
        bool _clockStarted;
        bool _ready;

        void OnEnable()
        {
            if (!_ready) Prewarm();
            Restart(0);
            // The spawn points' markers (Prefabs/Spawn Point: an emissive sphere) only show in edit mode
            for (int i = 0; i < transform.childCount; i++)
                if (transform.GetChild(i) != _pool) HideMarkers(transform.GetChild(i));
        }

        static void HideMarkers(Transform point)
        {
            for (int j = 0; j < point.childCount; j++)
            {
                GameObject marker = point.GetChild(j).gameObject;
                if (marker.activeSelf) marker.SetActive(false);
            }
        }

        // The pool: created once, inactive, under a child "Bulbs (generated)" (never saved)
        void Prewarm()
        {
            if (bulbPrefab == null) return;
            _pool = new GameObject("Bulbs (generated)").transform;
            _pool.gameObject.hideFlags = HideFlags.DontSave;
            _pool.SetParent(transform, false);
            for (int i = 0; i < maxBulbs; i++) CreateBulb();
            _ready = true;
        }

        int CreateBulb()
        {
            RisingBulb bulb = Instantiate(bulbPrefab, _pool);
            bulb.name = "Bulb " + (_all.Count + 1);
            bulb.loop = false;
            bulb.externalClock = true;      // placed by its age on the spawner's clock (SetAge)
            bulb.finished = NoFinish;       // never launches itself when enabled
            bulb.gameObject.SetActive(false);
            _all.Add(bulb);
            _launchTime.Add(0);
            _endTime.Add(double.NegativeInfinity);
            return _all.Count - 1;
        }

        // Back to the start: nothing in flight, generator reseeded, clock read again on the next frame
        void Restart(double time)
        {
            _random = new Unity.Mathematics.Random((uint)(seed * 7919 + 1));
            _pending = 0f;
            _launched = 0;
            _requests.Clear();
            for (int i = 0; i < _all.Count; i++) Return(i);
            _clock = time;
            _lastRate = spawnRate;
            _clockStarted = false;
        }

        // The spawner's time: the film clock when a Timeline plays (or will), else game time. scheduleTime is the
        // director's own time (the one the controllers' values belong to), the return value the smoothed one
        double ReadClock(out double scheduleTime)
        {
            if (FilmTimeline.TryGetClock(out double t, out scheduleTime)) return t;
            _gameClock += Time.deltaTime;
            scheduleTime = _gameClock;
            return _gameClock;
        }

        void Update()
        {
            if (!_ready) return;
            // Two times. The director's own time schedules the launches: in Update it is still the time the director
            // evaluated at the end of the previous frame, the time the spawnRate pushed by the act controller (at the
            // start of this frame) belongs to. Measured: scheduling on the smoothed clock shifted the launches by 13 to
            // 17 ms between 45 and 12 fps, and pairing the rate with the time read a frame earlier by 50 ms between
            // steps of 1/30 and 1/12 s. The smoothed film clock places the bulbs (the director's time moves by audio
            // buffers in a preview: stepped motion).
            double place = ReadClock(out double now);
            if (!_clockStarted)
            {
                _clock = now;
                _lastRate = spawnRate;
                _clockStarted = true;
            }
            if (now < _clock - 0.05)                // scrubbed back: start over from there
            {
                Restart(now);
                _clock = now;
                _clockStarted = true;
            }

            // Launch requests at their exact times: the count grows by the rate integrated over the frame's interval
            // (the rate linear from the last frame's value to this one's), a launch where it reaches a whole number
            double from = _clock, dt = now - _clock;
            if (dt > 0)
            {
                float added = 0.5f * (_lastRate + spawnRate) * (float)dt;
                while (added > 0f && _pending + added >= 1f)
                {
                    float need = 1f - _pending;
                    double at = from + dt * (need / added);
                    _requests.Add(at);
                    added -= need;
                    dt = now - at;
                    from = at;
                    _pending = 0f;
                }
                if (added > 0f) _pending += added;
            }
            _lastRate = spawnRate;

            ServeRequests(now);
            _clock = now;

            // Every bulb in flight placed from its age on the smoothed clock, with the spawner's look (its end is on the
            // schedule's time, like its launch)
            for (int i = 0; i < _all.Count; i++)
            {
                RisingBulb bulb = _all[i];
                if (!bulb.gameObject.activeSelf) continue;
                if (now >= _endTime[i]) { Return(i); continue; }
                ApplyLook(bulb);
                bulb.SetAge((float)(place - _launchTime[i]));
            }
        }

        // Launches the waiting requests, in order: each at its own time or, the pool full then, at the end of the first
        // bulb to finish after it (if that is before now; otherwise the request waits for a later frame)
        void ServeRequests(double now)
        {
            int served = 0;
            while (served < _requests.Count)
            {
                double at = _requests[served];
                for (int i = 0; i < _all.Count; i++)
                    if (_all[i].gameObject.activeSelf && _endTime[i] <= at) Return(i);   // over by then: free again
                if (Alive() >= maxBulbs)
                {
                    double firstEnd = double.PositiveInfinity;
                    for (int i = 0; i < _all.Count; i++)
                        if (_all[i].gameObject.activeSelf && _endTime[i] < firstEnd) firstEnd = _endTime[i];
                    if (maxBulbs <= 0 || firstEnd > now) break;
                    _requests[served] = firstEnd;   // launched when that bulb ends (freed on the next pass)
                    continue;
                }
                Launch(at);
                served++;
            }
            if (served > 0) _requests.RemoveRange(0, served);
        }

        int Alive()
        {
            int n = 0;
            for (int i = 0; i < _all.Count; i++)
                if (_all[i].gameObject.activeSelf) n++;
            return n;
        }

        void Launch(double at)
        {
            // The free bulb with the lowest index, so the same bulb flies the same path at every Play; raised above
            // the pool, the pool grows (allocates once, only then)
            int index = -1;
            for (int i = 0; i < _all.Count && index < 0; i++)
                if (!_all[i].gameObject.activeSelf) index = i;
            if (index < 0) index = CreateBulb();

            // The spawn points are the other active children (read live: move, add or remove them while playing)
            _points.Clear();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child != _pool && child.gameObject.activeSelf) { _points.Add(child); HideMarkers(child); }
            }
            Vector3 start = transform.position;
            if (_points.Count > 0) start = _points[_random.NextInt(_points.Count)].position;
            Vector2 offset = _random.NextFloat2Direction() * (spawnRadius * Mathf.Sqrt(_random.NextFloat()));
            start += new Vector3(offset.x, 0f, offset.y);

            RisingBulb bulb = _all[index];
            bulb.life = _random.NextFloat(Mathf.Min(lifeMin, lifeMax), Mathf.Max(lifeMin, lifeMax));
            bulb.riseSpeed = _random.NextFloat(Mathf.Min(riseSpeedMin, riseSpeedMax), Mathf.Max(riseSpeedMin, riseSpeedMax));
            bulb.drift = _random.NextFloat(Mathf.Min(driftMin, driftMax), Mathf.Max(driftMin, driftMax));
            _launchTime[index] = at;
            _endTime[index] = at + bulb.life;
            ApplyLook(bulb);
            bulb.gameObject.SetActive(true);
            bulb.Launch(start, seed * 1000 + _launched++);
        }

        void ApplyLook(RisingBulb bulb)
        {
            bulb.color = color;
            bulb.intensity = intensity;
            bulb.range = range;
            bulb.size = size;
            bulb.meshEmission = meshEmission;
            bulb.volumetric = volumetric;
            bulb.volumetricIntensity = volumetricIntensity;
            bulb.shadows = shadows;
        }

        void Return(int index)
        {
            RisingBulb bulb = _all[index];
            if (bulb.gameObject.activeSelf) bulb.gameObject.SetActive(false);
            _endTime[index] = double.NegativeInfinity;
        }

        // The spawn points in the Scene view: their spread and the start of the rise
        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.9f);
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child == _pool || !child.gameObject.activeSelf) continue;
                Vector3 p = child.position;
                Gizmos.DrawSphere(p, 0.4f);
                Gizmos.DrawWireSphere(p, spawnRadius);
                Gizmos.DrawLine(p, p + Vector3.up * 6f);
            }
        }
    }
}
