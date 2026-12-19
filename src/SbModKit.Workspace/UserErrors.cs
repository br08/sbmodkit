using SbModKit.Edit;
using SbModKit.Install;
using SbModKit.Knowledge;
using SbModKit.Scanner;
using SbModKit.Toolchain;

namespace SbModKit.Workspace;

public static class UserErrors
{
    /// <summary>
    /// Verdadeiro se a mensagem do erro foi escrita para o usuário, ou se ela diz o bastante para ser mostrada
    /// no lugar de derrubar o programa.
    /// </summary>
    public static bool IsForUser(this Exception error) => error is WorkspaceException or ModArchiveException or ToolchainException or KnowledgeException or EditException or PackageCheckException or InstallException
        or InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException;
}
