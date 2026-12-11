using System;
using SoulRelease.Game;

namespace SoulRelease
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            using var game = new SoulGame(args);
            game.Run();
        }
    }
}
