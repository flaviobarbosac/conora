namespace Conora.Domain.Entities;

/// <summary>One FAQ pair for a live session (stored as JSON on <see cref="LiveSession"/>).</summary>
public sealed class LiveFaqItem
{
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";

    public LiveFaqItem()
    {
    }

    public LiveFaqItem(string question, string answer)
    {
        Question = (question ?? "").Trim();
        Answer = (answer ?? "").Trim();
    }

    public bool IsEmpty => Question.Length == 0 && Answer.Length == 0;
}
