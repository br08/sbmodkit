using System.Security.Cryptography;
using System.Text;

namespace SbModKit.Install;

/// <summary>O que uma troca de perfil faz com um mod.</summary>
public enum SwitchChange
{
    /// <summary>Deixa de valer.</summary>
    Leaves,
    /// <summary>Passa a valer.</summary>
    Enters,
    /// <summary>
    /// Continua ligado, ou desativado dentro de <c>~mods</c>, mas em outra pasta ou com outro nome: os que tinha quando o
    /// perfil foi guardado.
    /// </summary>
    Moves,
}

public sealed record SwitchedMod(string Mod, SwitchChange Change);

/// <summary>Um mod que uma troca copiou de um arquivo baixado, porque faltava no jogo.</summary>
/// <param name="Mod">O ID dele no perfil.</param>
/// <param name="Archive">O arquivo baixado, que o programa só lê.</param>
/// <param name="ArchiveSha256">O hash dele quando a troca foi planejada. Ao desfazer, diz se ele ainda guarda o mod.</param>
public sealed record SwitchedDownload(string Mod, string Archive, string ArchiveSha256);

/// <summary>Um mod de um arquivo baixado, já extraído e conferido, para pôr no lugar de um que falta num perfil.</summary>
/// <param name="Source">De onde ele vem; o ID é o do mod no perfil.</param>
/// <param name="Title">O nome com que ele aparece no programa.</param>
/// <param name="Files">Onde está cada arquivo dele, fora da pasta do jogo, e o hash.</param>
/// <param name="IsOtherVersion">Ele tem o nome do que o perfil guardou, e outro conteúdo.</param>
public sealed record DownloadedMod(SwitchedDownload Source, string Title, IReadOnlyDictionary<string, string> Files, bool IsOtherVersion = false);

/// <summary>
/// Tudo o que uma troca de perfil faria, para mostrar antes de pedir a confirmação. Só move arquivos, e nenhum é apagado; a
/// exceção são os mods que faltavam e que o usuário mandou buscar nos downloads (<see cref="Downloads"/>).
/// </summary>
public sealed record SwitchPlan
{
    /// <summary>
    /// O perfil que passa a valer. Ao desfazer uma troca, o perfil dela, que deixa de valer. Vazio se o usuário só ligou ou
    /// desligou mods, ou se só mudam as pastas deles.
    /// </summary>
    public required string Profile { get; init; }

    /// <summary>Na ordem em que seriam feitas. Vazio se <c>~mods</c> já está como o perfil pede.</summary>
    public required IReadOnlyList<InstallStep> Steps { get; init; }

    /// <summary>
    /// De onde para onde vai cada arquivo, no fim das contas: um que espera a vez com um nome temporário aparece uma vez só.
    /// Os que vêm de um download não entram: veja <see cref="Copies"/>.
    /// </summary>
    public IEnumerable<InstallStep> Moves
    {
        get
        {
            var later = Steps.Where(s => s.Source.EndsWith(Installer.TempSuffix, StringComparison.OrdinalIgnoreCase)).ToDictionary(s => s.Source, StringComparer.OrdinalIgnoreCase);
            return Steps.Where(s => s.Kind == StepKind.Move && !later.ContainsKey(s.Source)).Select(s => later.TryGetValue(s.Target, out var end) ? s with { Target = end.Target } : s);
        }
    }

    /// <summary>
    /// O lugar no jogo de cada arquivo que vem de um download e o arquivo baixado que o traz. Ao desfazer, são os que saem do
    /// jogo e continuam só no arquivo baixado.
    /// </summary>
    public IEnumerable<(string Mod, string File, string Archive)> Copies =>
        from step in Steps
        where step.Kind != StepKind.Move
        select (step.Mod, step.Kind == StepKind.Copy ? step.Target : step.Source, Downloads.First(d => d.Mod == step.Mod).Archive);

    /// <summary>
    /// Os mods que faltavam no jogo e que a troca copia de arquivos baixados. Ao desfazer, os que ela copiou, que saem do
    /// jogo: desfazer não é desativar, e o arquivo baixado continua com eles.
    /// </summary>
    public IReadOnlyList<SwitchedDownload> Downloads { get; init; } = [];

    /// <summary>Os mods que mudam. Os outros ficam como estão.</summary>
    public required IReadOnlyList<SwitchedMod> Mods { get; init; }

    /// <summary>
    /// Os mods do perfil que não estão em <c>~mods</c> nem em <c>~mods_disabled</c>, nem vêm de um download. A troca é feita
    /// sem eles.
    /// </summary>
    public IReadOnlyList<string> Missing { get; init; } = [];

    /// <summary>
    /// Os mods do perfil que só existem com outro conteúdo, porque foram atualizados ou trocados depois que ele foi
    /// guardado. Vale o de agora.
    /// </summary>
    public IReadOnlyList<string> Changed { get; init; } = [];

    /// <summary>As pastas que a troca deixa vazias, em <c>~mods</c> e <c>~mods_disabled</c>, e que saem no fim.</summary>
    public IReadOnlyList<string> EmptyFolders { get; init; } = [];

    /// <summary>Liga e desliga mods avulsos, sem um perfil.</summary>
    public bool IsToggle => Profile.Length == 0 && !IsFolders;

    /// <summary>Só muda o nome das pastas dos mods, que passa a ser o deles. Os ligados continuam ligados.</summary>
    public bool IsFolders { get; init; }

    /// <summary>A mudança de nome que pede a da pasta; nula se o plano é de outro tipo ou de todas as pastas.</summary>
    public NameChange? Rename { get; init; }

    /// <summary>O plano desfaz uma troca.</summary>
    public bool IsUndo { get; init; }

    public int Count(SwitchChange change) => Mods.Count(m => m.Change == change);

    /// <summary><c>~mods</c> está exatamente como o perfil foi guardado.</summary>
    public bool IsCurrent => Steps.Count == 0 && Missing.Count == 0 && Changed.Count == 0;

    /// <summary>Código que confirma exatamente este plano, como o <see cref="InstallPlan.Code"/>.</summary>
    public string Code => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"troca\n{Profile}\n{IsUndo}\n{(Rename is null ? "" : $"{Rename.File}|{Rename.To}\n")}{string.Join('\n', Steps.Select(s => $"{s.Source}|{s.Target}").Concat(Missing.Select(m => "falta|" + m)).Concat(Changed.Select(m => "mudou|" + m)))}")).AsSpan(0, 4));
}
