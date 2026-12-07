// Mesure d'un passage lent : durée, temps de processeur du fil, étapes, ramasse-miettes, défauts de page et
// mémoire libre. Temps de processeur très inférieur à la durée : le fil ne calculait pas (attente du disque, de
// mémoire renvoyée sur disque, d'un verrou, ou processeur pris par d'autres). Lecture seule, aucune dépendance au jeu : essayée par ReglesHarness.
// Une mesure impossible vaut « ? » : elle ne doit jamais interrompre ce qu'elle mesure.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace FM27Explorer;

internal sealed class SlowTrace
{
    private readonly Stopwatch _watch = new();
    private readonly StringBuilder _steps = new();
    private long _cpu, _faults;
    private int _gc0, _gc1, _gc2;

    public void Start()
    {
        _steps.Clear();
        _cpu = ThreadTime();
        _faults = PageFaults();
        _gc0 = GC.CollectionCount(0); _gc1 = GC.CollectionCount(1); _gc2 = GC.CollectionCount(2);
        _watch.Restart();
    }

    // Fin d'une étape : millisecondes écoulées depuis le départ
    public void Step(string name) => _steps.Append(' ').Append(name).Append('=').Append(_watch.ElapsedMilliseconds);

    public long Stop()
    {
        _watch.Stop();
        return _watch.ElapsedMilliseconds;
    }

    // À demander juste après Stop
    public string Report()
    {
        long cpu = ThreadTime(), faults = PageFaults();
        string processor = cpu < 0 || _cpu < 0 ? "?" : ((cpu - _cpu) / 10_000).ToString(CultureInfo.InvariantCulture);
        string pages = faults < 0 || _faults < 0 ? "?" : ((uint)(faults - _faults)).ToString(CultureInfo.InvariantCulture);
        return _watch.ElapsedMilliseconds + " ms (processeur " + processor + " ms) ; étapes terminées (ms) :" + _steps +
               " ; ramasse-miettes +" + (GC.CollectionCount(0) - _gc0) + "/+" + (GC.CollectionCount(1) - _gc1) + "/+" + (GC.CollectionCount(2) - _gc2) +
               " ; défauts de page +" + pages + " ; mémoire libre " + FreeMemory();
    }

    // Temps de processeur de ce fil, en unités de 100 ns ; -1 : illisible
    private static long ThreadTime()
    {
        try { return GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user) ? kernel + user : -1; }
        catch (Exception) { return -1; }
    }

    // Défauts de page du processus entier depuis son lancement ; -1 : illisible
    private static long PageFaults()
    {
        try
        {
            var counters = new ProcessMemory { Size = (uint)Marshal.SizeOf<ProcessMemory>() };
            return K32GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.Size) ? counters.PageFaultCount : -1;
        }
        catch (Exception) { return -1; }
    }

    private static string FreeMemory()
    {
        try
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (!GlobalMemoryStatusEx(ref status)) return "?";
            const double Go = 1024.0 * 1024 * 1024;
            return (status.AvailablePhysical / Go).ToString("F1", CultureInfo.InvariantCulture) + " Go sur " +
                   (status.TotalPhysical / Go).ToString("F1", CultureInfo.InvariantCulture);
        }
        catch (Exception) { return "?"; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemory
    {
        public uint Size, PageFaultCount;
        public UIntPtr PeakWorkingSet, WorkingSet, PeakPagedPool, PagedPool, PeakNonPagedPool, NonPagedPool, PageFile, PeakPageFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtended;
    }

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool GetThreadTimes(IntPtr thread, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool K32GetProcessMemoryInfo(IntPtr process, ref ProcessMemory counters, uint size);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
