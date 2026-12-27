using System.Collections;
using SbModKit.Core.Domain;

namespace SbModKit.Tests.Support;

/// <summary>As páginas do Nexus de alguns downloads, pelo nome do arquivo.</summary>
internal sealed class FakePages : INexusPages, IEnumerable
{
    private readonly Dictionary<string, NexusPage> _pages = [];

    public NexusPage this[string file]
    {
        set => _pages[file] = value;
    }

    /// <summary>Os arquivos de que se pediu a página, uma vez por pedido.</summary>
    public List<string> Updated { get; } = [];

    public Task UpdateAsync(IReadOnlyList<FileInfo> files, CancellationToken cancellation)
    {
        Updated.AddRange(files.Select(f => f.Name));
        return Task.CompletedTask;
    }

    public NexusPage? Find(FileInfo file) => _pages.GetValueOrDefault(file.Name);

    public IEnumerator GetEnumerator() => _pages.GetEnumerator();
}
