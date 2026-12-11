using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// Third-person camera with two modes.
    ///
    ///   Free (not locked on)  The mouse or right stick orbits the camera around the player, who runs
    ///                         relative to it. Wide framing to read the arena and spot enemies coming.
    ///   Locked on             The camera swings behind the player on the line to the target, set
    ///                         further back and right so the enemy sits near screen centre with the
    ///                         player off to the left; it pulls back as the fighters separate. Hold
    ///                         Left Alt to look around; it springs back when released.
    ///
    /// Both: scroll to zoom, walls push the camera in, hits shake it and heavy moments punch the
    /// field of view. Purely presentation: it never touches the simulation.
    /// </summary>
    public sealed class CombatCamera : MonoBehaviour
    {
        public Transform Player;
        public Transform Target;
        public PlayerInputReader Input;
        public bool LockedOn;

        [Header("Free camera")]
        public float FreeDistanceClose = 3.6f;
        public float FreeDistanceWide = 6.5f;
        public float FreeShoulder = 0.7f;
        public float FreePivotHeight = 1.7f;
        public float FreeFov = 62f;
        public float OrbitSensitivity = 0.15f;   // degrees per mouse "pixel"

        [Header("Locked on")]
        public float LockDistanceClose = 3.6f;
        public float LockDistanceWide = 5.4f;
        public float LockShoulder = 1.2f;        // player sits left of centre
        public float LockPivotHeight = 1.75f;
        public float LockPitch = 14f;
        public float SeparationPullBack = 0.5f;  // extra metres back per metre between fighters past 2 m
        public float TargetWeight = 0.82f;       // 0 = look at player, 1 = look at target
        public float LockFov = 56f;

        [Header("Feel")]
        public float YawSmoothTime = 0.1f;
        public float FollowSharpness = 12f;
        public float FreeLookReturnTime = 0.25f;
        public float CollisionRadius = 0.25f;

        Camera cam;
        float yaw, yawVelocity, pitch, pitchVelocity;
        float freeYaw, freePitch = 15f;          // free-mode orbit
        float lookYaw, lookPitch, lookYawVel, lookPitchVel; // locked-mode free look offsets
        float zoom = 0.35f;                      // 0 = close, 1 = wide
        float distance, distanceVelocity;
        float shoulder, pivotHeight, fov;
        float lockBlend;                         // 0 = free framing, 1 = locked framing
        Vector3 lookPoint;
        float trauma, fovKick;
        bool initialised, wasLocked;

        /// <summary>Heading the camera faces on the ground plane; free movement is relative to it.</summary>
        public float Heading { get { return yaw; } }

        void Awake()
        {
            cam = GetComponent<Camera>();
        }

        /// <summary>Shake the camera; 0.2 is a light hit, 0.6 a heavy one. Stacks up to 1.</summary>
        public void AddShake(float amount) { trauma = Mathf.Clamp01(trauma + amount); }

        /// <summary>Briefly narrow the field of view by this many degrees (a punch-in).</summary>
        public void AddFovKick(float degrees) { fovKick = Mathf.Max(fovKick, degrees); }

        /// <summary>Jump straight to the resting framing, e.g. after a reset.</summary>
        public void Snap() { initialised = false; }

        void LateUpdate()
        {
            if (Player == null || cam == null) return;
            float dt = Time.deltaTime;
            bool locked = LockedOn && Target != null;

            Vector3 toTarget = Target != null ? Target.position - Player.position : Player.forward;
            toTarget.y = 0f;
            float separation = toTarget.magnitude;
            float lockYaw = separation > 0.001f ? Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg : yaw;

            if (!initialised)
            {
                yaw = freeYaw = locked ? lockYaw : Player.eulerAngles.y;
                pitch = locked ? LockPitch : freePitch;
                lockBlend = locked ? 1f : 0f;
                distance = locked ? LockDistanceClose : FreeDistanceClose;
                shoulder = locked ? LockShoulder : FreeShoulder;
                pivotHeight = locked ? LockPivotHeight : FreePivotHeight;
                fov = locked ? LockFov : FreeFov;
                lookPoint = Player.position + Vector3.up * 1.5f + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 4f;
                initialised = true;
            }

            // Leaving lock-on: carry on orbiting from wherever the camera is now.
            if (wasLocked && !locked) { freeYaw = yaw; freePitch = pitch; }
            wasLocked = locked;

            if (Input != null) zoom = Mathf.Clamp01(zoom - Input.Zoom * 0.15f);
            Vector2 look = Input != null ? Input.LookDelta : Vector2.zero;

            float wantYaw, wantPitch, wantDistance, wantShoulder, wantPivot, wantFov;
            if (locked)
            {
                if (Input != null && Input.FreeLookHeld)
                {
                    lookYaw = Mathf.Clamp(lookYaw + look.x * OrbitSensitivity, -150f, 150f);
                    lookPitch = Mathf.Clamp(lookPitch - look.y * OrbitSensitivity, -20f, 45f);
                }
                else
                {
                    lookYaw = Mathf.SmoothDamp(lookYaw, 0f, ref lookYawVel, FreeLookReturnTime);
                    lookPitch = Mathf.SmoothDamp(lookPitch, 0f, ref lookPitchVel, FreeLookReturnTime);
                }
                wantYaw = lockYaw + lookYaw;
                wantPitch = LockPitch + lookPitch;
                wantDistance = Mathf.Lerp(LockDistanceClose, LockDistanceWide, zoom) + Mathf.Max(0f, separation - 2f) * SeparationPullBack;
                wantShoulder = LockShoulder * Mathf.Clamp01(1f - Mathf.Abs(lookYaw) / 60f);
                wantPivot = LockPivotHeight;
                wantFov = LockFov;
            }
            else
            {
                lookYaw = lookPitch = 0f;
                freeYaw += look.x * OrbitSensitivity;
                freePitch = Mathf.Clamp(freePitch - look.y * OrbitSensitivity, -25f, 60f);
                wantYaw = freeYaw;
                wantPitch = freePitch;
                wantDistance = Mathf.Lerp(FreeDistanceClose, FreeDistanceWide, zoom);
                wantShoulder = FreeShoulder;
                wantPivot = FreePivotHeight;
                wantFov = FreeFov;
            }

            // Mouse orbit is direct; the lock-on swing is smoothed so it never snaps.
            float yawTime = locked ? YawSmoothTime : 0.02f;
            yaw = Mathf.SmoothDampAngle(yaw, wantYaw, ref yawVelocity, yawTime);
            pitch = Mathf.SmoothDampAngle(pitch, wantPitch, ref pitchVelocity, yawTime);
            distance = Mathf.SmoothDamp(distance, wantDistance, ref distanceVelocity, 0.3f);
            float ease = 1f - Mathf.Exp(-6f * dt);
            shoulder = Mathf.Lerp(shoulder, wantShoulder, ease);
            pivotHeight = Mathf.Lerp(pivotHeight, wantPivot, ease);
            fov = Mathf.Lerp(fov, wantFov, ease);
            lockBlend = Mathf.MoveTowards(lockBlend, locked ? 1f : 0f, dt * 3f);

            Quaternion orbit = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pivot = Player.position + Vector3.up * pivotHeight + Quaternion.Euler(0f, yaw, 0f) * Vector3.right * shoulder;
            Vector3 desired = pivot - orbit * Vector3.forward * distance;

            // Keep walls (the arena pillars) from coming between the camera and the player.
            Vector3 fromPivot = desired - pivot;
            RaycastHit hit;
            if (Physics.SphereCast(pivot, CollisionRadius, fromPivot.normalized, out hit, fromPivot.magnitude, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.name != "Arena Floor")
                desired = pivot + fromPivot.normalized * Mathf.Max(0.6f, hit.distance);
            desired.y = Mathf.Max(desired.y, 0.4f);

            float follow = 1f - Mathf.Exp(-FollowSharpness * dt);
            transform.position = Vector3.Lerp(transform.position, desired, locked ? follow : 1f - Mathf.Exp(-25f * dt));

            // Look along the orbit when free; between the fighters, weighted to the target, when locked.
            Vector3 orbitLook = pivot + orbit * Vector3.forward * 6f;
            Vector3 wantLook = orbitLook;
            if (Target != null && lockBlend > 0f)
            {
                Vector3 lockedLook = Vector3.Lerp(Player.position + Vector3.up * 1.4f, Target.position + Vector3.up * 1.3f, TargetWeight);
                float freeLookAway = Mathf.Clamp01(Mathf.Max(Mathf.Abs(lookYaw) / 25f, Mathf.Abs(lookPitch) / 15f));
                wantLook = Vector3.Lerp(orbitLook, lockedLook, lockBlend * (1f - freeLookAway));
            }
            lookPoint = Vector3.Lerp(lookPoint, wantLook, locked ? follow : 1f - Mathf.Exp(-25f * dt));
            Quaternion rot = Quaternion.LookRotation(lookPoint - transform.position);

            // Shake: trauma squared, Perlin noise so it rumbles rather than jitters.
            trauma = Mathf.Max(0f, trauma - dt * 1.6f);
            float shake = trauma * trauma;
            if (shake > 0f)
            {
                float t = Time.time * 25f;
                rot *= Quaternion.Euler(
                    (Mathf.PerlinNoise(t, 0.1f) - 0.5f) * 6f * shake,
                    (Mathf.PerlinNoise(0.2f, t) - 0.5f) * 6f * shake,
                    (Mathf.PerlinNoise(t, t) - 0.5f) * 4f * shake);
            }
            transform.rotation = rot;

            fovKick = Mathf.MoveTowards(fovKick, 0f, dt * 25f);
            cam.fieldOfView = fov - fovKick;
        }
    }
}
