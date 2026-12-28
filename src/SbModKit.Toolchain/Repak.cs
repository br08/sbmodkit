using SbModKit.Core;

namespace SbModKit.Toolchain;

/// <summary>Invólucro do <c>repak</c> 0.2.3: paks legacy (ini e mods antigos).</summary>
public sealed class Repak(ToolSet tools)
{
    /// <summary>Arquivos dentro do .pak. Um stub de container IoStore devolve lista vazia.</summary>
    public async Task<IReadOnlyList<string>> ListAsync(string pak, CancellationToken cancellation = default)
    {
        var result = (await ToolProcess.RunAsync(tools.Repak, ["list", HostPath.ForTool(pak)], cancellation)).EnsureSuccess();
        return [.. result.StdOut
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(GamePath.NormalizeFilePath)];
    }

    /// <summary>Extrai os arquivos pedidos (ou todos) para uma pasta.</summary>
    public async Task UnpackAsync(string pak, string outputDirectory, IReadOnlyCollection<string>? include = null, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(outputDirectory);
        List<string> args = ["unpack", "--quiet", "--force", "--output", HostPath.ForTool(outputDirectory)];
        foreach (var file in include ?? []) args.AddRange(["--include", file]);
        args.Add(HostPath.ForTool(pak));
        (await ToolProcess.RunAsync(tools.Repak, args, cancellation)).EnsureSuccess();
    }

    /// <summary>Empacota uma pasta num .pak legacy na versão que os mods do jogo usam.</summary>
    public async Task PackAsync(string inputDirectory, string outputPak, string version = "V8B", CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPak))!);
        var result = await ToolProcess.RunAsync(
            tools.Repak,
            ["pack", "--quiet", "--version", version, HostPath.ForTool(inputDirectory), HostPath.ForTool(outputPak)],
            cancellation);
        result.EnsureSuccess();
        if (!File.Exists(outputPak)) throw new ToolchainException(Tr($"repak pack finished without errors, but didn't produce {outputPak}:\n{result.Tail()}"));
    }
}
