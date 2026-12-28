using System.Security.Cryptography;
using SbModKit.Cache;
using SbModKit.Core.Domain;
using SbModKit.Scanner;

namespace SbModKit.Workspace;

/// <summary>
/// De que página do Nexus veio cada arquivo baixado. Quase todo download tem o número da página no nome; os que o usuário ou
/// o autor renomeou são reconhecidos pelo conteúdo. As respostas ficam no cache, e sem internet valem elas.
/// </summary>
/// <param name="client">Nulo para nunca usar a internet: só vale o que já está no cache.</param>
public sealed class NexusPages(NexusStore store, INexusClient? client, Action<string>? notify = null, TimeProvider? clock = null) : INexusPages
{
    /// <summary>Os autores mudam o nome das páginas de vez em quando.</summary>
    private static readonly TimeSpan NameAge = TimeSpan.FromDays(30);

    /// <summary>Uma página que não apareceu pode ter sido só escondida por um tempo.</summary>
    private static readonly TimeSpan AbsenceAge = TimeSpan.FromDays(1);

    /// <summary>Sem internet, cada leitura da pasta de mods esperaria por uma resposta que não vem.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _turn = new(1);
    private volatile Known? _known;
    private DateTimeOffset _waitUntil;

    /// <summary>Tudo o que se sabe; trocado inteiro a cada resposta, porque é lido por várias threads.</summary>
    private sealed record Known(IReadOnlyDictionary<int, SavedPage> Pages, IReadOnlyDictionary<string, SavedFile> Files);

    private Known Current => _known ??= Load();

    private Known Load() => new(store.Pages().ToDictionary(p => p.Id), store.Files().ToDictionary(f => f.Path, StringComparer.Ordinal));

    public NexusPage? Find(FileInfo file)
    {
        var known = Current;
        return IdOf(file, known) is { } id && known.Pages.GetValueOrDefault(id)?.Name is { } name ? new NexusPage(id, name) : null;
    }

    public async Task UpdateAsync(IReadOnlyList<FileInfo> files, CancellationToken cancellation)
    {
        if (client is null) return;
        await _turn.WaitAsync(cancellation);
        try
        {
            if (_clock.GetUtcNow() < _waitUntil) return;
            await UpdatePagesAsync([.. files.Select(f => IdOf(f, Current)).OfType<int>().Distinct().Where(IsOld)], cancellation);
            // Uma página escondida não aparece pelo número, mas o Nexus ainda reconhece os arquivos dela.
            await UpdateFilesAsync([.. files.Where(f => Find(f) is null && !IsRecent(FileOf(f, Current)))], cancellation);
        }
        catch (NexusException e)
        {
            _waitUntil = _clock.GetUtcNow() + RetryAfter;
            notify?.Invoke(Tr($"Couldn't get the mod names from Nexus: {e.Message}. The ones that aren't known yet are shown with the file name."));
        }
        finally
        {
            _turn.Release();
        }
    }

    private async Task UpdatePagesAsync(IReadOnlyList<int> ids, CancellationToken cancellation)
    {
        if (ids.Count == 0) return;
        notify?.Invoke(Tr("Getting the mod names from Nexus…"));
        var names = (await client!.FindPagesAsync(ids, cancellation)).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Name);
        // Um mod tirado do Nexus continua com o nome que tinha.
        Save([.. ids.Select(id => new SavedPage(id, names.GetValueOrDefault(id) ?? Current.Pages.GetValueOrDefault(id)?.Name, _clock.GetUtcNow()))], []);
    }

    private async Task UpdateFilesAsync(IReadOnlyList<FileInfo> files, CancellationToken cancellation)
    {
        if (files.Count == 0) return;
        notify?.Invoke(Tr("Asking Nexus which mods the files without a number in the name belong to…"));
        var hashes = new List<(FileInfo File, string Md5)>();
        foreach (var file in files)
        {
            try
            {
                hashes.Add((file, FileOf(file, Current)?.Md5 ?? await HashAsync(file, cancellation)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Pode ser um download em andamento: fica para a próxima leitura.
            }
        }
        if (hashes.Count == 0) return;
        var found = await client!.FindFilesAsync([.. hashes.Select(h => h.Md5).Distinct()], cancellation);
        var now = _clock.GetUtcNow();
        Save(
            [.. found.Values.DistinctBy(p => p.Id).Select(p => new SavedPage(p.Id, p.Name, now))],
            [.. hashes.Select(h => new SavedFile(h.File.FullName, h.File.Length, h.File.LastWriteTimeUtc.Ticks, h.Md5, found.GetValueOrDefault(h.Md5)?.Id, now))]);
    }

    private void Save(IReadOnlyList<SavedPage> pages, IReadOnlyList<SavedFile> files)
    {
        store.Save(pages);
        store.Save(files);
        _known = Load();
    }

    /// <summary>O número que está no nome do arquivo não vale se o conteúdo é de outra página.</summary>
    private static int? IdOf(FileInfo file, Known known) => FileOf(file, known)?.Page ?? ArchiveCatalog.Describe(file.Name).NexusId;

    private static SavedFile? FileOf(FileInfo file, Known known) => known.Files.GetValueOrDefault(file.FullName) is { } saved && saved.IsOf(file) ? saved : null;

    private bool IsOld(int id) => Current.Pages.GetValueOrDefault(id) is not { } page || _clock.GetUtcNow() - page.CheckedAt > (page.Name is null ? AbsenceAge : NameAge);

    private bool IsRecent(SavedFile? file) => file is not null && _clock.GetUtcNow() - file.CheckedAt <= AbsenceAge;

    private static async Task<string> HashAsync(FileInfo file, CancellationToken cancellation)
    {
        await using var stream = file.OpenRead();
        // O MD5 é a chave de busca do Nexus, e não uma proteção.
        return Convert.ToHexStringLower(await MD5.HashDataAsync(stream, cancellation));
    }
}
