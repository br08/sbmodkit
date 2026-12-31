namespace SbModKit.Install;

/// <summary>O que acontece com a versão anterior do pacote ao desfazer uma reinstalação.</summary>
public enum PreviousVersion
{
    /// <summary>Não havia uma, ou não há nada dela a trazer.</summary>
    None,
    Returns,
    /// <summary>Os arquivos de jogo dela são os que estão lá, e o pacote continua no jogo.</summary>
    Same,
    /// <summary>Falta a cópia de algum arquivo, nada dela volta, e o pacote sai do jogo.</summary>
    Missing,
}

/// <summary>
/// O que desfazer uma instalação faria com cada mod, sem os arquivos um a um, que são do plano (<see cref="Installer.PlanRollback"/>).
/// Os mods estão pelo ID do registro.
/// </summary>
public sealed record UndoOutlook
{
    /// <summary>Por que o plano recusaria; nulo se não recusaria, ou se é por causa de <see cref="Off"/>.</summary>
    public string? Refusal { get; init; }

    /// <summary>Os que ela instalou e que estão desligados. Com um deles assim, o plano recusa.</summary>
    public IReadOnlySet<string> Off { get; init; } = new HashSet<string>();

    /// <summary>Os que ela instalou e que ainda estão onde o plano os apaga.</summary>
    public IReadOnlySet<string> Leaving { get; init; } = new HashSet<string>();

    /// <summary>Os que ela tirou e que o plano traz de volta.</summary>
    public IReadOnlySet<string> Returning { get; init; } = new HashSet<string>();

    public PreviousVersion Previous { get; init; }
}
