using Sim.Core;
using Sim.Os;
using Sim.Workload;

namespace Sim;

/// <summary>Fachada: executa uma simulação completa a partir da configuração e do texto da carga.</summary>
public static class Simulation
{
    public class Result
    {
        public Logger Logger { get; init; }
        public MetricsManager.Summary Summary { get; init; }
        public Kernel Kernel { get; init; }
    }

    public static Result Run(SimConfig config, string workloadText, string sourceName)
    {
        config.Validate();
        var procs = WorkloadParser.Parse(workloadText, sourceName, Kernel.DeviceNames);
        var logger = new Logger();
        var metrics = new MetricsManager();
        var engine = new SimulationEngine(config.MaxTime);
        engine.Attach(logger, metrics);
        var kernel = new Kernel(config, engine, logger, metrics);
        MetricsManager.Summary summary = kernel.Run(procs);
        return new Result { Logger = logger, Summary = summary, Kernel = kernel };
    }
}
