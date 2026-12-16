namespace Mark2Worker;

public class RecognitionResult
{
    public List<List<int>> Answers { get; set; } = [];

    // Either of them, depending on whether the log image was requested
    public byte[]? Thumbnail { get; set; }
    public string? LogImage { get; set; }
}
