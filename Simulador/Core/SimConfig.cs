using System.Text;

namespace Sim.Core;

/// <summary>Parâmetros de uma execução. Tudo que pode variar em um experimento está aqui.</summary>
public class SimConfig
{
    public static readonly string[] Policies = { "fcfs", "rr", "priority", "priority-preemptive" };
    public static readonly string[] Replacements = { "fifo", "lru" };

    public string Workload { get; set; }
    public string Policy { get; set; } = "fcfs";
    public int Quantum { get; set; } = 4;
    public int ContextSwitchCost { get; set; } = 1;
    public int PageSize { get; set; } = 256;
    public int Frames { get; set; } = 8;
    public string Replacement { get; set; } = "fifo";
    public int BlockDeviceTime { get; set; } = 6;
    public int CharDeviceTime { get; set; } = 2;
    public int PageFaultTime { get; set; } = 5;
    public int DiskBlocks { get; set; } = 256;
    public int BlockSize { get; set; } = 512;
    public long Seed { get; set; } = 42;
    public long MaxTime { get; set; } = 5_000_000;
    public string LogFile { get; set; }
    public bool PrintLog { get; set; } = true;

    public SimConfig Copy() => (SimConfig)MemberwiseClone();

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Workload)) throw new ConfigException("--workload é obrigatório");
        if (!Policies.Contains(Policy))
            throw new ConfigException($"--policy inválida: '{Policy}' (use {string.Join(", ", Policies)})");
        if (Policy == "rr" && Quantum < 1) throw new ConfigException("--quantum deve ser >= 1");
        if (ContextSwitchCost < 0) throw new ConfigException("--cs-cost deve ser >= 0");
        if (PageSize < 1) throw new ConfigException("--page-size deve ser >= 1");
        if (Frames < 1) throw new ConfigException("--frames deve ser >= 1");
        if (!Replacements.Contains(Replacement))
            throw new ConfigException($"--replacement inválido: '{Replacement}' (use fifo ou lru)");
        if (BlockDeviceTime < 1) throw new ConfigException("--block-time deve ser >= 1");
        if (CharDeviceTime < 1) throw new ConfigException("--char-time deve ser >= 1");
        if (PageFaultTime < 1) throw new ConfigException("--fault-time deve ser >= 1");
        if (DiskBlocks < 1) throw new ConfigException("--disk-blocks deve ser >= 1");
        if (BlockSize < 8) throw new ConfigException("--block-size deve ser >= 8");
        if (MaxTime < 1) throw new ConfigException("--max-time deve ser >= 1");
    }

    /// <summary>Texto registrado no início do log.</summary>
    public string Describe()
    {
        var sb = new StringBuilder();
        sb.Append("workload=").Append(Workload).Append(" policy=").Append(Policy);
        if (Policy == "rr") sb.Append(" quantum=").Append(Quantum);
        sb.Append(" cs-cost=").Append(ContextSwitchCost)
          .Append(" page-size=").Append(PageSize).Append(" frames=").Append(Frames)
          .Append(" replacement=").Append(Replacement)
          .Append(" block-time=").Append(BlockDeviceTime).Append(" char-time=").Append(CharDeviceTime)
          .Append(" fault-time=").Append(PageFaultTime)
          .Append(" disk-blocks=").Append(DiskBlocks).Append(" block-size=").Append(BlockSize)
          .Append(" seed=").Append(Seed);
        return sb.ToString();
    }
}
