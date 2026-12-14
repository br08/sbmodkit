using System.CommandLine;
using SbModKit.Toolchain;
using SbModKit.Workspace;
using Spectre.Console;

namespace SbModKit.Cli;

/// <summary>Opções globais, abertura do workspace e tratamento de erros comuns a todos os comandos.</summary>
internal static class CliContext
{
    /// <summary>Códigos de saída: 0 = ok, 1 = erro, 2 = falta uma decisão do usuário.</summary>
    public const int Ok = 0;
    public const int Error = 1;
    public const int NeedsDecision = 2;

    private static readonly Option<string?> Game = new("--game")
    {
        Description = "Pasta do jogo (também SBMODKIT_GAME). Sem isto, é detectada.", Recursive = true, HelpName = "pasta",
    };

    private static readonly Option<string?> Tools = new("--tools")
    {
        Description = "Pasta com as ferramentas e versions.json (também SBMODKIT_TOOLS).", Recursive = true, HelpName = "pasta",
    };

    private static readonly Option<string?> Cache = new("--cache")
    {
        Description = "Pasta do cache local (também SBMODKIT_CACHE).", Recursive = true, HelpName = "pasta",
    };

    private static readonly Option<string?> Output = new("--out-dir")
    {
        Description = "Pasta dos pacotes gerados (também SBMODKIT_OUT). Padrão: ./out", Recursive = true, HelpName = "pasta",
    };

    public static void AddGlobalOptions(RootCommand root)
    {
        foreach (var option in (Option[])[Game, Tools, Cache, Output]) root.Options.Add(option);
    }

    /// <summary>Executa a ação com o workspace aberto e traduz erros esperados em mensagem curta.</summary>
    public static void SetWorkspaceAction(this Command command, Func<SbWorkspace, ParseResult, CancellationToken, Task<int>> action)
    {
        command.SetAction(async (parse, cancellation) =>
        {
            try
            {
                var workspace = SbWorkspace.Open(new WorkspaceOptions
                {
                    Game = parse.GetValue(Game),
                    Tools = parse.GetValue(Tools),
                    Cache = parse.GetValue(Cache),
                    Output = parse.GetValue(Output),
                });
                return await action(workspace, parse, cancellation);
            }
            catch (Exception e) when (e is WorkspaceException or ToolchainException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                AnsiConsole.MarkupLineInterpolated($"[red]Erro:[/] {e.Message}");
                return Error;
            }
        });
    }
}
