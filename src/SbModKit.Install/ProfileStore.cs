using System.Text.Json;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>Os perfis guardados, um arquivo por perfil, numa pasta do programa, fora da pasta do jogo.</summary>
public sealed class ProfileStore(string folder)
{
    private const string Extension = ".json";

    /// <summary>O que o Windows não aceita num nome de arquivo. Vale também no Linux, para o perfil servir nos dois.</summary>
    private const string Forbidden = "<>:\"/\\|?*";

    /// <summary>Estes nomes são de dispositivos: num Windows antigo, o que se grava num deles some sem erro.</summary>
    private static readonly string[] Reserved = ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })];

    /// <summary>Todos os que podem ser lidos, em ordem alfabética.</summary>
    /// <param name="unreadable">Recebe, para cada arquivo que não é um perfil, o motivo. Um deles não impede de usar os outros.</param>
    public IReadOnlyList<ModProfile> All(ICollection<string>? unreadable = null)
    {
        var profiles = new List<ModProfile>();
        foreach (var name in Names())
        {
            try
            {
                profiles.Add(Load(PathOf(name)));
            }
            catch (InstallException e)
            {
                unreadable?.Add(e.Message);
            }
        }
        return profiles;
    }

    /// <summary>O perfil com este nome, sem diferenciar maiúsculas.</summary>
    /// <exception cref="InstallException">Não há um perfil com este nome, ou o arquivo dele não pode ser lido.</exception>
    public ModProfile Get(string name) => Load(PathOf(NameOf(name)));

    /// <summary>O nome, como está guardado, do perfil que já o usa, ainda que o arquivo dele não possa ser lido; nulo se está livre.</summary>
    public string? FindName(string name) => Names().FirstOrDefault(n => n.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <param name="replace">Passa por cima de um perfil com o mesmo nome.</param>
    /// <exception cref="InstallException">O nome não serve, ou já é de outro perfil.</exception>
    public void Save(ModProfile profile, bool replace = false)
    {
        var name = Checked(profile.Name);
        // Trocar só as maiúsculas do nome é mexer no mesmo perfil; no Linux, seriam dois arquivos.
        var existing = FindName(name);
        if (existing is not null && !replace) throw new InstallException(Tr($"There's already a profile named {existing}."));
        var path = PathOf(name);
        // Por um arquivo temporário: uma gravação interrompida não estraga o perfil que já estava lá.
        var temp = path + Installer.TempSuffix;
        Directory.CreateDirectory(folder);
        File.WriteAllText(temp, JsonSerializer.Serialize(profile with { Name = name }, InstallRecord.Options));
        if (existing is not null && existing != name) File.Move(PathOf(existing), path);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Dá outro nome a um perfil. Trocar só as maiúsculas também vale.</summary>
    /// <returns>O nome como ficou.</returns>
    /// <exception cref="InstallException">Não há esse perfil, ou o nome novo não serve ou já é de outro.</exception>
    public string Rename(string name, string newName)
    {
        var existing = NameOf(name);
        var target = Checked(newName);
        if (FindName(target) is { } other && other != existing) throw new InstallException(Tr($"There's already a profile named {other}."));
        Save(Load(PathOf(existing)) with { Name = target }, replace: true);
        // Se só mudaram as maiúsculas, o Save já trocou o nome do arquivo.
        if (!existing.Equals(target, StringComparison.OrdinalIgnoreCase)) File.Delete(PathOf(existing));
        return target;
    }

    /// <summary>Apaga só o perfil; os mods ficam onde estão.</summary>
    /// <returns>O nome do perfil, como estava guardado.</returns>
    /// <exception cref="InstallException">Não há um perfil com este nome.</exception>
    public string Delete(string name)
    {
        var existing = NameOf(name);
        File.Delete(PathOf(existing));
        return existing;
    }

    private static string Checked(string given)
    {
        var name = given.Trim();
        if (name.Length == 0) throw new InstallException(Tr("Give the profile a name."));
        if (name.Length > 80) throw new InstallException(Tr("The profile name is longer than 80 characters."));
        if (name.Any(c => char.IsControl(c) || Forbidden.Contains(c)) || name.EndsWith('.')) throw new InstallException(Tr($"The profile name can't end in a period or contain {string.Join(' ', Forbidden.AsEnumerable())}"));
        if (Reserved.Contains(name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase)) throw new InstallException(Tr($"Windows reserves the name {name}. Choose another one for the profile."));
        return name;
    }

    private IEnumerable<string> Names() => Directory.Exists(folder)
        ? Directory.GetFiles(folder, "*" + Extension).Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.OrdinalIgnoreCase)
        : [];

    private string NameOf(string name) => FindName(name) ?? throw new InstallException(Names().ToList() is { Count: > 0 } names
        ? Tr($"There's no profile named \"{name.Trim()}\". The saved ones are: {string.Join(", ", names)}.")
        : Tr($"There's no profile named \"{name.Trim()}\": none has been saved yet."));

    private string PathOf(string name) => Path.Combine(folder, name + Extension);

    private static ModProfile Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ModProfile>(File.ReadAllText(path), InstallRecord.Options) is { Format: ModProfile.CurrentFormat, Mods: { } mods, EmptyFolders: not null } profile && mods.All(m => m is { Id: not null, Fingerprint: not null, Files: not null })
                // O nome é o do arquivo: copiar ou renomear um à mão também vale.
                ? profile with { Name = Path.GetFileNameWithoutExtension(path) }
                : throw new InstallException(Tr($"{path} isn't a profile that this version understands."));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new InstallException(Tr($"Couldn't read the profile {path}: {e.Message}"), e);
        }
    }
}
