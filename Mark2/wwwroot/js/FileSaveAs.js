function FileSaveAs(filename, contentType, content) {
    var link = document.createElement('a');
    link.download = filename;
    link.href = "data:" + contentType + ";base64," + content;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
}

// Builds a large file in a Blob from chunks sent by .NET (JsBlobWriterStream), so that the file is not
// kept in the WebAssembly memory. The chunks are merged into the Blob from time to time, which the
// browser can keep out of the memory of the page.
const blobWriters = new Map();
let nextBlobWriterId = 1;

function BlobWriterCreate() {
    const id = nextBlobWriterId++;
    blobWriters.set(id, { blob: new Blob([]), parts: [], partsSize: 0 });
    return id;
}

function BlobWriterAppend(id, bytes) {
    const writer = blobWriters.get(id);
    writer.parts.push(new Uint8Array(bytes));
    writer.partsSize += bytes.length;
    if (writer.partsSize >= 64 * 1024 * 1024) {
        writer.blob = new Blob([writer.blob, ...writer.parts]);
        writer.parts = [];
        writer.partsSize = 0;
    }
}

function BlobWriterSave(id, filename, contentType) {
    const writer = blobWriters.get(id);
    blobWriters.delete(id);
    const url = URL.createObjectURL(new Blob([writer.blob, ...writer.parts], { type: contentType }));
    const link = document.createElement('a');
    link.download = filename;
    link.href = url;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    setTimeout(() => URL.revokeObjectURL(url), 60000);
}

function BlobWriterDiscard(id) {
    blobWriters.delete(id);
}
