namespace Vulcanova.Lantern.Accounts;

public sealed class Admin
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string SessionStamp { get; set; } = "";
    public bool MustChangePassword { get; set; }
}
