using SbModKit.Core.Domain;
using SbModKit.Core.Values;
using SbModKit.Edit;
using SbModKit.Merge;
using SbModKit.Tests.Support;
using SbModKit.Toolchain;

namespace SbModKit.Tests.Merge;

public sealed class ResolutionFileTests : IDisposable
{
    private const string First = "Pasta/Um_P";
    private const string Second = "Outra/Dois_P";

    private readonly TempDirectory _directory = new(Path.GetTempPath(), "sbmodkit-decisoes");

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Modelo_gerado_volta_com_as_decisoes_preenchidas()
    {
        var conflicts = new[] { Conflict("Dano"), Conflict("Nivel"), Conflict("Nome"), Conflict("Falta") };
        var choices = new Dictionary<string, Choice> { [conflicts[0].Id] = Choice.Of(Second), [conflicts[1].Id] = Choice.Vanilla, [conflicts[2].Id] = Choice.Typed("") };

        ResolutionFile.For(conflicts, choices).Save(File);
        var loaded = ResolutionFile.Load(File);

        Assert.Equal(choices, loaded.ChoicesFor(conflicts));
        Assert.Equal(["2", "3"], loaded.Conflicts[0].Options!.Values);
        Assert.Equal("1", loaded.Conflicts[0].Vanilla);
    }

    [Theory]
    [InlineData("\"choice\": \"um\"", "Pasta/Um_P")]
    [InlineData("\"choice\": \"Dois\"", "Outra/Dois_P")]
    [InlineData("\"choice\": \"Outra/Dois_P\"", "Outra/Dois_P")]
    public void Mod_pode_ser_citado_pelo_nome(string entry, string expected)
    {
        Write(entry);
        Assert.Equal(Choice.Of(expected), Assert.Single(ResolutionFile.Load(File).ChoicesFor([Conflict("Dano")])).Value);
    }

    [Fact]
    public void Arquivo_escrito_a_mao_aceita_comentario_virgula_sobrando_e_so_o_essencial()
    {
        Write("\"choice\": \"VANILLA\", // fica o do jogo");
        Assert.Equal(Choice.Vanilla, Assert.Single(ResolutionFile.Load(File).ChoicesFor([Conflict("Dano")])).Value);
    }

    [Theory]
    [InlineData("\"choice\": \"Outro_P\"", "não aponta para um dos mods")]
    [InlineData("\"choice\": \"_P\"", "não aponta para um dos mods")]
    public void Mod_errado_ou_ambiguo_e_recusado(string entry, string message)
    {
        Write(entry);
        Assert.Contains(message, Assert.Throws<EditException>(() => { ResolutionFile.Load(File).ChoicesFor([Conflict("Dano")]); }).Message);
    }

    [Fact]
    public void Conflito_sem_decisao_e_decisao_sem_conflito_ficam_de_fora()
    {
        Write("\"choice\": \"\"");
        Assert.Empty(ResolutionFile.Load(File).ChoicesFor([Conflict("Dano")]));
        Write("\"choice\": \"vanilla\"");
        Assert.Empty(ResolutionFile.Load(File).ChoicesFor([Conflict("Nivel")]));
    }

    [Fact]
    public void Arquivo_ausente_ou_quebrado_diz_qual_e()
    {
        Assert.Contains("Não encontrei", Assert.Throws<EditException>(() => { ResolutionFile.Load(File); }).Message);
        System.IO.File.WriteAllText(File, "{ isto não é json");
        Assert.Contains("não é um arquivo de decisões válido", Assert.Throws<EditException>(() => { ResolutionFile.Load(File); }).Message);
    }

    [Fact]
    public void Textos_longos_mostram_a_partir_do_que_difere()
    {
        var start = new string('x', 200);
        var conflict = Conflict("Dano", new ScalarNode(ScalarType.Str, start + "fim A"), new ScalarNode(ScalarType.Str, start + "fim B"));

        Assert.Equal(["…" + new string('x', 11) + "fim A\"", "…" + new string('x', 11) + "fim B\""], ConflictText.Sides(conflict));
    }

    private string File => _directory.Combine("res.json");

    // A quebra de linha no fim deixa a entrada terminar com um comentário.
    private void Write(string entry) => System.IO.File.WriteAllText(File, "{ \"conflicts\": [ { \"id\": \"" + Conflict("Dano").Id + "\", " + entry + "\n } ] }");

    private static Conflict Conflict(string column, ValueNode? first = null, ValueNode? second = null)
    {
        var path = new EntryPath(Trees.Asset, EntryPath.TableExport, "K", ValuePath.Parse(column));
        ConflictSide Side(string mod, ValueNode value) => new() { Mods = [mod], Value = value, Changes = [new Change { Path = path, Kind = ChangeKind.Modified, Vanilla = Trees.Node(1), Value = value }] };
        return new Conflict(path, Trees.Node(1), [Side(First, first ?? Trees.Node(2)), Side(Second, second ?? Trees.Node(3))]) { CanKeepVanilla = true };
    }
}
