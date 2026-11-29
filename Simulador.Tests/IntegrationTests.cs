using Sim.Core;
using Sim.Os;
using Sim.Workload;
using static Sim.Tests.T;
using static Sim.Tests.TS;

namespace Sim.Tests;

public static class IntegrationTests
{
    private static string Read(string f) => File.ReadAllText(Path.Combine("workloads", f));

    private static int Cli(params string[] args) => Program.Run(args, new StringWriter(), new StringWriter());

    public static void All()
    {
        Section("Integração, determinismo, validação de carga e CLI");

        Test("cargas prontas executam com as quatro políticas e todos os processos terminam", () =>
        {
            foreach (string f in new[] { "cpu_bound.txt", "io_bound.txt", "mixed.txt" })
            {
                foreach (string pol in new[] { "fcfs", "rr", "priority", "priority-preemptive" })
                {
                    var c = Cfg(pol);
                    c.ContextSwitchCost = 1; c.Frames = 4;
                    var r = Run(c, Read(f));
                    AssertEquals(r.Summary.TotalProcesses, r.Summary.FinishedProcesses, f + "/" + pol);
                }
            }
        });

        Test("determinismo: mesma carga, configuração e semente => mesmo log e mesmas métricas", () =>
        {
            var c = Cfg("rr"); c.Quantum = 3; c.ContextSwitchCost = 1; c.Frames = 4;
            var a = Run(c, Read("mixed.txt"));
            var b = Run(c.Copy(), Read("mixed.txt"));
            AssertEquals(a.Logger.Lines.ToList(), b.Logger.Lines.ToList(), "logs");
            AssertEquals(a.Summary.Text, b.Summary.Text, "métricas");
        });

        Test("gerador de cargas é reprodutível pela semente", () =>
        {
            AssertEquals(WorkloadGenerator.Generate("mixed", 6, 7), WorkloadGenerator.Generate("mixed", 6, 7), "mesma semente");
            AssertTrue(WorkloadGenerator.Generate("mixed", 6, 7) != WorkloadGenerator.Generate("mixed", 6, 8), "sementes diferentes");
            foreach (string t in new[] { "cpu", "io", "mixed" })
            {
                var r = Run(Cfg("rr"), WorkloadGenerator.Generate(t, 8, 11));
                AssertEquals(8, r.Summary.FinishedProcesses, "carga gerada " + t);
            }
        });

        Test("validação da carga: mensagens com linha e causa", () =>
        {
            var devs = Kernel.DeviceNames;
            string[][] bad =
            {
                new[] { "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU x\nENDPROCESS\n", ":2:" },
                new[] { "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 0\nENDPROCESS\n", "CPU" },
                new[] { "PROCESS 1 ARRIVAL 0 PRIORITY 1\n IO FLOPPY BLOCKING\nENDPROCESS\n", "dispositivo desconhecido" },
                new[] { "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 1\n", "ENDPROCESS ausente" },
                new[] { "PROCESS 1 ARRIVAL 0\n CPU 1\nENDPROCESS\n", "PRIORITY é obrigatório" },
                new[] { "PROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 1\nENDPROCESS\nPROCESS 1 ARRIVAL 0 PRIORITY 1\n CPU 1\nENDPROCESS\n", "pid duplicado" },
                new[] { "CPU 3\n", "fora de PROCESS" },
                new[] { "PROCESS 1 ARRIVAL 0 PRIORITY 1\nENDPROCESS\n", "não possui threads" },
                new[] { "PROCESS 1 ARRIVAL 0 PRIORITY 1\n MEM -4\nENDPROCESS\n", "negativo" },
                new[] { "PROCESS 1 ARRIVAL 0 PRIORITY 1\n FILE OPEN /a RW\nENDPROCESS\n", "uso: FILE OPEN" },
                new[] { "# só comentário\n", "nenhum processo" },
            };
            foreach (string[] b in bad)
            {
                try
                {
                    WorkloadParser.Parse(b[0], "w.txt", devs);
                }
                catch (WorkloadException e)
                {
                    AssertTrue(e.Message.Contains(b[1]), $"mensagem '{e.Message}' deveria conter '{b[1]}'");
                    continue;
                }
                throw new Exception("deveria rejeitar: " + b[0]);
            }
        });

        Test("validação de parâmetros de configuração", () =>
        {
            var casos = new List<Action<SimConfig>>
            {
                c => c.Policy = "sjf", c => c.Quantum = 0, c => c.Frames = 0, c => c.PageSize = 0,
                c => c.ContextSwitchCost = -1, c => c.BlockDeviceTime = 0, c => c.Replacement = "clock"
            };
            foreach (var caso in casos)
            {
                var c = Cfg("rr");
                caso(c);
                AssertThrows<ConfigException>(() => c.Validate(), "configuração inválida");
            }
        });

        Test("CLI: execução válida retorna 0; parâmetros inválidos retornam 2 sem gerar arquivo", () =>
        {
            string outFile = Path.Combine(Path.GetTempPath(), "teste_cli_sim.log");
            File.Delete(outFile);
            AssertEquals(0, Cli("run", "--workload", "workloads/verify_small.txt", "--policy", "rr", "--quantum", "2", "--no-log"), "válido");
            AssertEquals(2, Cli("run", "--workload", "workloads/verify_small.txt", "--quantum", "abc"), "quantum não numérico");
            AssertEquals(2, Cli("run", "--workload", "workloads/verify_small.txt", "--policy", "rr", "--quantum", "0", "--log-file", outFile), "quantum zero");
            AssertEquals(2, Cli("run", "--workload", "nao_existe.txt"), "arquivo inexistente");
            AssertEquals(2, Cli("run", "--workload", "workloads/verify_small.txt", "--bogus", "1"), "opção desconhecida");
            AssertEquals(2, Cli("run"), "sem --workload");
            AssertTrue(!File.Exists(outFile), "nenhum arquivo de resultado deve ser criado em caso de erro");
            AssertEquals(0, Cli("run", "--workload", "workloads/verify_small.txt", "--no-log", "--log-file", outFile), "com --log-file");
            AssertTrue(File.Exists(outFile), "log gravado");
            string[] lines = File.ReadAllLines(outFile);
            AssertTrue(lines[1].StartsWith("# config:"), "configuração no início do arquivo de log");
            File.Delete(outFile);
        });

        Test("CLI: carga gerada pela semente (gen:...) é reprodutível", () =>
        {
            AssertEquals(0, Cli("run", "--workload", "gen:mixed:5", "--seed", "3", "--no-log"), "gen");
            AssertEquals(2, Cli("run", "--workload", "gen:xyz:5"), "tipo inválido");
        });
    }
}
