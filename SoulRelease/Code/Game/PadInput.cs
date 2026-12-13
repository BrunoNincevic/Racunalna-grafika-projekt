using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stride.Input;

namespace SoulRelease.Game
{
    /// <summary>Content/data/controls.json</summary>
    public sealed class ControlsData
    {
        public PadBindings Gamepad { get; set; } = new();
    }

    public sealed class PadBindings
    {
        public string[] Jump { get; set; } = { "cross" };
        public string[] LightAttack { get; set; } = { "square" };
        public string[] HeavyAttack { get; set; } = { "triangle" };
        public string[] Dash { get; set; } = { "circle", "r1", "r2" };
        public string[] Soul { get; set; } = { "l1", "l2" };
        public string[] Pause { get; set; } = { "options" };
        public string[] Confirm { get; set; } = { "cross" };
        public string[] Back { get; set; } = { "circle" };
        public float MoveDeadZone { get; set; } = 0.3f;
        public float AimDeadZone { get; set; } = 0.5f;
        public float TriggerThreshold { get; set; } = 0.4f;
    }

    /// <summary>
    /// The PS5 pad. The engine only knows the PS4 pad's model number; the PS5 pad reports its sticks and
    /// buttons the same way, so it uses the same layout. (Xbox pads are supported by the engine itself.)
    /// </summary>
    public sealed class DualSenseLayout : GamePadLayoutDS4
    {
        private static readonly Guid DualSense = new(0x0ce6054c, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        private static readonly Guid DualSenseEdge = new(0x0df2054c, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        public override bool MatchDevice(IInputSource source, IGameControllerDevice device) =>
            CompareProductId(device.ProductId, DualSense, 4) || CompareProductId(device.ProductId, DualSenseEdge, 4);
    }

    /// <summary>Reads every connected controller and answers "is this action's button down / just pressed?".</summary>
    public sealed class PadInput
    {
        [Flags]
        private enum B
        {
            None = 0, Up = 1, Down = 2, Left = 4, Right = 8, Start = 16, Back = 32, L3 = 64, R3 = 128,
            L1 = 256, R1 = 512, L2 = 1024, R2 = 2048, A = 4096, B_ = 8192, X = 16384, Y = 32768,
            StickUp = 1 << 16, StickDown = 1 << 17, StickLeft = 1 << 18, StickRight = 1 << 19,
        }

        private static readonly Dictionary<string, (B Button, string Ps, string Xbox)> Names = new(StringComparer.OrdinalIgnoreCase)
        {
            ["cross"] = (B.A, "CROSS", "A"), ["a"] = (B.A, "CROSS", "A"),
            ["circle"] = (B.B_, "CIRCLE", "B"), ["b"] = (B.B_, "CIRCLE", "B"),
            ["square"] = (B.X, "SQUARE", "X"), ["x"] = (B.X, "SQUARE", "X"),
            ["triangle"] = (B.Y, "TRIANGLE", "Y"), ["y"] = (B.Y, "TRIANGLE", "Y"),
            ["l1"] = (B.L1, "L1", "LB"), ["lb"] = (B.L1, "L1", "LB"),
            ["r1"] = (B.R1, "R1", "RB"), ["rb"] = (B.R1, "R1", "RB"),
            ["l2"] = (B.L2, "L2", "LT"), ["lt"] = (B.L2, "L2", "LT"),
            ["r2"] = (B.R2, "R2", "RT"), ["rt"] = (B.R2, "R2", "RT"),
            ["l3"] = (B.L3, "L3", "LS"), ["r3"] = (B.R3, "R3", "RS"),
            ["options"] = (B.Start, "OPTIONS", "MENU"), ["start"] = (B.Start, "OPTIONS", "MENU"),
            ["create"] = (B.Back, "CREATE", "VIEW"), ["back"] = (B.Back, "CREATE", "VIEW"),
            ["up"] = (B.Up, "UP", "UP"), ["down"] = (B.Down, "DOWN", "DOWN"),
            ["left"] = (B.Left, "LEFT", "LEFT"), ["right"] = (B.Right, "RIGHT", "RIGHT"),
        };

        private readonly InputManager input;
        public readonly PadBindings Map;
        private B now, before;

        public bool Connected { get; private set; }
        /// <summary>True on the frame the last controller was unplugged (or ran out of battery).</summary>
        public bool JustLost { get; private set; }
        public bool PlayStation { get; private set; }
        /// <summary>Anything on the pad was touched this frame.</summary>
        public bool Active => now != B.None;
        /// <summary>-1, 0 or 1 from the stick or d-pad.</summary>
        public float MoveX { get; private set; }

        public PadInput(InputManager input, PadBindings map)
        {
            this.input = input;
            Map = map;
            // Check the names now, so a typo in controls.json is reported clearly at start-up
            foreach (var list in new[] { map.Jump, map.LightAttack, map.HeavyAttack, map.Dash, map.Soul, map.Pause, map.Confirm, map.Back })
                foreach (var n in list)
                    if (!Names.ContainsKey(n)) throw new InvalidDataException($"data/controls.json: unknown button \"{n}\".");
        }

        public void Update()
        {
            before = now;
            now = B.None;
            MoveX = 0f;
            bool had = Connected;
            Connected = input.GamePads.Count > 0;
            JustLost = had && !Connected;

            foreach (var pad in input.GamePads)
            {
                var s = pad.State;
                var b = B.None;
                void If(GamePadButton g, B to) { if ((s.Buttons & g) != 0) b |= to; }
                If(GamePadButton.PadUp, B.Up); If(GamePadButton.PadDown, B.Down);
                If(GamePadButton.PadLeft, B.Left); If(GamePadButton.PadRight, B.Right);
                If(GamePadButton.Start, B.Start); If(GamePadButton.Back, B.Back);
                If(GamePadButton.LeftThumb, B.L3); If(GamePadButton.RightThumb, B.R3);
                If(GamePadButton.LeftShoulder, B.L1); If(GamePadButton.RightShoulder, B.R1);
                If(GamePadButton.A, B.A); If(GamePadButton.B, B.B_); If(GamePadButton.X, B.X); If(GamePadButton.Y, B.Y);
                if (s.LeftTrigger > Map.TriggerThreshold) b |= B.L2;
                if (s.RightTrigger > Map.TriggerThreshold) b |= B.R2;

                // Once leaning, the stick has to come back a bit further before it counts as let go (no flicker)
                float Zone(B dir) => Map.AimDeadZone - ((before & dir) != 0 ? 0.1f : 0f);
                if (s.LeftThumb.Y > Zone(B.StickUp)) b |= B.StickUp;
                if (s.LeftThumb.Y < -Zone(B.StickDown)) b |= B.StickDown;
                if (s.LeftThumb.X < -Zone(B.StickLeft)) b |= B.StickLeft;
                if (s.LeftThumb.X > Zone(B.StickRight)) b |= B.StickRight;

                if ((b & B.Left) != 0) MoveX = -1f;
                else if ((b & B.Right) != 0) MoveX = 1f;
                else if (MathF.Abs(s.LeftThumb.X) > Map.MoveDeadZone) MoveX = MathF.Sign(s.LeftThumb.X);

                if (b != B.None) PlayStation = IsSony(pad);
                now |= b;
            }
            if (now == B.None && !had && Connected) PlayStation = IsSony(input.GamePads[0]);
        }

        // DirectInput product ids start with the vendor: 054c is Sony
        private static bool IsSony(IGamePadDevice pad) => pad.ProductId.ToByteArray() is [0x4c, 0x05, ..];

        private static B Mask(string[] names) => names.Aggregate(B.None, (m, n) => m | Names[n].Button);
        public bool Down(string[] action) => (now & Mask(action)) != 0;
        public bool Pressed(string[] action) => (now & ~before & Mask(action)) != 0;

        public bool UpHeld => (now & (B.Up | B.StickUp)) != 0;
        public bool DownHeld => (now & (B.Down | B.StickDown)) != 0;
        public bool UpPressed => Edge(B.Up | B.StickUp);
        public bool DownPressed => Edge(B.Down | B.StickDown);
        public bool LeftPressed => Edge(B.Left | B.StickLeft);
        public bool RightPressed => Edge(B.Right | B.StickRight);
        private bool Edge(B any) => (now & any) != 0 && (before & any) == 0;

        /// <summary>What to call an action's first button on screen ("SQUARE" or "X").</summary>
        public string Label(string[] action) => action.Length == 0 ? "-" : PlayStation ? Names[action[0]].Ps : Names[action[0]].Xbox;
    }
}
