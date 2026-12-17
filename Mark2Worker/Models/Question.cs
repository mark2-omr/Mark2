namespace Mark2Worker;

using System.Collections.Generic;
using System.Text.Json.Serialization;

// The numbers are the ones in the layout. It can also have questions of other types, which are not recognized.
public enum QuestionType
{
    Mark = 1,
    Digit = 2
}

public class Question
{
    public string? Text { get; set; }
    public QuestionType Type { get; set; }
    public List<Area> Areas { get; set; }

    // The questions that are not recognized never have an answer, so they are not blank
    [JsonIgnore]
    public bool IsRecognized => Type is QuestionType.Mark or QuestionType.Digit;

    public Question()
    {
        Areas = [];
    }
}
