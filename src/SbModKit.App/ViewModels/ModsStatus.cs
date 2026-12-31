using SbModKit.Workspace;

namespace SbModKit.App.ViewModels;

/// <summary>O que o topo da janela diz: quantos mods em pak estão ligados, de quantos, e de que perfil é o conjunto.</summary>
public sealed class ModsStatus(ProfileOverview view)
{
    public int On => view.ModsOn;

    /// <summary>O que vem depois do número de ligados, que fica em letras grandes.</summary>
    public string OfTotal => Plural(On, "of {1} on##mods", "of {1} on##mods", view.ModsTotal);

    /// <summary>O tamanho da barrinha. Sem nenhum mod, ela fica vazia, e não cheia.</summary>
    public int BarLength => Math.Max(1, view.ModsTotal);

    /// <summary>O nome do perfil, ou que o conjunto não está em nenhum; nulo se algo parou no meio e não dá para comparar.</summary>
    public string? Profile => view switch
    {
        { Interruption: not null } => null,
        { InUse: { IsCurrent: true } saved } => saved.Profile.Name,
        { InUse: { } almost } => Tr($"{almost.Profile.Name}, with differences"),
        _ => Tr("set not saved"),
    };

    /// <summary>Tudo por extenso, para a dica e o leitor de tela.</summary>
    public string Tip => (view switch
    {
        { Interruption: not null } => Plural(On, "{0} of {1} pak mods on.", "{0} of {1} pak mods on.", view.ModsTotal),
        { InUse: { IsCurrent: true } saved } => Plural(On, "{0} of {1} pak mods on, as in the profile {2}.", "{0} of {1} pak mods on, as in the profile {2}.", view.ModsTotal, saved.Profile.Name),
        { InUse: { } almost } => Plural(On, "{0} of {1} pak mods on, as in the profile {2}, with differences.", "{0} of {1} pak mods on, as in the profile {2}, with differences.", view.ModsTotal, almost.Profile.Name),
        _ => Plural(On, "{0} of {1} pak mods on. This set isn't saved in any profile.", "{0} of {1} pak mods on. This set isn't saved in any profile.", view.ModsTotal),
    }) + " " + Tr("Click to see the profiles.");
}
