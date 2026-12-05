using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class FaqItem : BaseEntity
{
    public string Category { get; private set; } = "Đặt vé";
    public string Question { get; private set; } = string.Empty;
    public string Answer { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;

    private FaqItem() { }

    public FaqItem(string category, string question, string answer, int sortOrder = 0, bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(question))
            throw new DomainException("FAQ_QUESTION_REQUIRED", "Câu hỏi không được để trống.");
        if (string.IsNullOrWhiteSpace(answer))
            throw new DomainException("FAQ_ANSWER_REQUIRED", "Câu trả lời không được để trống.");

        Category = string.IsNullOrWhiteSpace(category) ? "Chung" : category.Trim();
        Question = question.Trim();
        Answer = answer.Trim();
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    public void SetActive(bool active, DateTimeOffset utcNow)
    {
        IsActive = active;
        Touch(utcNow);
    }
}
