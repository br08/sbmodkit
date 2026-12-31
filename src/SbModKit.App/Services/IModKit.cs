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

    /// <summary>O que se sabe das tabelas do jogo, de onde sai o nome de cada conflito.</summary>
    KnowledgeBase Knowledge { get; }

    /// <summary>Passa a gravar os pacotes em outra pasta, fora da pasta do jogo.</summary>
    Task ChangeOutputFolderAsync(string folder, CancellationToken cancellation);

    /// <summary>A pasta dos arquivos baixados, que o programa só lê; nula se não se sabe qual é.</summary>
    string? DownloadsFolder { get; }

    /// <summary>Passa a olhar os arquivos baixados de outra pasta.</summary>
    Task ChangeDownloadsFolderAsync(string folder, CancellationToken cancellation);

    /// <summary>O que há em cada arquivo baixado e como cada mod dele está na instalação.</summary>
    /// <param name="refresh">Lê de novo a pasta do jogo.</param>
    Task<DownloadReport> FindDownloadsAsync(bool refresh, CancellationToken cancellation);

    /// <summary>Um texto que muda quando os mods, os perfis, os nomes ou os pacotes mudam, também pela linha de comando.</summary>
    Task<string> MarkAsync();

    /// <summary>Como chamar os mods de que só se tem o ID, pela última leitura da instalação.</summary>
    ModNames Names => ModNames.None;

    /// <summary>Dá a um mod, ou a um pacote gerado, o nome com que ele aparece no programa. Não mexe nos arquivos dele.</summary>
    /// <param name="file">O nome dos arquivos dele, sem extensão.</param>
    /// <param name="name">Nulo para voltar ao da página do Nexus ou ao do arquivo.</param>
    Task RenameAsync(string file, string? name, CancellationToken cancellation);

    /// <summary>O que mudar o nome de um mod faria com a pasta dele. Quem executa o plano muda também o nome.</summary>
    /// <returns>Nulo se nenhuma pasta muda: basta <see cref="RenameAsync"/>.</returns>
    Task<SwitchPreview?> PlanRenameAsync(string file, string? name, CancellationToken cancellation);

    /// <summary>O que dar à pasta de cada mod o nome dele faria.</summary>
    Task<SwitchPreview> PlanFoldersAsync(CancellationToken cancellation);

    Task<Inventory> ScanAsync(bool refresh, CancellationToken cancellation);

    /// <summary>Abre um mod que não está instalado.</summary>
    Task<ModPackage> OpenAsync(string path, CancellationToken cancellation);

    Task<GroupedDiff> DiffAsync(ModPackage mod, CancellationToken cancellation);

    /// <summary>O que, entre as mudanças ligadas, não pode ficar sem as desligadas.</summary>
    IReadOnlyList<Dependent> FindDependents(IReadOnlyCollection<Change> accepted, IReadOnlyCollection<Change> rejected);

    /// <summary>
    /// Gera o pacote de uma edição e o confere, sem gravar nada na pasta de saída: ele só vai para lá ao ser instalado, com
    /// <see cref="InstallAsync(PendingPackage, InstallPlan)"/>. Quem recebe o pacote o descarta no fim.
    /// </summary>
    /// <param name="replace">Na instalação, passa por cima de outro pacote com o mesmo nome, feito de outros mods ou de outro tipo.</param>
    Task<PendingPackage> EditAsync(ModPackage mod, EditRequest request, string name, bool replace, CancellationToken cancellation);

    /// <summary>
    /// O que já está na pasta de saída com o nome de um pacote novo e não é o mesmo pacote; nulo se nada, ou se o nome
    /// não serve, o que a geração diz.
    /// </summary>
    /// <param name="inputs">Os IDs dos mods do pacote novo.</param>
    PackageClash? FindPackageClash(string name, PackageKind kind, IReadOnlyCollection<string> inputs);

    Task<ConflictReport> FindSharedAsync(CancellationToken cancellation);

    Task<MergePlan> PlanMergeAsync(MergeRequest request, CancellationToken cancellation);

    /// <summary>Refaz a comparação sem ler os mods de novo.</summary>
    /// <param name="ignoreSuspect">IDs dos mods cujas mudanças suspeitas devem ser deixadas de lado.</param>
    /// <param name="keepBrokenJson">Copia as células malformadas como estão nos mods, em vez de consertá-las.</param>
    Task<MergePlan> ReplanMergeAsync(MergePlan plan, IReadOnlyCollection<string> ignoreSuspect, bool keepBrokenJson, CancellationToken cancellation);

    /// <summary>
    /// Gera o pacote de um merge e o confere, sem gravar nada na pasta de saída: ele só vai para lá ao ser instalado, com
    /// <see cref="InstallAsync(PendingPackage, InstallPlan)"/>. Quem recebe o pacote o descarta no fim.
    /// </summary>
    /// <param name="replace">Na instalação, passa por cima de outro pacote com o mesmo nome, feito de outros mods ou de outro tipo.</param>
    Task<(FinishedMerge Merge, PendingPackage Package)> MergeAsync(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, string name, bool replace, CancellationToken cancellation);

    Task<IReadOnlyList<GeneratedPackage>> FindPackagesAsync(CancellationToken cancellation);

    Task<RebasePlan> PlanRebaseAsync(string package, CancellationToken cancellation);

    /// <summary>Gera o pacote de uma edição já planejada, como <see cref="EditAsync"/>.</summary>
    /// <inheritdoc cref="EditAsync"/>
    Task<PendingPackage> BuildEditAsync(EditPlan plan, string name, bool replace, CancellationToken cancellation);

    /// <param name="method">Como os mods que saem deixam de valer.</param>
    /// <param name="backupFolder">Pasta para onde vai a versão do pacote que já está instalada; nula para não guardá-la.</param>
    Task<InstallPreview> PlanInstallAsync(string package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation);

    /// <summary>Planeja a instalação de um pacote que ainda não está na pasta de saída.</summary>
    /// <inheritdoc cref="PlanInstallAsync(string, IReadOnlyList{ModPackage}, DisableMethod, string?, CancellationToken)"/>
    Task<InstallPreview> PlanInstallAsync(PendingPackage package, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, string? backupFolder, CancellationToken cancellation);

    /// <summary>Planeja a instalação de mods de um arquivo baixado, como estão. Não toca no jogo.</summary>
    /// <param name="mods">Os IDs dos mods, dentro do arquivo.</param>
    /// <param name="alsoDisable">Mods instalados que devem ser desligados.</param>
    /// <param name="method">Como eles deixam de valer.</param>
    Task<DownloadPreview> PlanDownloadAsync(string archive, IReadOnlyCollection<string> mods, IReadOnlyList<ModPackage> alsoDisable, DisableMethod method, CancellationToken cancellation);

    Task<IReadOnlyList<(string Path, InstallRecord Record)>> FindInstallationsAsync(CancellationToken cancellation);

    /// <summary>O que desfazer cada uma destas instalações faria com cada mod, na mesma ordem. Só lê.</summary>
    Task<IReadOnlyList<UndoOutlook>> ForeseeUndoAsync(IReadOnlyList<InstallRecord> records, CancellationToken cancellation);

    /// <param name="deletePackage">Tira o pacote também da pasta de saída.</param>
    /// <param name="backupFolder">Guarda nesta pasta uma cópia da versão instalada antes de apagá-la; nula para não guardar.</param>
    Task<InstallPlan> PlanRollbackAsync(string record, bool deletePackage, string? backupFolder, CancellationToken cancellation);

    /// <summary>Executa um plano que o usuário viu e confirmou. Escreve na pasta do jogo.</summary>
    Task InstallAsync(InstallPlan confirmed);

    /// <summary>
    /// Executa um plano que o usuário viu e confirmou, de um pacote que ainda não está na pasta de saída. Escreve nela e na
    /// pasta do jogo; se falha, as duas voltam ao que eram.
    /// </summary>
    Task InstallAsync(PendingPackage package, InstallPlan confirmed);

    /// <summary>
    /// Desfaz uma instalação, depois de o usuário ver o plano e confirmar. Escreve na pasta do jogo e, se o plano apaga
    /// o pacote, na pasta de saída.
    /// </summary>
    Task<RollbackResult> RollbackAsync(string record, InstallPlan confirmed);

    /// <summary>Os perfis guardados, o que trocar para cada um faria e a última troca.</summary>
    /// <param name="refresh">Lê de novo a pasta do jogo.</param>
    Task<ProfileOverview> FindProfilesAsync(bool refresh, CancellationToken cancellation);

    /// <summary>O nome, como está guardado, do perfil que já usa este nome; nulo se ele está livre.</summary>
    string? FindProfileName(string name);

    /// <summary>Guarda os mods ligados agora.</summary>
    /// <param name="replace">Passa por cima de um perfil com o mesmo nome.</param>
    Task<ModProfile> SaveProfileAsync(string name, bool replace, CancellationToken cancellation);

    Task RenameProfileAsync(string name, string newName, CancellationToken cancellation);

    /// <summary>Apaga só o perfil; os mods ficam onde estão.</summary>
    Task DeleteProfileAsync(string name, CancellationToken cancellation);

    /// <summary>O que trocar para um perfil faria.</summary>
    /// <param name="searchDownloads">Procura na pasta de downloads os mods do perfil que faltam no jogo e põe os achados na troca.</param>
    Task<SwitchPreview> PlanSwitchAsync(string profile, bool searchDownloads, CancellationToken cancellation);

    /// <summary>O que ligar ou desligar um mod faria, com os avisos.</summary>
    Task<SwitchPreview> PlanToggleAsync(ModPackage mod, bool isOn, CancellationToken cancellation);

    /// <summary>O que desfazer a junção de um pacote faria, com os avisos: ele é desligado, e os mods de que foi feito são ligados.</summary>
    Task<SwitchPreview> PlanUnmergeAsync(ModPackage package, CancellationToken cancellation);

    /// <summary>O que apagar um mod do jogo faria, com os avisos.</summary>
    /// <param name="backupFolder">Guarda nesta pasta uma cópia do mod antes de apagá-lo; nula para não guardar.</param>
    Task<DeletePreview> PlanDeleteAsync(ModPackage mod, string? backupFolder, CancellationToken cancellation);

    /// <summary>Apaga um mod, depois de o usuário ver o plano e confirmar. Escreve na pasta do jogo e não pode ser desfeito.</summary>
    /// <returns>Os arquivos que o sistema não deixou apagar, já com um nome que o jogo não lê.</returns>
    Task<IReadOnlyList<string>> DeleteAsync(DeletePlan confirmed);

    /// <summary>O que desfazer a última mudança dos mods ligados faria: uma troca de perfil, ou um mod ligado ou desligado.</summary>
    Task<SwitchPreview> PlanSwitchBackAsync(CancellationToken cancellation);

    /// <summary>Executa uma mudança dos mods ligados, ou o desfazer de uma, que o usuário viu e confirmou. Escreve na pasta do jogo.</summary>
    Task SwitchAsync(SwitchPreview confirmed);
}
