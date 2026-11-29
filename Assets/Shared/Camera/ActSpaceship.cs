using System.Collections.Generic;
using Oxipital;
using UnityEngine;

namespace Soledad
{
    /// <summary>
    /// The Spaceship camera's flight settings for one act: put it anywhere under the act root. While the act is shown
    /// (Play mode), the Spaceship of Soledad_Main (Cameras/Spaceship Camera target) takes these thrusts, torques and,
    /// with <see cref="overrideDrag"/>, drags; when no act holds it any more, the Spaceship gets its own values back.
    /// All values are given when the act takes the Spaceship, then only those that change here: a value set on the
    /// Spaceship itself (Chataigne, Inspector) stays until the act's own value changes.
    /// One act holds the Spaceship at a time: the one with the highest weight (the incoming act halfway through a
    /// crossfade), the last enabled on a tie; when it changes, the Spaceship's own values come back first.
    /// The values are [Animate] (in Assets/Shared: they go to the controller of every act whose scene uses this, e.g.
    /// Show/Act3Controller.ActSpaceship_thrust): in Play mode the controller is the source of truth, edit them there.
    /// Edit mode: nothing is applied (the Spaceship only flies in Play mode, and Soledad_Main must not save an act's
    /// values).
    /// </summary>
    [DisallowMultipleComponent]
    public class ActSpaceship : MonoBehaviour
    {
        [Tooltip("Give these values to the Spaceship camera while the act is shown.")]
        public bool overrideSpaceship = true;

        [Header("Translation")]
        [Animate] [Range(0f, 200f)] public float thrust = 200f;
        [Animate] [Range(0f, 200f)] public float lateralThrust = 200f;
        [Animate] [Range(0f, 200f)] public float verticalThrust = 200f;

        [Header("Rotation")]
        [Animate] [Range(0f, 100f)] public float yawTorque = 30f;
        [Animate] [Range(0f, 100f)] public float pitchTorque = 30f;
        [Animate] [Range(0f, 100f)] public float rollTorque = 30f;

        [Header("Physics")]
        [Tooltip("Also give the drags (off: the Spaceship keeps its own, set in Soledad_Main or by Chataigne).")]
        public bool overrideDrag;
        [Animate] [Range(0f, 5f)] public float directionnalDrag = 0.756f;
        [Animate] [Range(0f, 5f)] public float angularDrag = 0.776f;

        struct Values
        {
            public float thrust, lateralThrust, verticalThrust, yawTorque, pitchTorque, rollTorque, directionnalDrag, angularDrag;

            public static Values From(SpaceshipMovement s) => new Values
            {
                thrust = s.thrust, lateralThrust = s.lateralThrust, verticalThrust = s.verticalThrust,
                yawTorque = s.yawTorque, pitchTorque = s.pitchTorque, rollTorque = s.rollTorque,
                directionnalDrag = s.directionnalDrag, angularDrag = s.angularDrag,
            };

            public void ApplyTo(SpaceshipMovement s)
            {
                s.thrust = thrust; s.lateralThrust = lateralThrust; s.verticalThrust = verticalThrust;
                s.yawTorque = yawTorque; s.pitchTorque = pitchTorque; s.rollTorque = rollTorque;
                s.directionnalDrag = directionnalDrag; s.angularDrag = angularDrag;
            }
        }

        static readonly List<ActSpaceship> _holders = new List<ActSpaceship>();
        static ActSpaceship _current;
        static SpaceshipMovement _ship;
        static Values _original;
        static bool _hasOriginal;
        static int _frame = -1;

