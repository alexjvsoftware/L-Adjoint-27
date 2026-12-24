// Ce que les lecteurs de notes attendent du jeu, remplacé pour le banc hors jeu.
using System;

namespace BepInEx
{
    internal static class Paths
    {
        public static string ConfigPath = AppContext.BaseDirectory;
    }
}

namespace FM27Explorer
{
    internal static class Plugin
    {
        public static readonly Journal L = new();

        internal sealed class Journal
        {
            public void LogWarning(string message) => Console.WriteLine(message);
            public void LogMessage(string message) => Console.WriteLine(message);
        }
    }
}
