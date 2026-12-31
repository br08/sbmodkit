using SbModKit.App.ViewModels;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Knowledge;
using SbModKit.Tests.Interface;
using SbModKit.Tests.Localization;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Knowledge;

/// <summary>Os nomes dos golpes de knowledge/moves.yaml.</summary>
[Collection(LanguageCollection.Name)]
public class MoveNamesTests(GameFixture fixture)
{
    private static readonly KnowledgeBase Known = KnowledgeBase.Load();

    [Fact]
    public void O_conflito_leva_o_nome_do_golpe()
    {
        var parry = Open("P_Eve_Sword_Normal_Guard2_1_JustParry1");
        Assert.Equal("Bloqueio Perfeito", parry.Title);
        Assert.Contains("P_Eve_Sword_Normal_Guard2_1_JustParry1", parry.Address);
        Assert.StartsWith("SkillResultTable", parry.Address);

        var unknown = Open("M_Naytiba_Attack1_Hit1");
        Assert.Equal("M_Naytiba_Attack1_Hit1", unknown.Title);
        Assert.Contains("M_Naytiba_Attack1_Hit1", unknown.Address);

        using var _ = LanguageCollection.Use(LanguageCollection.All.Find("en")!);
        Assert.Equal("Perfect Parry", Open("P_Eve_Sword_Normal_Guard2_1_JustParry1").Title);

        static ConflictViewModel Open(string row)
        {
            var change = Samples.Set(Samples.Skills, row, "CalculationValue", -1, -2);
            return new ConflictViewModel(Samples.Conflict(change, "A_P", change with { Value = Samples.Node(-6) }, "B_P"), null, () => { }, ModNames.None, Known);
        }
    }

    /// <summary>Um nome traduzido por nós, e não pelo jogo, não seria encontrado no menu das Habilidades.</summary>
    [Fact]
    [Trait("Categoria", "Integração")]
    public async Task Cada_nome_esta_nos_textos_do_jogo()
    {
        fixture.RequireGame();
        var store = new GameTextStore(fixture.Repak, fixture.PaksDirectory, fixture.WorkDirectory);
        var english = await ReadAsync("en");
        var portuguese = await ReadAsync("pt-BR");

        var strange = Known.Moves.Where(m => !english.Any(t => t.Value == m.Name && portuguese.GetValueOrDefault(t.Key) == m.Title)).ToList();

        Assert.NotEmpty(Known.Moves);
        Assert.True(strange.Count == 0, "Não estão assim no jogo:\n" + string.Join('\n', strange.Select(m => $"{m.Name} = {m.Title}")));

        async Task<IReadOnlyDictionary<string, string>> ReadAsync(string texts)
        {
            await using var stream = File.OpenRead(await store.GetFileAsync(texts, TestContext.Current.CancellationToken));
            return LocalizationFile.Read(stream);
        }
    }
}
