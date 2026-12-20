using System.Text.Json.Serialization;

namespace SbModKit.Core.Domain;

/// <summary>
/// Um conjunto de mods de <c>~mods</c> que o usuário guardou com um nome, para voltar a ele. Guarda o conteúdo de cada um,
/// pela impressão digital, e o lugar exato dos arquivos, porque a pasta e o nome decidem qual mod vale.
/// </summary>
public sealed record ModProfile
{
    public const int CurrentFormat = 1;

    public int Format { get; init; } = CurrentFormat;

    public required string Name { get; init; }

    public required DateTimeOffset SavedAt { get; init; }

    /// <summary>Os mods ligados e os que estavam em <c>~mods</c> com <c>.disabled</c> no nome, que voltam a ficar assim.</summary>
    public required IReadOnlyList<ProfileMod> Mods { get; init; }

    /// <summary>As pastas de <c>~mods</c> que já estavam vazias, a partir dela: uma troca não as tira.</summary>
    public IReadOnlyList<string> EmptyFolders { get; init; } = [];
}

/// <param name="Id">O caminho em <c>~mods</c>, sem extensão.</param>
/// <param name="Files">
/// Os arquivos do mod, a partir de <c>~mods</c>, com <c>/</c>: o que o perfil guarda numa máquina vale em outra pasta do jogo.
/// Um pacote do SBModKit inclui o manifesto.
/// </param>
public sealed record ProfileMod(string Id, string Fingerprint, IReadOnlyList<string> Files)
{
    /// <summary>O .pak não tinha o final que o esconde do jogo. O nome do manifesto de um pacote não diz nada: o jogo não o lê.</summary>
    [JsonIgnore]
    public bool IsOn => !Files.Any(f => GameLayout.IsDisabledName(f) && GameLayout.ActiveName(f).EndsWith(".pak", StringComparison.OrdinalIgnoreCase));

    [JsonIgnore]
    public string Name => Id[(Id.LastIndexOf('/') + 1)..];
}
