using System.Collections;
using System.Text;

namespace Sim.Tests;

/// <summary>Mini-framework de testes (sem dependências externas).</summary>
public static class T
{
    private static int _passed, _failed;
    private static readonly List<string> Failures = new();

    public static void Test(string name, Action body)
    {
        try
        {
            body();
            _passed++;
            Console.WriteLine("  ok    " + name);
        }
        catch (Exception e)
        {
            _failed++;
            Failures.Add(name + " -> " + e.Message);
            Console.WriteLine("  FALHA " + name + "\n        " + e.GetType().Name + ": " + e.Message);
        }
    }

    public static void Section(string title) => Console.WriteLine("\n[" + title + "]");

    public static void AssertTrue(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }

    private static bool IsNumber(object o) => o is int || o is long || o is double || o is float || o is short || o is byte;

    private static bool Eq(object e, object a)
    {
        if (e == null || a == null) return e == null && a == null;
        if (IsNumber(e) && IsNumber(a)) return Convert.ToDouble(e) == Convert.ToDouble(a);
        if (e is IEnumerable ee && a is IEnumerable aa && e is not string && a is not string)
        {
            var le = ee.Cast<object>().ToList();
            var la = aa.Cast<object>().ToList();
            if (le.Count != la.Count) return false;
            for (int i = 0; i < le.Count; i++) if (!Eq(le[i], la[i])) return false;
            return true;
        }
        return e.Equals(a);
    }

    private static string Show(object o) =>
        o is IEnumerable en && o is not string ? "[" + string.Join(", ", en.Cast<object>()) + "]" : Convert.ToString(o);

    public static void AssertEquals(object expected, object actual, string msg)
    {
        if (!Eq(expected, actual))
            throw new Exception($"{msg}: esperado <{Show(expected)}> mas foi <{Show(actual)}>");
    }

    public static void AssertNear(double expected, double actual, double eps, string msg)
    {
        if (Math.Abs(expected - actual) > eps)
            throw new Exception($"{msg}: esperado <{expected}> mas foi <{actual}>");
    }

    public static void AssertThrows<TEx>(Action body, string msg) where TEx : Exception
    {
        try { body(); }
        catch (Exception e)
        {
            if (e is TEx) return;
            throw new Exception($"{msg}: esperava {typeof(TEx).Name} mas lançou {e.GetType().Name}: {e.Message}");
        }
        throw new Exception($"{msg}: esperava {typeof(TEx).Name} mas nada foi lançado");
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Console.WriteLine("=== Testes do simulador ===");
        StateAndEngineTests.All();
        SchedulingTests.All();
        MetricsTests.All();
        MemoryTests.All();
        IoTests.All();
        FileSystemTests.All();
        IntegrationTests.All();
        Console.WriteLine($"\nResultado: {_passed} passaram, {_failed} falharam.");
        if (_failed > 0)
        {
            Console.WriteLine("Falhas:");
            foreach (string f in Failures) Console.WriteLine("  - " + f);
            return 1;
        }
        return 0;
    }
}
