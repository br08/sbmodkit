using SbModKit.Core.Domain;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SbModKit.Knowledge;

/// <summary>O que se sabe sobre as tabelas do jogo, lido dos arquivos de <c>knowledge/</c>.</summary>
public sealed class KnowledgeBase
{
    private KnowledgeBase(ArrayRules arrays) => Arrays = arrays;

    public ArrayRules Arrays { get; }

    /// <param name="directory">Pasta dos arquivos; nulo = a que acompanha o programa.</param>
    public static KnowledgeBase Load(string? directory = null)
    {
        directory ??= Path.Combine(AppContext.BaseDirectory, "knowledge");
        var arrays = Read<ArraysFile>(Path.Combine(directory, "arrays.yaml"));
        return new KnowledgeBase(new ArrayRules(arrays.Keys, AsReadOnly(arrays.Sets), AsReadOnly(arrays.Positional)));
    }

    private static T Read<T>(string path)
    {
        if (!File.Exists(path)) throw new KnowledgeException($"Não encontrei {path}.");
        try
        {
            using var reader = File.OpenText(path);
            return new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build().Deserialize<T>(reader)
                ?? throw new KnowledgeException($"{path} está vazio.");
        }
        catch (YamlException e)
        {
            throw new KnowledgeException($"{path}, linha {e.Start.Line}: {e.InnerException?.Message ?? e.Message}", e);
        }
    }

    private static Dictionary<string, IReadOnlyList<string>> AsReadOnly(Dictionary<string, List<string>> rules) =>
        rules.ToDictionary(r => r.Key, IReadOnlyList<string> (r) => r.Value);

    private sealed class ArraysFile
    {
        public List<string> Keys { get; set; } = [];

        public Dictionary<string, List<string>> Sets { get; set; } = [];

        public Dictionary<string, List<string>> Positional { get; set; } = [];
    }
}

/// <summary>Arquivo de conhecimento ausente ou mal escrito.</summary>
public sealed class KnowledgeException(string message, Exception? inner = null) : Exception(message, inner);
