using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SbModKit.Core;
using SbModKit.Install;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.App.Services;

/// <param name="window">A janela dona das caixas de escolher arquivo.</param>
/// <param name="languages">O que foi lido ao abrir, antes de a janela existir.</param>
internal sealed class DesktopPlatform(Func<TopLevel> window, LanguageSetting languages) : IPlatform
{
    private static string LogPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "SbModKit", "erros.log");

    public LanguageSetting Languages => languages;

    public Task<IModKit> OpenGameAsync(string? folder, IProgress<string> progress, CancellationToken cancellation) => Task.Run<IModKit>(
        async () =>
        {
            var output = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SBModKit");
            return new WorkspaceModKit(await SbWorkspace.OpenAsync(new WorkspaceOptions { Game = folder, DefaultOutput = output }, progress.Report, cancellation));
        },
        cancellation);

    public Task<bool> IsGameRunningAsync() => Task.Run(() => GameProcess.IsRunningAsync(GameLayout.ExecutableName));

    public Task StartGameAsync(string file) => Task.Run(() => GameProcess.Start(file));

    public string? Launcher
    {
        get => WorkspaceOptions.SavedLauncher;
        set => WorkspaceOptions.SaveLauncher(value);
    }

    public async Task<string?> PickLauncherAsync(string folder)
    {
        var storage = window().StorageProvider;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Tr("Choose the file that starts the game"),
            SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(folder),
            FileTypeFilter = [new FilePickerFileType(Tr("Programs (.exe, .bat, .cmd)")) { Patterns = ["*.exe", "*.bat", "*.cmd"] }],
        });
        return picked.Count == 0 ? null : picked[0].TryGetLocalPath();
    }

    public void SaveGameFolder(string folder) => WorkspaceOptions.SaveGame(folder);

    public void SaveOutputFolder(string folder) => WorkspaceOptions.SaveOutput(folder);

    public void SaveDownloadsFolder(string folder) => WorkspaceOptions.SaveDownloads(folder);

    public DisableMethod DisableMethod
    {
        get => WorkspaceOptions.SavedDisableMethod;
        set => WorkspaceOptions.SaveDisableMethod(value);
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var picked = await window().StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return picked.Count == 0 ? null : picked[0].TryGetLocalPath();
    }

    public async Task<string?> PickModAsync()
    {
        var picked = await window().StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Tr("Choose a mod"),
            FileTypeFilter = [new FilePickerFileType("Mods (.zip, .7z, .rar, .utoc, .pak)") { Patterns = ["*.zip", "*.7z", "*.rar", "*.utoc", "*.pak"] }],
        });
        return picked.Count == 0 ? null : picked[0].TryGetLocalPath();
    }

    public Task ShowFolderAsync(string folder) => window().Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));

    public string Log(Exception error)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        File.AppendAllText(LogPath, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}\n{error}\n\n");
        return LogPath;
    }
}
