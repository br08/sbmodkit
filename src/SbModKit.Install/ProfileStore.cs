using System.Text.Json;
using SbModKit.Core.Domain;

namespace SbModKit.Install;

/// <summary>Os perfis guardados, um arquivo por perfil, numa pasta do programa, fora da pasta do jogo.</summary>
public sealed class ProfileStore(string folder)
{
    private const string Extension = ".json";

    /// <summary>O que o Windows não aceita num nome de arquivo. Vale também no Linux, para o perfil servir nos dois.</summary>
    private const string Forbidden = "<>:\"/\\|?*";

    /// <summary>Todos, em ordem alfabética.</summary>
    /// <exception cref="InstallException">Um dos arquivos não é um perfil.</exception>
    public IReadOnlyList<ModProfile> All() => Directory.Exists(folder)
        ? [.. Directory.GetFiles(folder, "*" + Extension).Select(Load).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)]
        : [];

    /// <summary>O perfil com este nome, sem diferenciar maiúsculas; nulo se não há.</summary>
    public ModProfile? Find(string name) => All().FirstOrDefault(p => p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <param name="replace">Passa por cima de um perfil com o mesmo nome.</param>
    /// <exception cref="InstallException">O nome não serve, ou já é de outro perfil.</exception>
    public void Save(ModProfile profile, bool replace = false)
    {
        var name = profile.Name.Trim();
        if (name.Length == 0) throw new InstallException("Dê um nome ao perfil.");
        if (name.Length > 80) throw new InstallException("O nome do perfil tem mais de 80 caracteres.");
        if (name.Any(c => char.IsControl(c) || Forbidden.Contains(c)) || name.EndsWith('.')) throw new InstallException($"O nome do perfil não pode terminar em ponto nem ter {string.Join(' ', Forbidden.AsEnumerable())}");
        // Trocar só as maiúsculas do nome é mexer no mesmo perfil; no Linux, seriam dois arquivos.
        var existing = Find(name);
        if (existing is not null && !replace) throw new InstallException($"Já existe um perfil chamado {existing.Name}.");
        var path = PathOf(name);
        // Por um arquivo temporário: uma gravação interrompida não estraga o perfil que já estava lá.
        var temp = path + Installer.TempSuffix;
        Directory.CreateDirectory(folder);
        File.WriteAllText(temp, JsonSerializer.Serialize(profile with { Name = name }, InstallRecord.Options));
        File.Move(temp, path, overwrite: true);
        if (existing is not null && PathOf(existing.Name) != path) File.Delete(PathOf(existing.Name));
    }

    private string PathOf(string name) => Path.Combine(folder, name + Extension);

    private static ModProfile Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ModProfile>(File.ReadAllText(path), InstallRecord.Options) is { Format: ModProfile.CurrentFormat } profile
                ? profile
                : throw new InstallException($"{path} não é um perfil que esta versão entenda.");
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            throw new InstallException($"Não consegui ler o perfil {path}: {e.Message}", e);
        }
    }
}
