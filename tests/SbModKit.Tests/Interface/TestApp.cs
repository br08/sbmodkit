using Avalonia;
using Avalonia.Headless;
using SbModKit.Tests.Interface;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace SbModKit.Tests.Interface;

/// <summary>A aplicação dos testes de tela: sem janela de verdade, mas desenhada com Skia, para dar para salvar imagens.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SbModKit.App.App>()
        .UseSkia()
        .UseHarfBuzz()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
