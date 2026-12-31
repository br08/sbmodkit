using SbModKit.Install;
using SbModKit.Workspace;

namespace SbModKit.App.Services;

/// <summary>O que as telas precisam do sistema: abrir o jogo, escolher arquivos, guardar a configuração e os erros.</summary>
public interface IPlatform
{
    /// <summary>Os idiomas que há e o que o usuário escolheu, que fica guardado.</summary>
    LanguageSetting Languages { get; }

    /// <param name="folder">Pasta do jogo; nula para detectar.</param>
    /// <param name="progress">Recebe um texto antes de cada etapa demorada, agora e nas operações seguintes.</param>
    Task<IModKit> OpenGameAsync(string? folder, IProgress<string> progress, CancellationToken cancellation);

    /// <summary>Verdadeiro se o jogo está aberto agora.</summary>
    Task<bool> IsGameRunningAsync();

    /// <summary>Abre o arquivo que inicia o jogo, sem esperar que ele abra.</summary>
    Task StartGameAsync(string file);

    /// <summary>O arquivo que o usuário escolheu para iniciar o jogo, que fica guardado; nulo para o da pasta do jogo.</summary>
    string? Launcher { get; set; }

    /// <param name="folder">Onde a caixa abre.</param>
    /// <returns>Nulo se o usuário desistiu.</returns>
    Task<string?> PickLauncherAsync(string folder);

    void SaveGameFolder(string folder);

    /// <summary>Guarda a pasta dos pacotes gerados, para as próximas vezes.</summary>
    void SaveOutputFolder(string folder);

    /// <summary>Guarda a pasta dos arquivos baixados, para as próximas vezes.</summary>
    void SaveDownloadsFolder(string folder);

    /// <summary>Como desativar os mods que saem numa instalação: a última escolha, que fica guardada.</summary>
    DisableMethod DisableMethod { get; set; }

    /// <returns>Nulo se o usuário desistiu.</returns>
    Task<string?> PickFolderAsync(string title);

    /// <summary>Um mod baixado: o zip, 7z ou rar, ou um dos arquivos dele.</summary>
    /// <returns>Nulo se o usuário desistiu.</returns>
    Task<string?> PickModAsync();

    Task ShowFolderAsync(string folder);

    /// <summary>Guarda os detalhes de um erro que o usuário não tem como resolver.</summary>
    /// <returns>Caminho do arquivo em que ficaram.</returns>
    string Log(Exception error);
}
