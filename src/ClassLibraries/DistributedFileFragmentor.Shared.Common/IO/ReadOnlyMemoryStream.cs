using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace DistributedFileFragmentor.Shared.Common.IO;

/// <summary>
/// A high-performance, read-only <see cref="Stream"/> wrapping a <see cref="ReadOnlyMemory{Byte}"/>
/// without copying, enabling zero-allocation reads.
/// </summary>
/// <remarks>
/// <para>
/// <b>Thread-Safety Assessment</b><br/>
/// `Stream` is <b>not</b> thread-safe by .NET design. The BCL’s own `MemoryStream` is also not thread-safe.
/// Adding `Interlocked`/`lock` to `Read` would require mutual exclusion across the read-compute-advance
/// sequence — a `lock` or CAS-loop that <b>degrades single-threaded performance</b> (the dominant case).
/// </para>
/// <para>
/// <b>Key Design Decisions</b><br/>
/// 1. <b>`sealed`</b> — The JIT devirtualizes all 15+ virtual method calls. On hot `Read` loops this
/// eliminates indirect-call overhead entirely.<br/>
/// 2. <b>`[DoesNotReturn]` + static throw helper</b> — Separating the throw into a `static` method
/// marked `[DoesNotReturn]` tells the JIT the exception path is cold. The hot path
/// (`ThrowIfDisposed` → branch not taken) compiles to a single `test`+`jnz` with no stack frame
/// setup for the throw.<br/>
/// 3. <b>`_memory = default` in `Dispose`</b> — Releases the `object` reference inside
/// `ReadOnlyMemory<byte>` (typically a `byte[]`), allowing GC to collect the backing buffer if no
/// other references exist. Removes `readonly` to enable this — acceptable trade-off.<br/>
/// 4. <b>`CopyToAsync` fast path</b> — Checks `ValueTask.IsCompletedSuccessfully` before calling
/// `.AsTask()`. When the destination is another in-memory stream, this returns the <b>cached</b>
/// `Task.CompletedTask` with zero allocation.
/// </para>
/// <para>
/// This stream is not thread-safe. For concurrent access, apply external synchronization.
/// </para>
/// </remarks>
public sealed class ReadOnlyMemoryStream : Stream
{
    private ReadOnlyMemory<byte> _memory;
    private int _position;
    private bool _isDisposed;

    public ReadOnlyMemoryStream(ReadOnlyMemory<byte> memory)
    {
        _memory = memory;
    }

    // .. Capabilities ..............................................

    public override bool CanRead => !_isDisposed;
    public override bool CanSeek => !_isDisposed;
    public override bool CanWrite => false;

    public override long Length
    {
        get { ThrowIfDisposed(); return _memory.Length; }
    }

    public override long Position
    {
        get { ThrowIfDisposed(); return _position; }
        set
        {
            ThrowIfDisposed();
            if (value < 0 || value > _memory.Length)
                throw new ArgumentOutOfRangeException(nameof(value));
            _position = (int)value;
        }
    }

    // .. Synchronous Read ..........................................

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);          // [I4] proper contract
        ThrowIfDisposed();
        return ReadCore(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        ThrowIfDisposed();
        return ReadCore(buffer);
    }

    public override int ReadByte()                               // [C1] eliminates byte[1] alloc
    {
        ThrowIfDisposed();
        if (_position >= _memory.Length)
            return -1;
        return _memory.Span[_position++];
    }

    // .. Asynchronous Read (zero-alloc hot path) ...................

    public override Task<int> ReadAsync(                         // [C2]
        byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        ThrowIfDisposed();
        return cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<int>(cancellationToken)
            : Task.FromResult(ReadCore(buffer.AsSpan(offset, count)));
    }

    public override ValueTask<int> ReadAsync(                    // [C2] zero-alloc via ValueTask
        Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return cancellationToken.IsCancellationRequested
            ? ValueTask.FromCanceled<int>(cancellationToken)
            : new ValueTask<int>(ReadCore(buffer.Span));
    }

    // .. CopyTo (single-call bulk transfer) ........................

    public override void CopyTo(Stream destination, int bufferSize)  // [C3]
    {
        ValidateCopyToArguments(destination, bufferSize);
        ThrowIfDisposed();

        ReadOnlyMemory<byte> remaining = _memory.Slice(_position);
        if (remaining.Length > 0)
        {
            destination.Write(remaining.Span);
            _position = _memory.Length;
        }
    }

    public override Task CopyToAsync(                            // [C3] no 80 KB buffer loop
        Stream destination, int bufferSize, CancellationToken cancellationToken)
    {
        ValidateCopyToArguments(destination, bufferSize);
        ThrowIfDisposed();

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);

        ReadOnlyMemory<byte> remaining = _memory.Slice(_position);
        if (remaining.Length == 0)
            return Task.CompletedTask;

        _position = _memory.Length;

        // Fast path: if destination completes synchronously, return cached Task.
        ValueTask writeTask = destination.WriteAsync(remaining, cancellationToken);
        return writeTask.IsCompletedSuccessfully
            ? Task.CompletedTask
            : writeTask.AsTask();
    }

    // .. Seek ......................................................

    public override long Seek(long offset, SeekOrigin origin)
    {
        ThrowIfDisposed();

        long newPosition = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _memory.Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };

        if (newPosition < 0 || newPosition > _memory.Length)     // [I6] corrected message
            throw new IOException(
                "Seek position is outside the bounds of the stream.");

        _position = (int)newPosition;
        return _position;
    }

    // .. Flush / Write (no-ops & guards) ...........................

    public override void Flush()
    {
    }

    public override Task FlushAsync(CancellationToken cancellationToken) // [C4]
    {
        ThrowIfDisposed();
        return cancellationToken.IsCancellationRequested
            ? Task.FromCanceled(cancellationToken)
            : Task.CompletedTask;
    }

    public override void SetLength(long value) =>
        throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();

    public override void WriteByte(byte value) =>                // [I5]
        throw new NotSupportedException();

    public override Task WriteAsync(
        byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public override ValueTask WriteAsync(
        ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    // .. Disposal ..................................................

    protected override void Dispose(bool disposing)              // [I1, I3]
    {
        _isDisposed = true;
        if (disposing)
            _memory = default;          // Release array reference for GC
        base.Dispose(disposing);
    }

    // .. Private Helpers ...........................................

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ReadCore(Span<byte> buffer)                      // [M2]
    {
        int remaining = _memory.Length - _position;
        if (remaining <= 0)
            return 0;

        int bytesToCopy = Math.Min(remaining, buffer.Length);
        _memory.Span.Slice(_position, bytesToCopy).CopyTo(buffer);
        _position += bytesToCopy;
        return bytesToCopy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ThrowIfDisposed()
    {
        if (_isDisposed)
            ThrowObjectDisposedException();
    }

    [DoesNotReturn]
    private static void ThrowObjectDisposedException() =>
        throw new ObjectDisposedException(nameof(ReadOnlyMemoryStream));
}