        Act _act;
        Values _last;
        bool _lastDrag;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _holders.Clear();
            _current = null;
            _ship = null;
            _hasOriginal = false;
            _frame = -1;
        }

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            _act = GetComponentInParent<Act>(true);
            _holders.Remove(this);
            _holders.Add(this);
            _frame = -1;
            Drive();
        }

        void OnDisable()
        {
            if (!_holders.Remove(this)) return;
            _frame = -1;
            Drive();
        }

        // After the act controllers have pushed the frame's values (Update)
        void LateUpdate() => Drive();

        static void Drive()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;

            var active = Active();
            var ship = FindShip();
            if (ship == null)
            {
                _current = null;
                return;
            }

            if (active != _current)
            {
                // Back to the Spaceship's own values first (drags left by an act that set them...)
                if (_current != null || active == null) Restore(ship, active == null);
                _current = active;
                if (active == null) return;
                if (!_hasOriginal)
                {
                    _original = Values.From(ship);
                    _hasOriginal = true;
                }
                active.ApplyAll(ship);
            }
            else if (active != null) active.ApplyChanged(ship);
        }

        static ActSpaceship Active()
        {
            ActSpaceship best = null;
            float bestWeight = float.NegativeInfinity;
            for (int i = 0; i < _holders.Count; i++)
            {
                var holder = _holders[i];
                if (holder == null || !holder.overrideSpaceship) continue;
                float weight = holder._act != null ? holder._act.weight : 1f;
                if (weight >= bestWeight)
                {
                    best = holder;
                    bestWeight = weight;
                }
            }
            return best;
        }

        static void Restore(SpaceshipMovement ship, bool release)
        {
            if (!_hasOriginal) return;
            _original.ApplyTo(ship);
            if (release) _hasOriginal = false;
        }

        static SpaceshipMovement FindShip()
        {
            if (_ship != null) return _ship;
            var controller = FindFirstObjectByType<CameraController>(FindObjectsInactive.Include);
            _ship = controller != null && controller.spaceshipCamera != null
                ? controller.spaceshipCamera
                : FindFirstObjectByType<SpaceshipMovement>(FindObjectsInactive.Include);
            return _ship;
        }

        Values Current() => new Values
        {
            thrust = thrust, lateralThrust = lateralThrust, verticalThrust = verticalThrust,
            yawTorque = yawTorque, pitchTorque = pitchTorque, rollTorque = rollTorque,
            directionnalDrag = directionnalDrag, angularDrag = angularDrag,
        };

        void ApplyAll(SpaceshipMovement s)
        {
            _last = Current();
            _lastDrag = overrideDrag;
            s.thrust = thrust; s.lateralThrust = lateralThrust; s.verticalThrust = verticalThrust;
            s.yawTorque = yawTorque; s.pitchTorque = pitchTorque; s.rollTorque = rollTorque;
            if (overrideDrag)
            {
                s.directionnalDrag = directionnalDrag;
                s.angularDrag = angularDrag;
            }
        }

        // Only the values changed here since the last frame: what Chataigne set on the Spaceship meanwhile stays
        void ApplyChanged(SpaceshipMovement s)
        {
            if (thrust != _last.thrust) s.thrust = _last.thrust = thrust;
            if (lateralThrust != _last.lateralThrust) s.lateralThrust = _last.lateralThrust = lateralThrust;
            if (verticalThrust != _last.verticalThrust) s.verticalThrust = _last.verticalThrust = verticalThrust;
            if (yawTorque != _last.yawTorque) s.yawTorque = _last.yawTorque = yawTorque;
            if (pitchTorque != _last.pitchTorque) s.pitchTorque = _last.pitchTorque = pitchTorque;
            if (rollTorque != _last.rollTorque) s.rollTorque = _last.rollTorque = rollTorque;

            if (overrideDrag != _lastDrag)
            {
                _lastDrag = overrideDrag;
                if (overrideDrag)
                {
                    s.directionnalDrag = _last.directionnalDrag = directionnalDrag;
                    s.angularDrag = _last.angularDrag = angularDrag;
                }
                else if (_hasOriginal)
                {
                    s.directionnalDrag = _original.directionnalDrag;
                    s.angularDrag = _original.angularDrag;
                }
            }
            else if (overrideDrag)
            {
                if (directionnalDrag != _last.directionnalDrag) s.directionnalDrag = _last.directionnalDrag = directionnalDrag;
                if (angularDrag != _last.angularDrag) s.angularDrag = _last.angularDrag = angularDrag;
            }
        }
    }
}
