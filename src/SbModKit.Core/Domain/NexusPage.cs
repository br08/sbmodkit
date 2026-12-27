namespace SbModKit.Core.Domain;

/// <summary>A página de um mod no Nexus.</summary>
/// <param name="Id">O número dela, que está no endereço.</param>
/// <param name="Name">O nome que o autor deu ao mod.</param>
public sealed record NexusPage(int Id, string Name);

/// <summary>De que página do Nexus veio cada arquivo baixado.</summary>
public interface INexusPages
{
    /// <summary>Busca o que ainda não se sabe destes arquivos. Sem internet, fica valendo o que já se sabia.</summary>
    Task UpdateAsync(IReadOnlyList<FileInfo> files, CancellationToken cancellation);

    /// <summary>A página do arquivo, pelo que já se sabe; nula se nada.</summary>
    NexusPage? Find(FileInfo file);
}
