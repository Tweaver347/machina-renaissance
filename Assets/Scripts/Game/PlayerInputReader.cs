using Machina.Combat;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace Machina.Game
{
    /// <summary>
    /// Reads mouse/keyboard (and a gamepad when the Input System package is active) using the
    /// GDD's control table, and turns it into one <see cref="FighterInput"/> per simulation frame.
    /// Button presses are latched until the next simulation frame consumes them, so no press is
    /// lost when the render rate is higher than 60 fps.
    /// </summary>
    public sealed class PlayerInputReader
    {
        public float HeavyHoldSeconds = 0.2f;      // GDD: click = light, hold = heavy
        public float MouseFlickPixels = 35f;       // mouse movement needed to change stance

        public Stance Stance = Stance.Top;
        public Vector2 Move;                       // x = strafe, y = toward/away from target
        public bool BlockHeld;

        bool light, heavy, cancel, dodge;
        DodgeDirection dodgeDir;
        float attackHeldFor = -1f;
        bool heavyFired;
        Vector2 flick;

        // Training controls, read by DuelDirector
        public int ModeKeyPressed;                 // 1..3, 0 = none
        public bool ResetPressed;
        public bool HelpPressed;
        public bool CueTogglePressed;              // F2: parry timing cue on/off

        // Camera controls, read by CombatCamera and DuelDirector. Never part of FighterInput.
        /// <summary>Set by DuelDirector. Unlocked, the mouse turns the camera instead of the stance.</summary>
        public bool LockedOn;
        /// <summary>Tab, middle click or right stick click: toggle lock-on.</summary>
        public bool LockTogglePressed;
        /// <summary>Left Shift or left stick click: sprint while not locked on.</summary>
        public bool SprintHeld;
        /// <summary>Hold Left Alt while locked on to look around without changing stance.</summary>
        public bool FreeLookHeld;
        /// <summary>Mouse (or right stick) movement meant for the camera this frame.</summary>
        public Vector2 LookDelta;
        /// <summary>Scroll wheel this frame: positive zooms in.</summary>
        public float Zoom;

        /// <summary>Call every rendered frame.</summary>
        public void Poll(float deltaTime)
        {
            bool w = IsKey(KeyCode.W), a = IsKey(KeyCode.A), s = IsKey(KeyCode.S), d = IsKey(KeyCode.D);
            Move = new Vector2((d ? 1 : 0) - (a ? 1 : 0), (w ? 1 : 0) - (s ? 1 : 0));

            if (IsKeyDown(KeyCode.Tab) || MouseButtonDown(2)) LockTogglePressed = true;
            SprintHeld = IsKey(KeyCode.LeftShift);

            // The mouse drives the camera when unlocked or while free look is held;
            // only a locked-on player flicks it to change stance.
            Vector2 delta = MouseDelta();
            FreeLookHeld = LockedOn && IsKey(KeyCode.LeftAlt);
            bool mouseIsCamera = !LockedOn || FreeLookHeld;
            LookDelta = mouseIsCamera ? delta : Vector2.zero;
            Zoom = ScrollDelta();
            if (mouseIsCamera) { delta = Vector2.zero; flick = Vector2.zero; }

            // Stance: mouse flick or arrow keys
            flick = flick * Mathf.Exp(-10f * deltaTime) + delta;
            if (flick.magnitude > MouseFlickPixels)
            {
                if (Mathf.Abs(flick.x) > Mathf.Abs(flick.y)) Stance = flick.x < 0 ? Stance.Left : Stance.Right;
                else if (flick.y > 0) Stance = Stance.Top;
                flick = Vector2.zero;
            }
            if (IsKeyDown(KeyCode.LeftArrow)) Stance = Stance.Left;
            if (IsKeyDown(KeyCode.UpArrow)) Stance = Stance.Top;
            if (IsKeyDown(KeyCode.RightArrow)) Stance = Stance.Right;

            BlockHeld = MouseButton(1);

            // Left click: light on a quick release, heavy once held past the threshold.
            if (MouseButtonDown(0)) { attackHeldFor = 0f; heavyFired = false; }
            if (attackHeldFor >= 0f)
            {
                if (MouseButton(0))
                {
                    attackHeldFor += deltaTime;
                    if (!heavyFired && attackHeldFor >= HeavyHoldSeconds) { heavy = true; heavyFired = true; }
                }
                else
                {
                    if (!heavyFired) light = true;
                    attackHeldFor = -1f;
                }
            }

            if (IsKeyDown(KeyCode.Q)) cancel = true;

            if (IsKeyDown(KeyCode.Space))
            {
                dodge = true;
                if (w && !a && !d) dodgeDir = DodgeDirection.Forward;
                else if (a) dodgeDir = DodgeDirection.Left;
                else if (d) dodgeDir = DodgeDirection.Right;
                else dodgeDir = DodgeDirection.Back;
            }

            if (IsKeyDown(KeyCode.Alpha1)) ModeKeyPressed = 1;
            if (IsKeyDown(KeyCode.Alpha2)) ModeKeyPressed = 2;
            if (IsKeyDown(KeyCode.Alpha3)) ModeKeyPressed = 3;
            if (IsKeyDown(KeyCode.R)) ResetPressed = true;
            if (IsKeyDown(KeyCode.F1)) HelpPressed = true;
            if (IsKeyDown(KeyCode.F2)) CueTogglePressed = true;

            PollGamepad(deltaTime);
        }

        /// <summary>Hands this frame's input to the simulation and clears the latched presses.</summary>
        public FighterInput Consume()
        {
            var input = new FighterInput
            {
                Stance = Stance,
                Block = BlockHeld,
                Light = light,
                Heavy = heavy,
                Cancel = cancel,
                Dodge = dodge,
                DodgeDirection = dodgeDir
            };
            light = heavy = cancel = dodge = false;
            return input;
        }

        // ------------------------------------------------------------------ device access

#if ENABLE_INPUT_SYSTEM
        static UnityEngine.InputSystem.Key ToKey(KeyCode code)
        {
            switch (code)
            {
                case KeyCode.W: return UnityEngine.InputSystem.Key.W;
                case KeyCode.A: return UnityEngine.InputSystem.Key.A;
                case KeyCode.S: return UnityEngine.InputSystem.Key.S;
                case KeyCode.D: return UnityEngine.InputSystem.Key.D;
                case KeyCode.Q: return UnityEngine.InputSystem.Key.Q;
                case KeyCode.R: return UnityEngine.InputSystem.Key.R;
                case KeyCode.Space: return UnityEngine.InputSystem.Key.Space;
                case KeyCode.LeftArrow: return UnityEngine.InputSystem.Key.LeftArrow;
                case KeyCode.RightArrow: return UnityEngine.InputSystem.Key.RightArrow;
                case KeyCode.UpArrow: return UnityEngine.InputSystem.Key.UpArrow;
                case KeyCode.Alpha1: return UnityEngine.InputSystem.Key.Digit1;
                case KeyCode.Alpha2: return UnityEngine.InputSystem.Key.Digit2;
                case KeyCode.Alpha3: return UnityEngine.InputSystem.Key.Digit3;
                case KeyCode.F1: return UnityEngine.InputSystem.Key.F1;
                case KeyCode.F2: return UnityEngine.InputSystem.Key.F2;
                case KeyCode.LeftAlt: return UnityEngine.InputSystem.Key.LeftAlt;
                case KeyCode.Tab: return UnityEngine.InputSystem.Key.Tab;
                case KeyCode.LeftShift: return UnityEngine.InputSystem.Key.LeftShift;
                case KeyCode.Escape: return UnityEngine.InputSystem.Key.Escape;
                default: return UnityEngine.InputSystem.Key.None;
            }
        }

        static bool IsKey(KeyCode code) { var k = Keyboard.current; return k != null && k[ToKey(code)].isPressed; }
        static bool IsKeyDown(KeyCode code) { var k = Keyboard.current; return k != null && k[ToKey(code)].wasPressedThisFrame; }
        static Vector2 MouseDelta() { var m = Mouse.current; return m != null ? m.delta.ReadValue() : Vector2.zero; }

        static ButtonControl MouseControl(int button)
        {
            var m = Mouse.current;
            if (m == null) return null;
            return button == 0 ? m.leftButton : button == 1 ? m.rightButton : m.middleButton;
        }
        // Input System scroll is in pixels (120 per notch on Windows); normalise to notches.
        static float ScrollDelta() { var m = Mouse.current; return m != null ? m.scroll.ReadValue().y / 120f : 0f; }
        static bool MouseButton(int button) { var b = MouseControl(button); return b != null && b.isPressed; }
        static bool MouseButtonDown(int button) { var b = MouseControl(button); return b != null && b.wasPressedThisFrame; }

        void PollGamepad(float deltaTime)
        {
            var pad = Gamepad.current;
            if (pad == null) return;

            Vector2 stick = pad.leftStick.ReadValue();
            if (stick.sqrMagnitude > 0.04f) Move = stick;
            if (pad.leftStickButton.isPressed) SprintHeld = true;

            if (pad.dpad.left.wasPressedThisFrame) Stance = Stance.Left;
            if (pad.dpad.up.wasPressedThisFrame) Stance = Stance.Top;
            if (pad.dpad.right.wasPressedThisFrame) Stance = Stance.Right;
            Vector2 right = pad.rightStick.ReadValue();
            if (pad.rightStickButton.wasPressedThisFrame) LockTogglePressed = true;
            if (!LockedOn)
            {
                LookDelta += right * 600f * deltaTime;   // stick reads as "pixels" for the camera
            }
            else if (right.magnitude > 0.7f)
            {
                if (Mathf.Abs(right.x) > Mathf.Abs(right.y)) Stance = right.x < 0 ? Stance.Left : Stance.Right;
                else if (right.y > 0) Stance = Stance.Top;
            }

            BlockHeld |= pad.leftShoulder.isPressed;
            if (pad.rightShoulder.wasPressedThisFrame) light = true;
            if (pad.rightTrigger.wasPressedThisFrame) heavy = true;
            if (pad.buttonEast.wasPressedThisFrame) cancel = true;
            if (pad.buttonSouth.wasPressedThisFrame)
            {
                dodge = true;
                if (stick.y > 0.5f && Mathf.Abs(stick.x) < 0.5f) dodgeDir = DodgeDirection.Forward;
                else if (stick.x < -0.5f) dodgeDir = DodgeDirection.Left;
                else if (stick.x > 0.5f) dodgeDir = DodgeDirection.Right;
                else dodgeDir = DodgeDirection.Back;
            }
        }
#else
        static bool IsKey(KeyCode code) { return Input.GetKey(code); }
        static bool IsKeyDown(KeyCode code) { return Input.GetKeyDown(code); }
        static Vector2 MouseDelta() { return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 20f; }
        static bool MouseButton(int button) { return Input.GetMouseButton(button); }
        static bool MouseButtonDown(int button) { return Input.GetMouseButtonDown(button); }
        static float ScrollDelta() { return Input.mouseScrollDelta.y; }
        void PollGamepad(float deltaTime) { }
#endif

        public static bool EscapePressed()
        {
            return IsKeyDown(KeyCode.Escape);
        }

        public static bool AnyMouseClick()
        {
            return MouseButtonDown(0) || MouseButtonDown(1);
        }
    }
}
