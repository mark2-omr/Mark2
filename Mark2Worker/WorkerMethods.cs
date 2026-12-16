using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Mark2Worker;

// [JSExport] methods that run in the Web Worker.
// Call them from the Blazor app using WebWorkerClient.InvokeAsync.
// Example: await worker.InvokeAsync<string>("Mark2Worker.WorkerMethods.Recognize", [...]);

[SupportedOSPlatform("browser")]
public static partial class WorkerMethods
{
    // Recognizes the marks of one scanned image of the page given as JSON,
    // and returns the answers, and the log image or a small version of it, as JSON of RecognitionResult.
    [JSExport]
    public static string Recognize(byte[] imageBytes, string pageJson,
        double colorThreshold, double areaThreshold, bool withLogImage)
    {
        var page = JsonSerializer.Deserialize(pageJson, WorkerJsonContext.Default.Page)!;

        bool recognized = true;
        Image<Rgba32> image;
        try
        {
            image = Image.Load<Rgba32>(imageBytes);
        }
        catch
        {
            image = new Image<Rgba32>(595, 842);
            recognized = false;
        }

        using Item item = new(page, colorThreshold, areaThreshold, image);
        RecognitionResult result = new();
        if (recognized)
        {
            try
            {
                item.Recognize();
                result.Answers = item.Answers;
            }
            catch
            {
                recognized = false;
            }
        }
        if (!recognized)
        {
            item.MarkAsError();
            result.Answers = item.ErrorAnswers();
        }

        if (withLogImage)
        {
            result.LogImage = item.LogImageBase64();
        }
        else
        {
            result.Thumbnail = item.ThumbnailJpeg();
        }

        return JsonSerializer.Serialize(result, WorkerJsonContext.Default.RecognitionResult);
    }
}
