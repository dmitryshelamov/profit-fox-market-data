namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

/// <summary>
///     The body of a file of the archive of trades read through <see cref="BybitArchiveBandwidth" />, when there is one: every read waits
///     for the limit and is counted. It counts the bytes read for the caller as well.
/// </summary>
internal sealed class HeldArchiveStream(Stream inner, BybitArchiveBandwidth? bandwidth) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>
    ///     The bytes read so far.
    /// </summary>
    public long Bytes { get; private set; }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (bandwidth is not null)
        {
            await bandwidth.WaitAsync(cancellationToken);
        }

        int read = await inner.ReadAsync(buffer, cancellationToken);
        bandwidth?.Count(read);
        Bytes += read;

        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}