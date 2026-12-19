using Microsoft.Win32.SafeHandles;

namespace SbModKit.Scanner;

/// <summary>
/// Lê um arquivo em blocos e guarda o tamanho dele. Num zip com LZMA, o SharpCompress pergunta o tamanho a cada byte que
/// lê. Fora do Windows, o <see cref="FileStream"/> repassa cada pergunta ao sistema, e num disco do Windows visto pelo WSL
/// ela leva uma fração de milissegundo: abrir um mod de 30 MB levaria mais de uma hora, em vez de alguns segundos.
/// </summary>
internal sealed class ArchiveStream : Stream
{
    private readonly SafeFileHandle _file;
    private readonly byte[] _block = new byte[1 << 20];
    private long _blockStart;
    private int _blockSize;

    public ArchiveStream(string path)
    {
        _file = File.OpenHandle(path);
        Length = RandomAccess.GetLength(_file);
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length { get; }

    public override long Position { get; set; }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (Position < _blockStart || Position >= _blockStart + _blockSize)
        {
            _blockStart = Position;
            _blockSize = RandomAccess.Read(_file, _block, Position);
        }
        var start = (int)(Position - _blockStart);
        var count = Math.Min(buffer.Length, _blockSize - start);
        _block.AsSpan(start, count).CopyTo(buffer);
        Position += count;
        return count;
    }

    public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => Position + offset,
        _ => Length + offset,
    };

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _file.Dispose();
        base.Dispose(disposing);
    }
}
