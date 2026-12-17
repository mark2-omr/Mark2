namespace Mark2;

using Microsoft.JSInterop;

// A write-only stream that sends what is written to a Blob in JavaScript (BlobWriter* in FileSaveAs.js),
// so that a large file such as the ZIP file of all the log images is not kept in the WebAssembly memory.
// Save() downloads the Blob as a file.
// A failed JS call throws JSException out of the stream methods, as an I/O error would; the caller handles it.
#pragma warning disable BL0016
public sealed class JsBlobWriterStream : Stream
{
    private const int ChunkSize = 4 * 1024 * 1024;

    private readonly IJSInProcessRuntime js;
    private readonly int id;
    private readonly byte[] buffer = new byte[ChunkSize];
    private int buffered;
    private long length;
    private bool closed;

    public JsBlobWriterStream(IJSRuntime jsRuntime)
    {
        js = (IJSInProcessRuntime)jsRuntime;
        id = js.Invoke<int>("BlobWriterCreate");
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => !closed;
    public override long Length => length;

    public override long Position
    {
        get => length;
        set => throw new NotSupportedException();
    }

    public override void Write(byte[] data, int offset, int count) => Write(data.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> data)
    {
        ObjectDisposedException.ThrowIf(closed, this);
        while (!data.IsEmpty)
        {
            var count = Math.Min(data.Length, buffer.Length - buffered);
            data[..count].CopyTo(buffer.AsSpan(buffered));
            data = data[count..];
            buffered += count;
            length += count;
            if (buffered == buffer.Length)
            {
                Flush();
            }
        }
    }

    public override void Flush()
    {
        if (buffered > 0)
        {
            // JavaScript copies the bytes, so the buffer can be used again
            js.InvokeVoid("BlobWriterAppend", id, buffered == buffer.Length ? buffer : buffer[..buffered]);
            buffered = 0;
        }
    }

    // Downloads what has been written as a file
    public void Save(string filename, string contentType)
    {
        Flush();
        closed = true;
        js.InvokeVoid("BlobWriterSave", id, filename, contentType);
    }

    public override int Read(byte[] data, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (!closed)
        {
            // Not saved (e.g. failed): drop the Blob
            closed = true;
            try
            {
                js.InvokeVoid("BlobWriterDiscard", id);
            }
            catch (JSException)
            {
                // Nothing more to do while disposing
            }
        }
        base.Dispose(disposing);
    }
}
#pragma warning restore BL0016
