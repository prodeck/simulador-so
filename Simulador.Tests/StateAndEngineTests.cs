using Sim.Core;
using Sim.Processes;
using ThreadState = Sim.Processes.ThreadState;
using static Sim.Tests.T;
using static Sim.Tests.TS;

namespace Sim.Tests;

public static class StateAndEngineTests
{
    public static void All()
    {
        Section("Clock lógico, fila de eventos e transições de estado");

        Test("fila de eventos processa em ordem de tempo e avança o clock", () =>
        {
            var e = new SimulationEngine(1000);
            var seen = new List<long>();
            foreach (long t in new long[] { 5, 1, 3 })
                e.ScheduleEvent(new Event(t, EventType.ARRIVAL, null, "x", () => seen.Add(e.CurrentClock)));
            e.Run();
            AssertEquals(new List<long> { 1, 3, 5 }, seen, "ordem dos eventos");
            AssertEquals(5L, e.CurrentClock, "clock final");
        });

        Test("empate no mesmo instante: chegada antes de fim de fatia antes de reavaliação (determinístico)", () =>
        {
            var e = new SimulationEngine(1000);
            var seen = new List<string>();
            e.ScheduleEvent(new Event(4, EventType.RESCHEDULE, null, "r", () => seen.Add("RESCHEDULE")));
            e.ScheduleEvent(new Event(4, EventType.SLICE_END, null, "s", () => seen.Add("SLICE_END")));
            e.ScheduleEvent(new Event(4, EventType.ARRIVAL, null, "a", () => seen.Add("ARRIVAL")));
            e.Run();
            AssertEquals(new List<string> { "ARRIVAL", "SLICE_END", "RESCHEDULE" }, seen, "ordem de desempate");
        });

        Test("não é possível agendar evento no passado", () =>
        {
            var e = new SimulationEngine(1000);
            e.ScheduleEvent(new Event(5, EventType.ARRIVAL, null, "a", () =>
                AssertThrows<SimulationException>(() =>
                    e.ScheduleEvent(new Event(2, EventType.ARRIVAL, null, "passado", () => { })), "passado")));
            e.Run();
        });

        Test("evento cancelado não é executado", () =>
        {
            var e = new SimulationEngine(1000);
            bool ran = false;
            var ev = new Event(3, EventType.SLICE_END, null, "c", () => ran = true);
            e.ScheduleEvent(ev);
            ev.Cancel();
            e.Run();
            AssertTrue(!ran, "evento cancelado executou");
        });

        Test("transições legais e ilegais de thread", () =>
        {
            AssertTrue(ThreadState.NEW.CanGoTo(ThreadState.READY), "NEW->READY");
            AssertTrue(ThreadState.READY.CanGoTo(ThreadState.RUNNING), "READY->RUNNING");
            AssertTrue(ThreadState.RUNNING.CanGoTo(ThreadState.BLOCKED), "RUNNING->BLOCKED");
            AssertTrue(ThreadState.BLOCKED.CanGoTo(ThreadState.READY), "BLOCKED->READY");
            AssertTrue(!ThreadState.NEW.CanGoTo(ThreadState.RUNNING), "NEW->RUNNING deve ser ilegal");
            AssertTrue(!ThreadState.BLOCKED.CanGoTo(ThreadState.RUNNING), "BLOCKED->RUNNING deve ser ilegal");
            AssertTrue(!ThreadState.READY.CanGoTo(ThreadState.BLOCKED), "READY->BLOCKED deve ser ilegal");
            AssertTrue(!ThreadState.TERMINATED.CanGoTo(ThreadState.READY), "TERMINATED->READY deve ser ilegal");
            AssertTrue(!ProcessState.NEW.CanGoTo(ProcessState.RUNNING), "processo NEW->RUNNING ilegal");
        });

        Test("toda mudança de estado aparece no log com sua causa (ciclo completo de uma thread)", () =>
        {
            var log = Run(Cfg("fcfs"), Small).Logger.Lines;
            int admission = IndexOf(log, "ADMISSION", "P1.T1", "NEW->READY");
            int dispatch = IndexOf(log, "DISPATCH", "P1.T1", "READY->RUNNING");
            int block = IndexOf(log, "BLOCK", "P1.T1", "RUNNING->BLOCKED");
            int unblock = IndexOf(log, "UNBLOCK", "P1.T1", "BLOCKED->READY");
            int term = IndexOf(log, "TERMINATION", "P1.T1", "RUNNING->TERMINATED");
            AssertTrue(admission >= 0 && dispatch > admission, "admissão antes do despacho");
            AssertTrue(block > dispatch, "bloqueio depois do despacho");
            AssertTrue(unblock > block, "desbloqueio depois do bloqueio");
            AssertTrue(term > unblock, "término por último");
            AssertTrue(IndexOf(log, "RUNNING->BLOCKED; P1 RUNNING->BLOCKED") >= 0, "estado do processo acompanha a thread");
        });

        Test("log registra a configuração no início e o relógio nunca retrocede", () =>
        {
            var log = Run(Cfg("rr"), Small).Logger.Lines;
            AssertTrue(log[1].StartsWith("# config:") && log[1].Contains("seed=42"), "config com semente no início do log");
            long prev = -1;
            foreach (string l in log)
            {
                if (!l.StartsWith("t=")) continue;
                long t = long.Parse(l.Substring(2, 6));
                AssertTrue(t >= prev, "clock retrocedeu: " + l);
                prev = t;
            }
        });
    }
}
