using SbModKit.Core.Domain;
using SbModKit.Merge;
using SbModKit.Workspace;

namespace SbModKit.App.Services;

/// <summary>O que uma tela pode pedir à janela.</summary>
public interface IShell
{
    /// <summary>Executa algo demorado com a janela ocupada. Um erro vira mensagem.</summary>
    /// <param name="canCancel">Mostra um botão para cancelar.</param>
    /// <returns>Verdadeiro se terminou sem erro.</returns>
    Task<bool> RunAsync(string text, Func<CancellationToken, Task> action, bool canCancel = true);

    void Tell(string text);

    /// <summary>Mostra um erro que não deveria acontecer e guarda os detalhes dele.</summary>
    void Fail(Exception error);

    Task ShowFolderAsync(string folder);

    /// <summary>Mods que o usuário abriu de um arquivo baixado ou de uma pasta, sem estarem instalados.</summary>
    IReadOnlyList<ModPackage> LooseMods { get; }

    /// <summary>Pede um arquivo ao usuário e o acrescenta a <see cref="LooseMods"/>.</summary>
    /// <returns>Nulo se ele desistiu ou se o arquivo não é um mod.</returns>
    Task<ModPackage?> OpenModAsync();

    /// <summary>Tira de <see cref="LooseMods"/> um mod aberto de um arquivo. O arquivo dele continua onde está.</summary>
    Task CloseModAsync(ModPackage mod);

    /// <summary>Tira de <see cref="LooseMods"/> os que já estão no jogo com o mesmo conteúdo: na lista, vale o instalado.</summary>
    /// <param name="mods">Todos os mods da instalação.</param>
    void ForgetInstalled(IReadOnlyList<ModPackage> mods);

    /// <summary>Abre a tela de mods neste mod, com o que ele muda. Um de um download entra em <see cref="LooseMods"/>.</summary>
    Task ShowModAsync(ModPackage mod);

    /// <summary>
    /// Muda o nome com que um mod, ou um pacote gerado, aparece em todas as telas. Se a pasta dele muda junto, mostra o
    /// plano, e os dois só mudam se o usuário confirmar.
    /// </summary>
    /// <param name="file">O nome dos arquivos dele, sem extensão.</param>
    /// <param name="name">Nulo para voltar ao da página do Nexus ou ao do arquivo.</param>
    /// <returns>Verdadeiro se já mudou; falso se falhou ou se espera a confirmação.</returns>
    Task<bool> RenameAsync(string file, string? name);

    /// <summary>Mostra o que dar à pasta de cada mod o nome dele faria e, se o usuário confirmar, faz.</summary>
    Task NameFoldersAsync();

    /// <summary>Mostra o plano de instalação de um pacote e, se o usuário confirmar, o executa.</summary>
    /// <param name="notes">O que o usuário deve saber sobre o pacote antes de instalar.</param>
    Task InstallAsync(string packageDirectory, IReadOnlyList<string>? notes = null);

    /// <summary>
    /// O mesmo, com um pacote que ainda não está na pasta de saída. Ele só vai para lá se o usuário confirmar; se desistir,
    /// ou se o plano não puder ser feito, é descartado.
    /// </summary>
    /// <inheritdoc cref="InstallAsync(string, IReadOnlyList{string}?)"/>
    Task InstallAsync(PendingPackage package, IReadOnlyList<string>? notes = null);

    /// <summary>Mostra o plano de instalação de mods de um arquivo baixado e, se o usuário confirmar, o executa.</summary>
    /// <param name="mods">Os IDs dos mods, dentro do arquivo.</param>
    Task InstallDownloadAsync(string archive, IReadOnlyCollection<string> mods);

    /// <summary>Mostra o que desfazer uma instalação faria e, se o usuário confirmar, a desfaz.</summary>
    Task RollbackAsync(string record);

    /// <summary>
    /// Mostra o que trocar para um perfil faria e, se o usuário confirmar, troca. Se faltam mods dele no jogo, pergunta antes
    /// se é para procurá-los na pasta de downloads.
    /// </summary>
    Task SwitchProfileAsync(string name);

    /// <summary>
    /// Liga ou desliga um mod. Se isso muda algo em outros mods, mostra antes o que faria, e só muda se o usuário confirmar.
    /// </summary>
    /// <param name="givenUp">O que fazer se nada mudou: o plano foi recusado, o jogo está aberto, a mudança falhou ou o usuário desistiu na confirmação.</param>
    Task ToggleModAsync(ModPackage mod, bool isOn, Action? givenUp = null);

    /// <summary>Mostra o que desfazer a junção de um pacote faria e, se o usuário confirmar, o desliga e liga os mods de que ele foi feito.</summary>
    Task UndoMergeAsync(ModPackage package);

    /// <summary>Mostra o que apagar um mod do jogo faria e, se o usuário confirmar, o apaga. Não pode ser desfeito.</summary>
    Task DeleteModAsync(ModPackage mod);

    /// <summary>Mostra o que desfazer a última mudança dos mods ligados faria e, se o usuário confirmar, a desfaz.</summary>
    Task UndoSwitchAsync();

    /// <summary>Abre a tela de merge com estes mods já escolhidos e os compara.</summary>
    Task MergeAsync(IReadOnlyList<ModPackage> mods);

    /// <summary>Abre a tela de merge já na revisão, com decisões tomadas antes.</summary>
    void ReviewMerge(MergePlan plan, IReadOnlyDictionary<string, Choice> choices, string name);

    /// <summary>Pede ao usuário outra pasta para os pacotes gerados e passa a usá-la.</summary>
    Task ChangeOutputFolderAsync();

    /// <summary>Pede ao usuário a pasta dos arquivos baixados e passa a olhá-la.</summary>
    Task ChangeDownloadsFolderAsync();

    /// <summary>Os arquivos da pasta de saída ou da pasta do jogo mudaram.</summary>
    void Refresh();

    /// <summary>Um perfil foi guardado, mudou de nome ou foi apagado. A tela deles e o topo da janela são lidos de novo quando for a hora.</summary>
    void ProfilesChanged();

    /// <summary>Uma tela acabou de ser lida. O topo da janela, que fala dos mods e dos perfis, é lido também, se algo mudou desde a última vez.</summary>
    /// <param name="isRead">Falso se a leitura falhou ou foi cancelada.</param>
    /// <param name="isAgain">A pasta do jogo foi lida de novo, e pode estar diferente.</param>
    /// <param name="profiles">Os perfis, se a tela já os leu.</param>
    Task PageReadAsync(bool isRead, bool isAgain, ProfileOverview? profiles);
}
