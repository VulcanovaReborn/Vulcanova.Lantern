namespace Vulcanova.Lantern.Installs;

public sealed class InstallNote
{
    public const int MaxLength = 500;

    public Guid Id { get; set; }
    public string Text { get; set; } = "";
    public DateTime EditedAt { get; set; }
}
