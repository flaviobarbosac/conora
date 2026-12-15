namespace Conora.Domain.Entities;

/// <summary>One testimonial card for a live landing (JSON on <see cref="LiveSession"/>).</summary>
public sealed class LiveTestimonialItem
{
    public string Name { get; set; } = "";
    public string Text { get; set; } = "";
    public string PhotoUrl { get; set; } = "";

    public LiveTestimonialItem()
    {
    }

    public LiveTestimonialItem(string name, string text, string? photoUrl = null)
    {
        Name = (name ?? "").Trim();
        Text = (text ?? "").Trim();
        PhotoUrl = (photoUrl ?? "").Trim();
    }

    public bool IsEmpty => Name.Length == 0 && Text.Length == 0 && PhotoUrl.Length == 0;
}
