using static Sim.Tests.T;
using static Sim.Tests.TS;

namespace Sim.Tests;

public static class MetricsTests
{
    public static void All()
    {
        Section("Métricas (valores calculados à mão para verify_small)");

        Test("FCFS: retorno, espera, resposta, utilização e trocas", () =>
        {
            var s = Run(Cfg("fcfs"), Small).Summary;
            AssertEquals(14L, s.Makespan, "makespan");
            AssertEquals(14L, s.CpuBusy, "CPU útil");
            AssertNear(1.0, s.CpuUtilization, 1e-9, "utilização da CPU");
            AssertNear(31.0 / 3, s.AvgTurnaround, 1e-9, "retorno médio");
            AssertNear(13.0 / 3, s.AvgWaiting, 1e-9, "espera média");
            AssertNear(10.0 / 3, s.AvgResponse, 1e-9, "resposta média");
            AssertNear(3.0 / 14, s.Throughput, 1e-9, "throughput");
            AssertEquals(3, s.ContextSwitches, "trocas de contexto");
            AssertNear(4.0 / 14, s.DeviceUtilization["DISK"], 1e-9, "utilização do disco");
        });

        Test("RR q=2: valores esperados", () =>
        {
            var c = Cfg("rr"); c.Quantum = 2;
            var s = Run(c, Small).Summary;
            AssertEquals(18L, s.Makespan, "makespan");
            AssertEquals(14L, s.CpuBusy, "CPU útil");
            AssertEquals(6, s.ContextSwitches, "trocas");
            AssertEquals(4, s.Preemptions, "preempções");
            AssertNear(35.0 / 3, s.AvgTurnaround, 1e-9, "retorno médio");
            AssertNear(17.0 / 3, s.AvgWaiting, 1e-9, "espera média");
            AssertNear(1.0, s.AvgResponse, 1e-9, "resposta média");
        });

        Test("sobrecarga é informada separadamente da utilização útil", () =>
        {
            var c = Cfg("rr"); c.Quantum = 2; c.ContextSwitchCost = 1;
            var s = Run(c, Small).Summary;
            AssertEquals(s.ContextSwitches, s.CpuOverhead, "custo 1 => sobrecarga = nº de trocas");
            AssertEquals(14L, s.CpuBusy, "carga útil não muda");
            AssertEquals(s.Makespan, s.CpuBusy + s.CpuOverhead + s.CpuIdle, "útil + sobrecarga + ociosa = total");
        });
    }
}
