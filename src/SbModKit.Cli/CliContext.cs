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

    private static readonly Option<string?> Game = new("--game") { Recursive = true };
    private static readonly Option<string?> Tools = new("--tools") { Recursive = true };
    private static readonly Option<string?> Cache = new("--cache") { Recursive = true };
    private static readonly Option<string?> Output = new("--out-dir") { Recursive = true };
    private static readonly Option<string?> Downloads = new("--downloads") { Recursive = true };

    /// <summary>Saída para scripts: JSON com acentos legíveis e enums por nome.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(), new MessageAsText() },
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
        foreach (var (option, description) in new[]
        {
            (Game, Tr("Game folder (also SBMODKIT_GAME). Without it, the folder is detected.")),
            (Tools, Tr("Folder with the tools and their versions.json (also SBMODKIT_TOOLS).")),
            (Cache, Tr("Folder for the local cache (also SBMODKIT_CACHE).")),
            (Output, Tr("Folder for the packages you build (also SBMODKIT_OUT). Default: ./out")),
            (Downloads, Tr("Folder with the mods you download: sbmod downloads shows what's in it, and the date of each mod comes from it (also SBMODKIT_DOWNLOADS).")),
        })
        {
            (option.Description, option.HelpName) = (description, Tr("folder"));
            root.Options.Add(option);
        }
    }

    /// <summary>Vai para a saída de erro, para não se misturar com o JSON de quem usa a CLI em scripts.</summary>
    private static void Notify(string message) => Console.Error.WriteLine(message);

    /// <summary>Executa a ação e transforma os erros esperados numa mensagem curta.</summary>
    public static void SetSafeAction(this Command command, Func<ParseResult, CancellationToken, Task<int>> action)
    {
        command.SetAction(async (parse, cancellation) =>
        {
            try
            {
                return await action(parse, cancellation);
            }
            catch (Exception e) when (e.IsForUser())
            {
                Say.Line($"[red]Error:[/] {e.Message}");
                return Error;
            }
        });
    }

    /// <summary>O mesmo, com o workspace aberto.</summary>
    public static void SetWorkspaceAction(this Command command, Func<SbWorkspace, ParseResult, CancellationToken, Task<int>> action) => command.SetSafeAction(async (parse, cancellation) =>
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
    });

    /// <summary>
    /// Escreve sem passar pela quebra de linhas do Spectre, que põe quebras de verdade no texto. Num caminho ou comando
    /// para copiar, elas entrariam no que é colado; o terminal só dobra a linha na tela, e a cópia sai inteira.
    /// </summary>
    public static void WriteUnwrapped(string text) => AnsiConsole.Profile.Out.Writer.WriteLine(text);

    /// <summary>Quem lê o JSON quer a frase, no idioma em uso; o texto separado dos valores é só para o cache.</summary>
    private sealed class MessageAsText : JsonConverter<Message>
    {
        public override Message Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, Message value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }
}
