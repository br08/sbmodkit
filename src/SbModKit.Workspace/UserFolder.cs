using System.Diagnostics;
using System.Text;
using SbModKit.Core;

namespace SbModKit.Workspace;

/// <summary>
/// A pasta da conta com as configurações, os registros, os perfis e os nomes dados aos mods. No WSL é a do Windows, a mesma
/// da janela do programa: o que se faz num lado aparece no outro, e um sempre sabe para onde o outro levou cada arquivo.
/// </summary>
internal static class UserFolder
{
    private static readonly Lazy<string> Found = new(() => Path.Combine(
        HostPath.IsWsl ? FindInWindows() : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "SbModKit"));

    /// <exception cref="WorkspaceException">No WSL, o Windows não respondeu. Usar outra pasta separaria os registros.</exception>
    public static string Location => Found.Value;

    private static string FindInWindows()
    {
        var said = "";
        try
        {
            // Com /u, o nome da conta vem em UTF-16, com os acentos certos. A pasta atual do Linux só faria o cmd reclamar.
            using var cmd = Process.Start(new ProcessStartInfo("cmd.exe", "/d /u /c echo %APPDATA%")
            {
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.Unicode, WorkingDirectory = Directory.Exists("/mnt/c") ? "/mnt/c" : "",
            })!;
            said = cmd.StandardOutput.ReadToEnd().Trim();
            cmd.WaitForExit();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            said = e.Message;
        }
        var folder = HostPath.FromUser(said);
        return folder != said && Directory.Exists(folder)
            ? folder
            : throw new WorkspaceException(Tr($"Couldn't ask Windows where the %APPDATA% folder is, which has the records, the profiles and the settings: {(said.Length == 0 ? Tr("cmd.exe didn't answer") : said)}. Check whether WSL can open Windows programs."));
    }
}
