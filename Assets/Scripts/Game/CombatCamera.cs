using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// Third-person lock-on camera for the duel. It sits over the player's right shoulder on the
    /// line from the player to the target, pulls back as the fighters separate so both stay in
    /// frame, and looks at a point between them weighted toward the target.
    ///
    /// Extras: hold free look (middle mouse / Left Alt / right stick click) to orbit, and it springs
    /// back when released; the scroll wheel zooms between a close and a wide framing; walls push it
    /// in; hits shake it and heavy moments punch the field of view.
    ///
    /// Purely presentation: it reads transforms and input and never touches the simulation.
    /// </summary>
    public sealed class CombatCamera : MonoBehaviour
    {
        public Transform Player;
        public Transform Target;
        public PlayerInputReader Input;

        [Header("Framing")]
        public float PivotHeight = 1.55f;        // orbit pivot above the player's feet
        public float ShoulderOffset = 0.65f;     // right-shoulder offset
        public float CloseDistance = 2.9f;       // zoomed in
        public float WideDistance = 4.6f;        // zoomed out
        public float SeparationPullBack = 0.45f; // extra metres back per metre between fighters past 2 m
        public float BasePitch = 12f;            // degrees looking down
        public float TargetWeight = 0.7f;        // 0 = look at player, 1 = look at target
        public float BaseFov = 58f;

        [Header("Feel")]
        public float YawSmoothTime = 0.08f;      // how fast the camera swings to stay behind the player
        public float FollowSharpness = 14f;
        public float FreeLookSensitivity = 0.15f; // degrees per mouse "pixel"
        public float FreeLookReturnTime = 0.25f;
        public float CollisionRadius = 0.25f;

        Camera cam;
        float yaw, yawVelocity;
        float lookYaw, lookPitch, lookYawVel, lookPitchVel;
        float zoom = 0.3f;                       // 0 = close, 1 = wide
        float distance, distanceVelocity;
        Vector3 lookPoint;
        float trauma;
        float fovKick;
        bool initialised;

        void Awake()
        {
            cam = GetComponent<Camera>();
        }

        /// <summary>Shake the camera; 0.2 is a light hit, 0.6 a heavy one. Stacks up to 1.</summary>
        public void AddShake(float amount)
        {
            trauma = Mathf.Clamp01(trauma + amount);
        }

        /// <summary>Briefly narrow the field of view by this many degrees (a punch-in).</summary>
        public void AddFovKick(float degrees)
        {
            fovKick = Mathf.Max(fovKick, degrees);
        }

        /// <summary>Jump straight to the resting framing, e.g. after a reset.</summary>
        public void Snap()
        {
            initialised = false;
        }

        void LateUpdate()
        {
            if (Player == null || Target == null || cam == null) return;
            float dt = Time.deltaTime;

            Vector3 toTarget = Target.position - Player.position; toTarget.y = 0f;
            float separation = toTarget.magnitude;
            float lockYaw = separation > 0.001f ? Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg : yaw;

            // Free look: offsets accumulate while held and spring back to zero when let go.
            if (Input != null)
            {
                zoom = Mathf.Clamp01(zoom - Input.Zoom * 0.15f);
                if (Input.FreeLookHeld)
                {
                    lookYaw = Mathf.Clamp(lookYaw + Input.LookDelta.x * FreeLookSensitivity, -150f, 150f);
                    lookPitch = Mathf.Clamp(lookPitch - Input.LookDelta.y * FreeLookSensitivity, -20f, 45f);
                }
                else
                {
                    lookYaw = Mathf.SmoothDamp(lookYaw, 0f, ref lookYawVel, FreeLookReturnTime);
                    lookPitch = Mathf.SmoothDamp(lookPitch, 0f, ref lookPitchVel, FreeLookReturnTime);
                }
            }

            float wantDistance = Mathf.Lerp(CloseDistance, WideDistance, zoom)
                                 + Mathf.Max(0f, separation - 2f) * SeparationPullBack;

            if (!initialised)
            {
                yaw = lockYaw;
                distance = wantDistance;
                lookPoint = LookTarget();
                initialised = true;
            }

            yaw = Mathf.SmoothDampAngle(yaw, lockYaw, ref yawVelocity, YawSmoothTime);
            distance = Mathf.SmoothDamp(distance, wantDistance, ref distanceVelocity, 0.3f);

            float finalYaw = yaw + lookYaw;
            float finalPitch = BasePitch + lookPitch;
            Quaternion orbit = Quaternion.Euler(finalPitch, finalYaw, 0f);

            // Shoulder offset fades out as free look swings around, so orbiting stays centred.
            float shoulder = ShoulderOffset * Mathf.Clamp01(1f - Mathf.Abs(lookYaw) / 60f);
            Vector3 pivot = Player.position + Vector3.up * PivotHeight + Quaternion.Euler(0f, finalYaw, 0f) * Vector3.right * shoulder;
            Vector3 desired = pivot - orbit * Vector3.forward * distance;

            // Keep walls (the arena pillars) from coming between the camera and the player.
            Vector3 fromPivot = desired - pivot;
            RaycastHit hit;
            if (Physics.SphereCast(pivot, CollisionRadius, fromPivot.normalized, out hit, fromPivot.magnitude, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.name != "Arena Floor")
                desired = pivot + fromPivot.normalized * Mathf.Max(0.6f, hit.distance);
            desired.y = Mathf.Max(desired.y, 0.4f);

            float follow = 1f - Mathf.Exp(-FollowSharpness * dt);
            transform.position = Vector3.Lerp(transform.position, desired, follow);

            // Look between the fighters while locked; look where the orbit points during free look.
            float freeBlend = Mathf.Clamp01(Mathf.Max(Mathf.Abs(lookYaw) / 25f, Mathf.Abs(lookPitch) / 15f));
            Vector3 lockedLook = LookTarget();
            Vector3 orbitLook = pivot + orbit * Vector3.forward * 4f;
            Vector3 wantLook = Vector3.Lerp(lockedLook, orbitLook, freeBlend);
            lookPoint = Vector3.Lerp(lookPoint, wantLook, follow);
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
            cam.fieldOfView = BaseFov - fovKick;
        }

        Vector3 LookTarget()
        {
            Vector3 playerChest = Player.position + Vector3.up * 1.4f;
            Vector3 targetChest = Target.position + Vector3.up * 1.3f;
            return Vector3.Lerp(playerChest, targetChest, TargetWeight);
        }
    }
}
