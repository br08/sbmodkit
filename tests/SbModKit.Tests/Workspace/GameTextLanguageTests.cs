using System.Security.Cryptography;
using System.Text;
using SbModKit.Core.Domain;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;
using SbModKit.Tests.Toolchain;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Os nomes que vêm dos textos do jogo, como "Traje de Pele", que ele traz em vários idiomas.</summary>
[Collection(LanguageCollection.Name)]
public sealed class GameTextLanguageTests(GameFixture fixture) : IDisposable
{
    private readonly TempDirectory _folder = new(Path.GetTempPath(), "sbmodkit-textos");

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Cada_idioma_le_o_seu_arquivo_e_sem_ele_o_ingles()
    {
        var cancellation = TestContext.Current.CancellationToken;
        // Um repak que não abre: do que não está no cache, nada pode ser extraído.
        var tool = Encoding.UTF8.GetBytes("não é um programa");
        File.WriteAllBytes(_folder.Combine("repak.exe"), tool);
        File.WriteAllText(_folder.Combine(ToolSet.ManifestName), $$"""{ "tools": { "repak": { "version": "0", "file": "repak.exe", "sha256": "{{Convert.ToHexStringLower(SHA256.HashData(tool))}}" } } }""");
        var store = new GameTextStore(new Repak(ToolSet.Load(_folder.Path)), _folder.Path, _folder.Path);
        var german = new Language("de", "Deutsch", "de", "dd.MM.yyyy", ",", new Dictionary<string, Translation>());

        // Sem nenhum, os nomes ficam sem enfeite, e nada para por isso.
        Assert.Empty(await store.LoadAsync(german, cancellation));

        Write("en", "Skin Suit");
        Write("pt-BR", "Traje de Pele");
        Assert.Equal("Skin Suit", (await store.LoadAsync(Language.English, cancellation))["Item_BS_102_Name"]);
        Assert.Equal("Traje de Pele", (await store.LoadAsync(LanguageCollection.All.Find("pt-BR")!, cancellation))["Item_BS_102_Name"]);
        Assert.Equal("Skin Suit", (await store.LoadAsync(german, cancellation))["Item_BS_102_Name"]);

        void Write(string language, string text)
        {
            Directory.CreateDirectory(_folder.Combine("textos"));
            File.WriteAllBytes(_folder.Combine("textos", $"{language}.locres"), LocalizationFileTests.Build(3, ("Item_BS_102_Name", text)).ToArray());
        }
    }

    [Fact]
    [Trait("Categoria", "Integração")]
    public async Task Os_nomes_do_jogo_seguem_o_idioma_escolhido()
    {
        var workspace = await fixture.OpenWorkspaceAsync();
        var mod = await fixture.RequireModAsync("Modified Execution Damage/Eve-All-in-One-Mod_P");

        Assert.Contains("BS_102 (Traje de Pele)", await TextOfAsync("pt-BR"));
        var english = await TextOfAsync("en");
        Assert.Contains("BS_102 (Skin Suit)", english);
        Assert.DoesNotContain("Traje de Pele", english);

        async Task<string> TextOfAsync(string code)
        {
            using var _ = LanguageCollection.Use(LanguageCollection.All.Find(code)!);
            var groups = (await workspace.GroupAsync(mod, cancellation: TestContext.Current.CancellationToken)).Groups;
            return string.Join('\n', groups.SelectMany(g => g.Explanation).SelectMany(Flatten));
        }

        static IEnumerable<string> Flatten(OutlineNode node) => node.Children.SelectMany(Flatten).Prepend($"{node.Value} ({node.Note})");
    }
}
