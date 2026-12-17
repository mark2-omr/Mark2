namespace Mark2;

using Mark2Worker;
using Microsoft.AspNetCore.Components.Forms;
using System.Collections.Generic;
using System.Linq;

// A question of an image with its answers. Number is the one in the first header of the result spreadsheet.
public record QuestionAnswers(int Number, string? Text, List<int> Answers);

// The result of one image
public class ImageResult
{
    public IBrowserFile File { get; }
    public Page Page { get; }
    public List<List<int>> Answers { get; }

    // JPEG, or null when the worker failed or the file could not be read
    public byte[]? Thumbnail { get; }

    // The number in the first column of the result spreadsheet
    public int RowNumber { get; }

    // Whether the image could not be recognized (all its answers are the error answer)
    public bool IsError { get; }

    // The file name of the log image, the same when it is saved alone and with all the others
    public string LogImageFileName => $"Mark2-Log-{Path.GetFileNameWithoutExtension(File.Name)}.png";

    // The answers to check, which have the same colors in the result spreadsheet
    public List<QuestionAnswers> MultipleAnswers { get; } = [];
    public List<QuestionAnswers> BlankAnswers { get; } = [];

    public ImageResult(IBrowserFile file, Page page, int rowNumber, int firstQuestionNumber, RecognitionResult result)
    {
        File = file;
        Page = page;
        RowNumber = rowNumber;
        Answers = result.Answers;
        Thumbnail = result.Thumbnail;
        IsError = Answers.Any(answer => answer is [-999, -999]);
        if (IsError)
        {
            return;
        }

        foreach (var (question, index) in page.Questions.Select((question, index) => (question, index)))
        {
            QuestionAnswers answers = new(firstQuestionNumber + index, question.Text, Answers[index]);
            if (answers.Answers.Count > 1)
            {
                MultipleAnswers.Add(answers);
            }
            else if (answers.Answers.Count == 0 && question.Type is 1 or 2)
            {
                // The other types are not recognized, so they never have an answer
                BlankAnswers.Add(answers);
            }
        }
    }
}
