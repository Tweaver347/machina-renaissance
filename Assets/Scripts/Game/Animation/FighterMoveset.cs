using System;
using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// One animation clip plus the points in it that the combat core cares about. Times are
    /// normalized (0 = first frame, 1 = last frame), so a clip can be re-timed to any frame count.
    /// </summary>
    [Serializable]
    public class Move
    {
        public AnimationClip Clip;
        [Tooltip("Where the move starts. Skips anticipation the combat timing doesn't want.")]
        [Range(0f, 1f)] public float Start = 0f;
        [Tooltip("Attacks: where the blade connects. Lined up with the attack's impact frame.")]
        [Range(0f, 1f)] public float Impact = 0.5f;
        [Range(0f, 1f)] public float End = 1f;
        [Tooltip("0 or more: hold this single pose (guards). Below 0: play the clip.")]
        public float HoldPose = -1f;
        [Tooltip("Playback speed for moves that play in real time (reactions, locomotion).")]
        public float Speed = 1f;

        public bool IsSet { get { return Clip != null; } }
        public float Length { get { return Clip != null ? Clip.length : 0f; } }
    }

    /// <summary>
    /// Everything a fighter needs to look like itself: the rigged model, its weapon and the
    /// clip for every combat state. Built by Machina > Build Fighter Assets, tuned by hand after.
    /// </summary>
    [CreateAssetMenu(menuName = "Machina/Fighter Moveset")]
    public sealed class FighterMoveset : ScriptableObject
    {
        [Tooltip("Set by the builder; an older asset is rebuilt automatically when new clips arrive.")]
        public int BuildVersion;

        [Header("Model")]
        public GameObject ModelPrefab;
        [Tooltip("Extra turn if the model still faces the wrong way (it is auto-turned from its feet).")]
        public float ModelYaw;
        [Tooltip("Model is scaled to this height in metres. 0 keeps the imported size.")]
        public float TargetHeight = 1.9f;

        [Header("Weapon (held in the right hand)")]
        public GameObject WeaponPrefab;
        [Tooltip("Extra offset in the hand, applied after the automatic grip.")]
        public Vector3 WeaponOffset;
        public Vector3 WeaponEuler;
        public float WeaponScale = 1f;

        [Header("Stance")]
        public Move Idle = new Move();
        public Move GuardLeft = new Move();
        public Move GuardTop = new Move();
        public Move GuardRight = new Move();

        [Header("Attacks (Impact lines up with the combat core's impact frame)")]
        public Move LightLeft = new Move();
        public Move LightTop = new Move();
        public Move LightRight = new Move();
        public Move HeavyLeft = new Move();
        public Move HeavyTop = new Move();
        public Move HeavyRight = new Move();
        public Move Counter = new Move();

        [Header("Defence")]
        public Move Block = new Move();
        public Move Parry = new Move();
        public Move DodgeLeft = new Move();
        public Move DodgeRight = new Move();
        public Move DodgeBack = new Move();
        public Move DodgeForward = new Move();

        [Header("Getting hit")]
        public Move HitReact = new Move();
        public Move ParriedStagger = new Move();
        public Move GuardBreak = new Move();
        public Move Knockdown = new Move();

        [Header("Free movement (not locked on: full body, faces where it runs)")]
        public Move FreeIdle = new Move();
        public Move FreeWalk = new Move();
        public Move FreeRun = new Move();
        public Move FreeSprint = new Move();
        [Tooltip("Ground speed (m/s) each clip matches: walk, run, sprint.")]
        public float FreeWalkSpeed = 1.5f;
        public float FreeRunSpeed = 5f;
        public float FreeSprintSpeed = 8f;
        [Tooltip("Below 1 plays footsteps slower than the ground speed implies: longer, heavier strides.")]
        public float StrideRate = 1f;

        [Header("Locked-on footwork (legs only, under the guard)")]
        public Move WalkForward = new Move();
        public Move WalkBack = new Move();
        public Move WalkLeft = new Move();
        public Move WalkRight = new Move();
        [Tooltip("Speed in m/s at which the locked-on footwork clips play at normal speed.")]
        public float WalkSpeed = 1f;
    }
}
