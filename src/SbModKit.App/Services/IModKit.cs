using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Knowledge;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.Services;

/// <summary>
/// As operações de que as telas precisam. Fica entre elas e o <see cref="SbWorkspace"/> para que possam ser
/// testadas sem o jogo. As assíncronas nunca ocupam a thread da interface.
/// </summary>
public interface IModKit
{
    string GameFolder { get; }

    /// <summary>Data de compilação do jogo instalado.</summary>
    DateTimeOffset GameDate { get; }

    string OutputFolder { get; }

    /// <summary>Passa a gravar os pacotes em outra pasta, fora da pasta do jogo.</summary>
    Task ChangeOutputFolderAsync(string folder, CancellationToken cancellation);

    Task<Inventory> ScanAsync(bool refresh, CancellationToken cancellation);

    /// <summary>Abre um mod que não está instalado.</summary>
    Task<ModPackage> OpenAsync(string path, CancellationToken cancellation);

    Task<GroupedDiff> DiffAsync(ModPackage mod, CancellationToken cancellation);

    /// <summary>O que, entre as mudanças ligadas, não pode ficar sem as desligadas.</summary>
    IReadOnlyList<Dependent> FindDependents(IReadOnlyCollection<Change> accepted, IReadOnlyCollection<Change> rejected);

    Task<BuiltPackage> EditAsync(ModPackage mod, EditRequest request, string name, CancellationToken cancellation);

    Task<ConflictReport> FindSharedAsync(CancellationToken cancellation);

    Task<MergePlan> PlanMergeAsync(MergeRequest request, CancellationToken cancellation);

    /// <summary>Refaz a comparação sem ler os mods de novo.</summary>
    /// <param name="ignoreSuspect">IDs dos mods cujas mudanças suspeitas devem ser deixadas de lado.</param>
    Task<MergePlan> ReplanMergeAsync(MergePlan plan, IReadOnlyCollection<string> ignoreSuspect, CancellationToken cancellation);

    Task<(FinishedMerge Merge, BuiltPackage Package)> MergeAsync(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, string name, CancellationToken cancellation);

    Task<IReadOnlyList<GeneratedPackage>> FindPackagesAsync(CancellationToken cancellation);

    Task<RebasePlan> PlanRebaseAsync(string package, CancellationToken cancellation);

    Task<BuiltPackage> BuildEditAsync(EditPlan plan, string name, CancellationToken cancellation);

    /// <param name="method">Como os mods que saem deixam de valer.</param>
    /// <param name="backupFolder">Pasta para onde vai a versão do pacote que já está instalada; nula para não guardá-la.</param>
    Task<InstallPreview> PlanInstallAsync(string package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation);

    Task<IReadOnlyList<(string Path, InstallRecord Record)>> FindInstallationsAsync(CancellationToken cancellation);

    /// <param name="deletePackage">Tira o pacote também da pasta de saída.</param>
    /// <param name="backupFolder">Guarda nesta pasta uma cópia da versão instalada antes de apagá-la; nula para não guardar.</param>
    Task<InstallPlan> PlanRollbackAsync(string record, bool deletePackage, string? backupFolder, CancellationToken cancellation);

    /// <summary>Executa um plano que o usuário viu e confirmou. Escreve na pasta do jogo.</summary>
    Task InstallAsync(InstallPlan confirmed);

    /// <summary>
    /// Desfaz uma instalação, depois de o usuário ver o plano e confirmar. Escreve na pasta do jogo e, se o plano apaga
    /// o pacote, na pasta de saída.
    /// </summary>
    Task<RollbackResult> RollbackAsync(string record, InstallPlan confirmed);
}
