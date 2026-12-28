using System.IO.Enumeration;
using SbModKit.Core;
using SbModKit.Core.Domain;
using SbModKit.Knowledge;
using SbModKit.Knowledge.Grouping;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Workspace;

/// <summary>Critérios de aceite da F3, com os mods reais.</summary>
[Collection(GameCollection.Name)]
[Trait("Categoria", "Integração")]
public class GroupingTests(GameFixture fixture)
{
    [Fact]
    public async Task Troca_de_traje_do_All_in_One_e_um_grupo_so_com_a_cadeia_explicada()
    {
        var groups = await GroupAsync("Modified Execution Damage/Eve-All-in-One-Mod_P");

        var suit = Assert.Single(groups, g => g.Changes.Any(c => c.Kind == ChangeKind.Added && c.Path.Field.IsEmpty));
        Assert.Equal("Troca de traje quando o escudo quebra", suit.Title);
        Assert.Contains("Traje", suit.Tags);
        Assert.Equal(9, suit.Changes.Count(c => c.Kind == ChangeKind.Added && c.Path.Field.IsEmpty));
        // Do escudo zerado até vestir o traje de pele.
        var start = suit.Explanation[0];
        Assert.Equal(("quando o próprio escudo chega a zero, dispara", "BlockShieldRegenWhenShieldZero_PC"), (start.Key, start.Value));
        Assert.StartsWith("CharacterTable/Player", Assert.Single(start.Children, n => n.Key == "no jogo, em").Value);
        var next = Assert.Single(start.Children, n => n.Key == "em seguida, dispara");
        var naked = Assert.Single(next.Children, n => n is { Value: "P_Eve_BrokenNanoSuit", Mark: ChangeKind.Added });
        Assert.Contains(naked.Children, n => n is { Key: "equipa", Value: "BS_102", Note: "Traje de Pele" });

        // O dano das execuções é outra coisa, e pode ser ligado ou desligado à parte.
        var executions = Assert.Single(groups, g => g.Title == "Dano das execuções");
        Assert.Contains(executions.Changes, c => c.Path.Row == "SkillDamage_EveLink_Boss");
        Assert.Contains(executions.Changes, c => GamePath.ShortName(c.Path.Asset) == "SkillResultTable");
        Assert.DoesNotContain(executions.Changes, c => suit.Changes.Contains(c));
    }

    [Theory]
    [InlineData("Smooth Combat - No Slow Motion/DeadEnemy_NoSlowMo_P", "Mortes sem câmera lenta", "SlowMo", 865)]
    [InlineData("Better Gunplay - Remove only the slow motion effect/RemoveSlowMotion_P", "Mortes sem câmera lenta", "SlowMo", 69)]
    [InlineData("NierNanoSuitMusicDisabler/NierNanoSuitMusicDisabler_P", "Música dos trajes de NieR", "Áudio", 5)]
    [InlineData("Uncapped Weapon Scaling/uncapped_weapon_scaling_P", "Evolução das armas", "Progressão", 50)]
    public async Task Mods_de_tema_unico_tem_um_grupo_principal(string mod, string title, string tag, int changes)
    {
        var group = (await GroupAsync(mod))[0];

        Assert.Equal(title, group.Title);
        Assert.Contains(tag, group.Tags);
        Assert.Equal(changes, group.Changes.Count);
    }

    /// <summary>Um nome de coluna errado em <c>knowledge/</c> não dá erro em lugar nenhum; só deixa de funcionar.</summary>
    [Fact]
    public async Task Colunas_de_knowledge_existem_nas_tabelas_do_jogo()
    {
        var cancellation = TestContext.Current.CancellationToken;
        fixture.RequireGame();
        var workspace = await fixture.OpenWorkspaceAsync();
        var snapshot = await workspace.BuildVanillaAsync(cancellation);
        Assert.True(snapshot.Tables > 100);

        var knowledge = KnowledgeBase.Load();
        var index = await workspace.Vanilla.GetIndexAsync(cancellation);
        var tables = index.FindUnder(GamePath.TablesFolder).ToDictionary(GamePath.ShortName, StringComparer.OrdinalIgnoreCase);
        var wrong = new List<string>();
        foreach (var table in knowledge.Catalog.Tables.Union(knowledge.References.Tables, StringComparer.OrdinalIgnoreCase).Union(knowledge.Assets.Tables, StringComparer.OrdinalIgnoreCase))
        {
            if (!tables.TryGetValue(table, out var path))
            {
                wrong.Add(table);
                continue;
            }
            var rows = AssetTreeReader.Read(workspace.Loader.Load((await workspace.Vanilla.GetAsync(path, cancellation))!)).Table!;
            var columns = rows[rows.RowNames[0]]!.Members.Select(m => m.Name).ToList();
            var cited = knowledge.References.ColumnsOf(table).Concat(knowledge.Catalog.Table(table)?.Columns.Keys ?? []).Concat(knowledge.Assets.ColumnsOf(table));
            wrong.AddRange(cited.Where(c => !columns.Any(name => FileSystemName.MatchesSimpleExpression(c.Split('.')[0], name))).Select(c => $"{table}.{c}"));
        }
        Assert.Empty(wrong);
    }

    private async Task<IReadOnlyList<ChangeGroup>> GroupAsync(string mod)
    {
        var package = await fixture.RequireModAsync(mod);
        return (await (await fixture.OpenWorkspaceAsync()).GroupAsync(package, cancellation: TestContext.Current.CancellationToken)).Groups;
    }
}
