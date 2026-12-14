namespace SbModKit.Toolchain;

/// <summary>Pasta temporária apagada ao final do uso.</summary>
public sealed class TempDirectory : IDisposable
{
    public TempDirectory(string parent, string prefix = "tmp")
    {
        Path = System.IO.Path.Combine(parent, $"{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params ReadOnlySpan<string> parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Um antivírus ou o próprio retoc ainda pode segurar o arquivo; sobra lixo, não erro.
        }
    }
}
