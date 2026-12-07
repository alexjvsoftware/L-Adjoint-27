// Depuis combien de temps la souris et le clavier n'ont pas servi (Windows : seul l'instant du dernier
// geste est lu, jamais les touches ni la position).

using System;
using System.Runtime.InteropServices;

namespace FM27Explorer;

internal static class UserActivity
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    // Illisible : considéré comme inactif (la lecture garde sa pleine vitesse)
    public static double SecondsSinceInput()
    {
        try
        {
            var info = new LastInputInfo { Size = 8 };
            if (!GetLastInputInfo(ref info)) return double.MaxValue;
            return unchecked((uint)Environment.TickCount - info.Time) / 1000.0;
        }
        catch { return double.MaxValue; }
    }
}
