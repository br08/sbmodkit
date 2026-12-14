namespace SbModKit.Core.Domain;

/// <summary>Asset listado num mod, sem a classe.</summary>
/// <param name="ContentHash">Identifica o conteúdo; nulo se o formato do mod não o registra.</param>
public sealed record ListedAsset(string GamePath, string FilePath, ulong? PackageId, long Size, bool HasBulkData, string? ContentHash = null);

/// <summary>O que a varredura já descobriu antes, para não perguntar de novo às ferramentas.</summary>
public interface IModIndex
{
    /// <summary>Conteúdo do mod com esta impressão digital; nulo se ele ainda não foi lido.</summary>
    IReadOnlyList<ListedAsset>? Find(string fingerprint);

    void Save(string fingerprint, IReadOnlyList<ListedAsset> assets);

    /// <summary>Classe do asset no vanilla, se ele já foi aberto alguma vez.</summary>
    string? ClassOf(string gamePath);
}
