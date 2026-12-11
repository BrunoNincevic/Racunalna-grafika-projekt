using System;
using Stride.Input;

namespace SoulRelease.Game
{
    /// <summary>
    /// Turns keys, mouse and gamepad into game actions, once per frame.
    /// Gameplay code reads these actions, never raw keys, so rebinding stays in one place.
    /// </summary>
    public sealed class GameInput
    {
        private readonly InputManager input;

        public float MoveX { get; private set; }
        public bool DownHeld { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool LightAttackPressed { get; private set; }
        public bool HeavyAttackPressed { get; private set; }
        public bool DashPressed { get; private set; }
        public bool SoulPressed { get; private set; }

        public bool DebugTogglePressed { get; private set; }
        public bool FullscreenTogglePressed { get; private set; }
        public bool RestartPressed { get; private set; }
        public bool QuitPressed { get; private set; }

        public GameInput(InputManager input) => this.input = input;

        public void Update()
        {
            float x = 0f;
            if (Down(Keys.A) || Down(Keys.Left)) x -= 1f;
            if (Down(Keys.D) || Down(Keys.Right)) x += 1f;

            bool down = Down(Keys.S) || Down(Keys.Down);
            bool jumpPressed = Pressed(Keys.Space) || Pressed(Keys.W) || Pressed(Keys.Up) || Pressed(Keys.K);
            bool jumpHeld = Down(Keys.Space) || Down(Keys.W) || Down(Keys.Up) || Down(Keys.K);
            bool light = Pressed(Keys.J) || input.IsMouseButtonPressed(MouseButton.Left);
            bool heavy = Pressed(Keys.I) || input.IsMouseButtonPressed(MouseButton.Right);
            bool dash = Pressed(Keys.L) || Pressed(Keys.LeftShift) || Pressed(Keys.RightShift);
            bool soul = Pressed(Keys.E) || Pressed(Keys.O);

            var pad = input.DefaultGamePad;
            if (pad != null)
            {
                var state = pad.State;
                if (MathF.Abs(state.LeftThumb.X) > 0.3f) x = MathF.Sign(state.LeftThumb.X);
                if (state.LeftThumb.Y < -0.5f) down = true;
                if ((state.Buttons & GamePadButton.PadLeft) != 0) x = -1f;
                if ((state.Buttons & GamePadButton.PadRight) != 0) x = 1f;
                if ((state.Buttons & GamePadButton.PadDown) != 0) down = true;
                jumpPressed |= pad.IsButtonPressed(GamePadButton.A);
                jumpHeld |= pad.IsButtonDown(GamePadButton.A);
                light |= pad.IsButtonPressed(GamePadButton.X);
                heavy |= pad.IsButtonPressed(GamePadButton.Y);
                dash |= pad.IsButtonPressed(GamePadButton.B) || pad.IsButtonPressed(GamePadButton.RightShoulder);
                soul |= pad.IsButtonPressed(GamePadButton.LeftShoulder);
            }

            MoveX = x;
            DownHeld = down;
            JumpPressed = jumpPressed;
            JumpHeld = jumpHeld;
            LightAttackPressed = light;
            HeavyAttackPressed = heavy;
            DashPressed = dash;
            SoulPressed = soul;

            DebugTogglePressed = Pressed(Keys.F1);
            FullscreenTogglePressed = Pressed(Keys.F11) || (Down(Keys.LeftAlt) && Pressed(Keys.Enter));
            RestartPressed = Pressed(Keys.R);
            QuitPressed = Pressed(Keys.Escape);
        }

        /// <summary>Replaces this frame's gameplay actions (used by the --autoplay test run).</summary>
        public void Override(float moveX, bool jumpPressed, bool jumpHeld, bool down, bool light, bool heavy, bool dash, bool soul = false)
        {
            MoveX = moveX; JumpPressed = jumpPressed; JumpHeld = jumpHeld; DownHeld = down;
            LightAttackPressed = light; HeavyAttackPressed = heavy; DashPressed = dash; SoulPressed = soul;
        }

        private bool Down(Keys k) => input.IsKeyDown(k);
        private bool Pressed(Keys k) => input.IsKeyPressed(k);
    }
}
