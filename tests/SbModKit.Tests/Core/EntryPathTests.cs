using SbModKit.Core.Domain;
using SbModKit.Core.Values;

namespace SbModKit.Tests.Core;

public class EntryPathTests
{
    [Theory]
    [InlineData("DeadSkillAlias")]
    [InlineData("Effects[Alias=SkillDamage_Melee].CalculationValue")]
    [InlineData("StartTargetEffect[Alias=SkillDamage_Melee#2].startDelayTime")]
    [InlineData("ChainEffectAliasArray[=P_Eve_X]")]
    [InlineData("ResultTargetCommonEffect[*]")]
    [InlineData("Mapa{chave}.Valor")]
    [InlineData(@"Estranho\.nome[Alias=a\]b\#c\=d].x")]
    public void Caminho_em_texto_volta_a_ser_o_mesmo_caminho(string text)
    {
        var path = ValuePath.Parse(text);
        Assert.Equal(text, path.ToString());
        Assert.Equal(path, ValuePath.Parse(path.ToString()));
    }

    [Theory]
    [InlineData(".A")]
    [InlineData("A..B")]
    [InlineData("A[Alias=X")]
    [InlineData("A[Alias=X]B")]
    [InlineData("A[Alias=X#1]")]
    public void Caminho_mal_escrito_e_recusado(string text) => Assert.Throws<FormatException>(() => ValuePath.Parse(text));

    [Theory]
    [InlineData("/Game/Local/Data/CharacterDeadTable / DataTable / Dead_Monster_EffectType_Stand / DeadSkillAlias")]
    [InlineData("/Game/Local/Data/EffectTable / DataTable / P_Eve_X")]
    [InlineData("/Game/Art/Show/P_Eve_X / P_Eve_X.SBShowTimeScaleKey_2 / bEnable")]
    [InlineData("/Game/Art/T_X")]
    public void Endereco_segue_o_formato_do_plano(string text)
    {
        var path = EntryPath.Parse(text);
        Assert.Equal(text, path.ToString());
        Assert.Equal(path, EntryPath.Parse(text.ToUpperInvariant().Replace("DATATABLE /", "DataTable /", StringComparison.Ordinal)));
    }

    [Fact]
    public void Linha_com_barra_no_nome_nao_confunde_as_partes()
    {
        var path = new EntryPath("/Game/T", EntryPath.TableExport, "linha / estranha", ValuePath.Parse("Campo"));
        var parsed = EntryPath.Parse(path.ToString());
        Assert.Equal("linha / estranha", parsed.Row);
        Assert.Equal("Campo", parsed.Field.ToString());
    }

    [Fact]
    public void Codigo_depende_so_do_endereco_e_ignora_maiusculas()
    {
        var path = EntryPath.Parse("/Game/T / DataTable / Linha / Campo");
        Assert.Matches("^[0-9a-f]{10}$", path.Id);
        Assert.Equal(path.Id, EntryPath.Parse("/game/t / DataTable / LINHA / campo").Id);
        Assert.NotEqual(path.Id, EntryPath.Parse("/Game/T / DataTable / Linha / Campo2").Id);
    }

    [Theory]
    [InlineData("/Game/T", "/Game/T / DataTable / K", true)]
    [InlineData("/Game/T / DataTable / K", "/Game/T / DataTable / K / Campo", true)]
    [InlineData("/Game/T / DataTable / K / A", "/Game/T / DataTable / K / A[Alias=X].V", true)]
    [InlineData("/Game/T / DataTable / K / A", "/Game/T / DataTable / K / AB", false)]
    [InlineData("/Game/T / DataTable / K / A", "/Game/T / DataTable / K / A", false)]
    [InlineData("/Game/T / DataTable / K", "/Game/T / DataTable / K2 / A", false)]
    [InlineData("/Game/T", "/Game/U / DataTable / K", false)]
    public void Uma_entrada_contem_so_o_que_esta_dentro_dela(string outer, string inner, bool expected) =>
        Assert.Equal(expected, EntryPath.Parse(outer).Contains(EntryPath.Parse(inner)));
}
