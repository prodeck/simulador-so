namespace Sim.Core;

/// <summary>Falha interna ou violação de invariante durante a simulação.</summary>
public class SimulationException : Exception
{
    public SimulationException(string message) : base(message) { }
}

/// <summary>Parâmetro de linha de comando ou configuração inválida.</summary>
public class ConfigException : Exception
{
    public ConfigException(string message) : base(message) { }
}
