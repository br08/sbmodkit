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

/// <summary>Tudo o que uma troca de perfil faria, para mostrar antes de pedir a confirmação. Só move arquivos; nenhum é apagado.</summary>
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
    /// </summary>
    public IEnumerable<InstallStep> Moves
    {
        get
        {
            var later = Steps.Where(s => s.Source.EndsWith(Installer.TempSuffix, StringComparison.OrdinalIgnoreCase)).ToDictionary(s => s.Source, StringComparer.OrdinalIgnoreCase);
            return Steps.Where(s => !later.ContainsKey(s.Source)).Select(s => later.TryGetValue(s.Target, out var end) ? s with { Target = end.Target } : s);
        }
    }

    /// <summary>Os mods que mudam. Os outros ficam como estão.</summary>
    public required IReadOnlyList<SwitchedMod> Mods { get; init; }

    /// <summary>Os mods do perfil que não estão em <c>~mods</c> nem em <c>~mods_disabled</c>. A troca é feita sem eles.</summary>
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
