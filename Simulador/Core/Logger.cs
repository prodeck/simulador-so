using System.Text;

namespace Sim.Core;

/// <summary>Registro textual de eventos. Cada linha: clock | tipo | objetos | descrição.</summary>
public class Logger
{
    private readonly List<string> _lines = new();

    public IReadOnlyList<string> Lines => _lines;

    public void Comment(string text) => _lines.Add("# " + text);

    public void Log(long clock, EventType type, string objects, string details)
    {
        _lines.Add(string.Format("t={0:D6} | {1,-20} | {2,-12} | {3}", clock, type, objects, details));
    }

    public void WriteTo(TextWriter output)
    {
        foreach (string l in _lines) output.WriteLine(l);
    }

    /// <summary>Grava em arquivo temporário e move, para nunca deixar um log pela metade.</summary>
    public void WriteToFile(string path, string extraText)
    {
        string tmp = path + ".tmp";
        var sb = new StringBuilder();
        foreach (string l in _lines) sb.Append(l).Append('\n');
        if (extraText != null) sb.Append(extraText);
        File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }
}
