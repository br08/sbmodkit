using System.CommandLine;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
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

    private static readonly Option<string?> Downloads = new("--downloads")
    {
        Description = "Pasta dos mods baixados: sbmod downloads mostra o que há nela, e é por ela que cada mod ganha uma data (também SBMODKIT_DOWNLOADS).", Recursive = true, HelpName = "pasta",
    };

    /// <summary>Saída para scripts: JSON com acentos legíveis e enums por nome.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>O mesmo, só com ASCII: <c>é</c> sai como <c>\u00E9</c>.</summary>
    private static readonly JsonSerializerOptions AsciiJson = new(Json) { Encoder = JavaScriptEncoder.Default };

    /// <summary>
    /// Imprime em JSON. No console do Windows, a codificação costuma ser uma em que faltam caracteres, e eles se perderiam;
    /// escritos em ASCII, chegam inteiros a qualquer leitor de JSON.
    /// </summary>
    public static void WriteJson(object value) => Console.WriteLine(ToJsonText(value, Console.OutputEncoding.CodePage != Encoding.UTF8.CodePage));

    internal static string ToJsonText(object value, bool ascii = false) => JsonSerializer.Serialize(value, ascii ? AsciiJson : Json);

    public static void AddGlobalOptions(RootCommand root)
    {
        foreach (var option in (Option[])[Game, Tools, Cache, Output, Downloads]) root.Options.Add(option);
    }

    /// <summary>Vai para a saída de erro, para não se misturar com o JSON de quem usa a CLI em scripts.</summary>
    private static void Notify(string message) => Console.Error.WriteLine(message);

    /// <summary>Executa a ação com o workspace aberto e traduz erros esperados em mensagem curta.</summary>
    public static void SetWorkspaceAction(this Command command, Func<SbWorkspace, ParseResult, CancellationToken, Task<int>> action)
    {
        command.SetAction(async (parse, cancellation) =>
        {
            try
            {
                var workspace = await SbWorkspace.OpenAsync(new WorkspaceOptions
                {
                    Game = parse.GetValue(Game),
                    Tools = parse.GetValue(Tools),
                    Cache = parse.GetValue(Cache),
                    Output = parse.GetValue(Output),
                    Downloads = parse.GetValue(Downloads),
                }, Notify, cancellation);
                return await action(workspace, parse, cancellation);
            }
            catch (Exception e) when (e.IsForUser())
            {
                AnsiConsole.MarkupLineInterpolated($"[red]Erro:[/] {e.Message}");
                return Error;
            }
        });
    }

    /// <summary>
    /// Escreve sem passar pela quebra de linhas do Spectre, que põe quebras de verdade no texto. Num caminho ou comando
    /// para copiar, elas entrariam no que é colado; o terminal só dobra a linha na tela, e a cópia sai inteira.
    /// </summary>
    public static void WriteUnwrapped(string text) => AnsiConsole.Profile.Out.Writer.WriteLine(text);
}
