using System;
using SoulRelease.Data;
using Stride.Input;

namespace SoulRelease.Game
{
    /// <summary>
    /// Turns keys, mouse and gamepad into game actions, once per frame.
    /// Gameplay code reads these actions, never raw keys, so rebinding stays in one place.
    /// Controller buttons come from Content/data/controls.json (see PadInput).
    /// </summary>
    public sealed class GameInput
    {
        private readonly InputManager input;
        public readonly PadInput Pad;
        /// <summary>The player last used the controller, so on-screen hints name its buttons.</summary>
        public bool UsingPad { get; private set; }

        public float MoveX { get; private set; }
        public bool DownHeld { get; private set; }
        /// <summary>Aim up (up-slash). W / Up arrow / stick up; jumping is Space / K / A.</summary>
        public bool UpHeld { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool LightAttackPressed { get; private set; }
        public bool HeavyAttackPressed { get; private set; }
        public bool DashPressed { get; private set; }
        public bool SoulPressed { get; private set; }

        // Menus (upgrade cards)
        public bool MenuLeftPressed { get; private set; }
        public bool MenuRightPressed { get; private set; }
        public bool MenuUpPressed { get; private set; }
        public bool MenuDownPressed { get; private set; }
        public bool ConfirmPressed { get; private set; }
        /// <summary>1-3 when a number key was pressed this frame, else 0.</summary>
        public int NumberPressed { get; private set; }

        public bool DebugTogglePressed { get; private set; }
        /// <summary>F2: the next step of how the picture is made (PixelRenderer.Step).</summary>
        public bool RenderStepPressed { get; private set; }
        public bool FullscreenTogglePressed { get; private set; }
        public bool RestartPressed { get; private set; }
        public bool QuitPressed { get; private set; }
        public bool PausePressed { get; private set; }
        /// <summary>Controller confirm / back only (the keyboard has its own keys for these screens).</summary>
        public bool PadConfirmPressed { get; private set; }
        public bool PadBackPressed { get; private set; }

        public GameInput(InputManager input)
        {
            this.input = input;
            Pad = new PadInput(input, GameData.Load<ControlsData>("data/controls.json").Gamepad);
        }

        public void Update()
        {
            float x = 0f;
            if (Down(Keys.A) || Down(Keys.Left)) x -= 1f;
            if (Down(Keys.D) || Down(Keys.Right)) x += 1f;

            bool down = Down(Keys.S) || Down(Keys.Down);
            bool up = Down(Keys.W) || Down(Keys.Up);
            bool jumpPressed = Pressed(Keys.Space) || Pressed(Keys.K);
            bool jumpHeld = Down(Keys.Space) || Down(Keys.K);
            bool light = Pressed(Keys.J) || input.IsMouseButtonPressed(MouseButton.Left);
            bool heavy = Pressed(Keys.I) || input.IsMouseButtonPressed(MouseButton.Right);
            bool dash = Pressed(Keys.L) || Pressed(Keys.LeftShift) || Pressed(Keys.RightShift);
            bool soul = Pressed(Keys.E) || Pressed(Keys.O);

            Pad.Update();
            var map = Pad.Map;
            if (Pad.MoveX != 0f) x = Pad.MoveX;
            down |= Pad.DownHeld;
            up |= Pad.UpHeld;
            jumpPressed |= Pad.Pressed(map.Jump);
            jumpHeld |= Pad.Down(map.Jump);
            light |= Pad.Pressed(map.LightAttack);
            heavy |= Pad.Pressed(map.HeavyAttack);
            dash |= Pad.Pressed(map.Dash);
            soul |= Pad.Pressed(map.Soul);
            if (Pad.Active) UsingPad = true;
            else if (input.PressedKeys.Count > 0 || !Pad.Connected) UsingPad = false;

            MoveX = x;
            DownHeld = down;
            UpHeld = up;
            JumpPressed = jumpPressed;
            JumpHeld = jumpHeld;
            LightAttackPressed = light;
            HeavyAttackPressed = heavy;
            DashPressed = dash;
            SoulPressed = soul;

            MenuLeftPressed = Pressed(Keys.A) || Pressed(Keys.Left);
            MenuRightPressed = Pressed(Keys.D) || Pressed(Keys.Right);
            MenuUpPressed = Pressed(Keys.W) || Pressed(Keys.Up);
            MenuDownPressed = Pressed(Keys.S) || Pressed(Keys.Down);
            ConfirmPressed = Pressed(Keys.Enter) && !Down(Keys.LeftAlt) /* Alt+Enter = fullscreen */ || Pressed(Keys.Space) || Pressed(Keys.J) || Pressed(Keys.E);
            NumberPressed = Pressed(Keys.D1) || Pressed(Keys.NumPad1) ? 1 : Pressed(Keys.D2) || Pressed(Keys.NumPad2) ? 2 : Pressed(Keys.D3) || Pressed(Keys.NumPad3) ? 3 : Pressed(Keys.D4) || Pressed(Keys.NumPad4) ? 4 : 0;
            PadConfirmPressed = Pad.Pressed(map.Confirm);
            PadBackPressed = Pad.Pressed(map.Back);
            MenuLeftPressed |= Pad.LeftPressed;
            MenuRightPressed |= Pad.RightPressed;
            MenuUpPressed |= Pad.UpPressed;
            MenuDownPressed |= Pad.DownPressed;
            ConfirmPressed |= PadConfirmPressed;
            PausePressed = Pressed(Keys.P) || Pad.Pressed(map.Pause);

            DebugTogglePressed = Pressed(Keys.F1);
            RenderStepPressed = Pressed(Keys.F2);
            FullscreenTogglePressed = Pressed(Keys.F11) || (Down(Keys.LeftAlt) && Pressed(Keys.Enter));
            RestartPressed = Pressed(Keys.R);
            QuitPressed = Pressed(Keys.Escape);
        }

        /// <summary>Replaces this frame's gameplay actions (used by the --autoplay test run).</summary>
        public void Override(float moveX, bool jumpPressed, bool jumpHeld, bool down, bool light, bool heavy, bool dash, bool soul = false, bool up = false)
        {
            UpHeld = up; MoveX = moveX; JumpPressed = jumpPressed; JumpHeld = jumpHeld; DownHeld = down;
            LightAttackPressed = light; HeavyAttackPressed = heavy; DashPressed = dash; SoulPressed = soul;
        }

        private bool Down(Keys k) => input.IsKeyDown(k);
        private bool Pressed(Keys k) => input.IsKeyPressed(k);
    }
}
