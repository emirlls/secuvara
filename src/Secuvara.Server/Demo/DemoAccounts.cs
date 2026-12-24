using Secuvara.Application.Access;

namespace Secuvara.Server.Demo;

/// <summary>Who can sign in to the demo. The same rules apply to them as to real accounts.</summary>
/// <param name="Password">Shared by all of them.</param>
internal sealed record DemoAccounts(string Password)
{
    public static IReadOnlyList<(string Name, UserRole Role)> All { get; } =
    [
        ("demo", UserRole.Analyst),
        ("viewer", UserRole.Viewer),
        ("admin", UserRole.Administrator),
    ];
}
