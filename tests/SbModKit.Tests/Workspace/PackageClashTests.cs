using SbModKit.Core.Domain;
using SbModKit.Toolchain;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

/// <summary>Quando gerar um pacote passaria por cima de outro, numa pasta de saída temporária.</summary>
public sealed class PackageClashTests : IDisposable
{
    private readonly TempDirectory _output = new(Path.GetTempPath(), "sbmodkit-nomes");

    public void Dispose() => _output.Dispose();

    [Fact]
    public void Pasta_que_nao_existe_ou_vazia_nao_atrapalha()
    {
        Assert.Null(PackageClash.Find(_output.Path, "Novo_P", PackageKind.Edit, ["A/A_P"]));
        Directory.CreateDirectory(_output.Combine("Vazio_P"));
        Assert.Null(PackageClash.Find(_output.Path, "Vazio_P", PackageKind.Edit, ["A/A_P"]));
    }

    [Fact]
    public void O_mesmo_pacote_pode_ser_gerado_de_novo_por_cima()
    {
        Save("Junta_P", PackageKind.Merge, "A/A_P", "B/B_P");

        // A ordem dos mods e as maiúsculas não contam.
        Assert.Null(PackageClash.Find(_output.Path, "Junta_P", PackageKind.Merge, ["b/b_p", "A/A_P"]));
        // Nem a pasta: depois de instalado o pacote, os mods dele estão em ~mods_disabled, ou foram abertos de um zip.
        Assert.Null(PackageClash.Find(_output.Path, "Junta_P", PackageKind.Merge, ["Outra pasta/A_P", @"C:\Downloads\B\B_P"]));
    }

    [Fact]
    public void Pacote_de_outros_mods_ou_de_outro_tipo_atrapalha()
    {
        Save("Junta_P", PackageKind.Merge, "A/A_P", "B/B_P");

        var other = PackageClash.Find(_output.Path, "Junta_P", PackageKind.Merge, ["A/A_P", "C/C_P"]);
        var edit = PackageClash.Find(_output.Path, "Junta_P", PackageKind.Edit, ["A/A_P"]);

        Assert.Equal(_output.Combine("Junta_P"), other?.Folder);
        Assert.Equal("que junta A_P, B_P", other?.Description);
        Assert.Equal("que junta A_P, B_P", edit?.Description);
        Save("Editado_P", PackageKind.Edit, "A/A_P");
        Assert.Equal("versão editada de A_P", PackageClash.Find(_output.Path, "Editado_P", PackageKind.Merge, ["A/A_P", "B/B_P"])?.Description);
    }

    [Fact]
    public void Pasta_com_outros_arquivos_atrapalha_mas_o_modelo_de_decisoes_nao()
    {
        var folder = Directory.CreateDirectory(_output.Combine("Merge_P")).FullName;
        // O merge deixa o modelo de decisões na pasta antes de gerar o pacote.
        File.WriteAllText(Path.Combine(folder, "res.json"), "{}");
        Assert.Null(PackageClash.Find(_output.Path, "Merge_P", PackageKind.Merge, ["A/A_P", "B/B_P"]));

        File.WriteAllText(Path.Combine(folder, "Merge_P.pak"), "de outro programa");
        File.WriteAllText(Path.Combine(folder, "manifest.json"), "não é um manifesto");
        var clash = PackageClash.Find(_output.Path, "Merge_P", PackageKind.Merge, ["A/A_P", "B/B_P"]);

        Assert.Null(clash?.Existing);
        Assert.Equal("com arquivos que não são de um pacote do SBModKit", clash?.Description);
    }

    [Fact]
    public void Uma_copia_guardada_do_mesmo_pacote_atrapalha()
    {
        Save("Junta_P", PackageKind.Merge, "A/A_P", "B/B_P");
        var saved = new DateTimeOffset(2026, 12, 18, 8, 12, 21, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 18, 8, 12, 21)));

        var clash = PackageClash.Find(_output.Path, "Junta_P", PackageKind.Merge, ["A/A_P", "B/B_P"], folder => folder == _output.Combine("Junta_P") ? saved : null);

        Assert.Equal(saved, clash?.SavedAt);
        Assert.Equal("uma cópia guardada em 18/12/2026 08:12 de uma versão que estava instalada", clash?.Description);
        // As outras pastas não são cópias.
        Assert.Null(PackageClash.Find(_output.Path, "Junta_P", PackageKind.Merge, ["A/A_P", "B/B_P"], _ => null));
    }

    private void Save(string name, PackageKind kind, params string[] mods)
    {
        var folder = Directory.CreateDirectory(_output.Combine(name)).FullName;
        new BuildManifest
        {
            Package = name, Kind = kind, CreatedAt = DateTimeOffset.UtcNow, Game = new GameBuild(new string('a', 64), DateTimeOffset.UnixEpoch), Rules = "1",
            Tools = new Dictionary<string, string>(), Inputs = [.. mods.Select(m => new ManifestInput(m, "impressão", null, []))], Decisions = [], Assets = [], Outputs = [],
        }.Save(Path.Combine(folder, BuildManifest.FileName));
    }
}
