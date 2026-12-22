namespace Cueline.Core;

/// <summary>Reads `inner` but refuses more than `limit` bytes with ScriptFile.TooBigMessage, so a file that grows or a
/// zip that unpacks to far more than its size cannot fill the memory.</summary>
sealed class LimitedStream(Stream inner, long limit) : Stream
{
    long read;

    public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
    public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

    int Count(int n)
    {
        read += n;
        return read <= limit ? n : throw new ScriptFileException(ScriptFile.TooBigMessage);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
