namespace Vulcanova.Lantern.Installs;

public sealed class InstallCounter
{
    public const int SingleId = 1;

    public int Id { get; set; } = SingleId;
    public int Registered { get; set; }
}
