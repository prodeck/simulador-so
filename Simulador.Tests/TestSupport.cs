using Sim.Core;

namespace Sim.Tests;

/// <summary>Utilitários comuns aos testes.</summary>
public static class TS
{
    public static SimConfig Cfg(string policy) => new SimConfig
    {
        Workload = "teste",
        Policy = policy,
        ContextSwitchCost = 0,
        BlockDeviceTime = 4,
        CharDeviceTime = 2
    };

    public static Simulation.Result Run(SimConfig c, string workload) => Simulation.Run(c, workload, "teste");

    private static bool All(string line, string[] parts) => parts.All(p => line.Contains(p));

    /// <summary>Primeira linha do log que contém todos os fragmentos, ou null.</summary>
    public static string Find(IReadOnlyList<string> lines, params string[] parts) => lines.FirstOrDefault(l => All(l, parts));

    public static int Count(IReadOnlyList<string> lines, params string[] parts) => lines.Count(l => All(l, parts));

    public static int IndexOf(IReadOnlyList<string> lines, params string[] parts)
    {
        for (int i = 0; i < lines.Count; i++) if (All(lines[i], parts)) return i;
        return -1;
    }

    /// <summary>Carga de verificação manual (mesma de workloads/verify_small.txt).</summary>
    public const string Small =
        "PROCESS 1 ARRIVAL 0 PRIORITY 2\n  CPU 5\n  IO DISK BLOCKING\n  CPU 2\nENDPROCESS\n"
      + "PROCESS 2 ARRIVAL 1 PRIORITY 1\n  CPU 3\nENDPROCESS\n"
      + "PROCESS 3 ARRIVAL 2 PRIORITY 3\n  CPU 4\nENDPROCESS\n";
}
