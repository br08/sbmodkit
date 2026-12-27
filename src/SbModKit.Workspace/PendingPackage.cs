using SbModKit.Core.Domain;
using SbModKit.Install;

namespace SbModKit.Workspace;

/// <summary>
/// Um pacote gerado e conferido que ainda não está na pasta de saída: fica numa pasta temporária até o usuário confirmar a
/// instalação. Se ele desistir, <see cref="Dispose"/> o descarta, e a pasta de saída continua como estava.
/// </summary>
/// <param name="built">O pacote, na pasta temporária.</param>
/// <param name="destination">A pasta dele na pasta de saída, que pode ainda não existir.</param>
/// <param name="replaces">O usuário aceitou passar por cima de outro pacote com o mesmo nome.</param>
/// <param name="work">A pasta temporária.</param>
public sealed class PendingPackage(BuiltPackage built, string destination, bool replaces, IDisposable work) : IDisposable
{
    /// <summary>Final do que estava na pasta de saída com o nome do pacote, até a instalação terminar.</summary>
    private const string OldSuffix = ".anterior" + Installer.TempSuffix;

    public BuiltPackage Built { get; } = built;

    public BuildManifest Manifest => Built.Manifest;

    public string Destination { get; } = destination;

    public bool Replaces { get; } = replaces;

    /// <summary>O nome que o usuário digitou, para o pacote aparecer com ele depois de instalado; nulo se é o dos arquivos.</summary>
    public string? Title { get; init; }

    /// <summary>
    /// Põe o pacote na pasta de saída, de onde o plano o copia, e o instala. Se algo falha, ele sai de lá, e volta o que
    /// estava no lugar dele.
    /// </summary>
    /// <param name="plan">O plano feito para este pacote, com <see cref="Destination"/>.</param>
    /// <param name="confirmation">O código do plano, dado pelo usuário.</param>
    /// <returns>Caminho do registro da instalação.</returns>
    public string Install(Installer installer, InstallPlan plan, string confirmation)
    {
        // Do último para o primeiro.
        var undo = new Stack<Action>();
        var replaced = new List<string>();
        string record;
        try
        {
            Publish(undo, replaced);
            record = installer.Execute(plan, confirmation);
        }
        catch
        {
            foreach (var step in undo) step();
            throw;
        }
        foreach (var old in replaced) TryDelete(old);
        return record;
    }

    private void Publish(Stack<Action> undo, List<string> replaced)
    {
        if (!Directory.Exists(Destination)) undo.Push(RemoveDestination);
        Directory.CreateDirectory(Destination);
        var names = Built.Files.Select(f => Path.GetFileName(f)).Append(BuildManifest.FileName).ToList();
        // Copiar é a parte demorada, e a que falha sem espaço no disco: até terminar, nada do que está lá muda.
        foreach (var name in names)
        {
            var temp = Path.Combine(Destination, name + Installer.TempSuffix);
            undo.Push(() => TryDelete(temp));
            File.Copy(Path.Combine(Built.Directory, name), temp, overwrite: true);
        }
        // Uma versão anterior pode ter tido um container, e esta só o .pak. O que não é do pacote fica onde está.
        foreach (var file in PackageWriter.FilesOf(Destination, Manifest.Package).Where(File.Exists))
        {
            var old = file + OldSuffix;
            File.Move(file, old, overwrite: true);
            undo.Push(() => File.Move(old, file, overwrite: false));
            replaced.Add(old);
        }
        foreach (var name in names)
        {
            var file = Path.Combine(Destination, name);
            File.Move(file + Installer.TempSuffix, file, overwrite: false);
            undo.Push(() => File.Delete(file));
        }
    }

    private void RemoveDestination()
    {
        try
        {
            Directory.Delete(Destination, recursive: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Outro programa pôs algo nela, ou a está usando: fica onde está.
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Um antivírus ainda pode segurar o arquivo; sobra lixo, não erro.
        }
    }

    public void Dispose() => work.Dispose();
}
