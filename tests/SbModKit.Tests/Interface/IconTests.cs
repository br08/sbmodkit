using System.Buffers.Binary;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using SbModKit.App.Views;

namespace SbModKit.Tests.Interface;

/// <summary>O ícone do programa, na janela e na barra de tarefas.</summary>
public class IconTests
{
    [AvaloniaFact]
    public void A_janela_tem_o_icone_do_programa() => Assert.NotNull(new MainWindow().Icon);

    /// <summary>O Windows escolhe o tamanho pelo lugar e pela escala da tela; sem o certo, ele estica outro.</summary>
    [AvaloniaFact]
    public void O_icone_traz_os_tamanhos_que_o_Windows_usa()
    {
        using var stream = AssetLoader.Open(new Uri("avares://SbModKit/Assets/SBModKit.ico"));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var bytes = memory.ToArray();

        // O cabeçalho do .ico tem 6 bytes, com a contagem nos dois últimos; cada imagem ocupa 16, e largura 0 quer dizer 256.
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4));
        var sizes = Enumerable.Range(0, count).Select(i => bytes[6 + (16 * i)] is var width && width == 0 ? 256 : width).Order();
        Assert.Equal([16, 20, 24, 32, 40, 48, 64, 128, 256], sizes);
    }
}
