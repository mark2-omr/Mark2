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
    private readonly MemoryStream buffer = new();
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
        buffer.Write(data);
        length += data.Length;
        if (buffer.Length >= ChunkSize)
        {
            Flush();
        }
    }

    public override void Flush()
    {
        if (buffer.Length > 0)
        {
            js.InvokeVoid("BlobWriterAppend", id, buffer.ToArray());
            buffer.SetLength(0);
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
        buffer.Dispose();
        base.Dispose(disposing);
    }
}
#pragma warning restore BL0016
