namespace Secuvara.Application.Mail;

/// <param name="Code">What went wrong.</param>
/// <param name="Detail">What the mail server said about the message. Never what it said while signing in.</param>
/// <param name="IsPermanent">Whether trying again is pointless.</param>
public sealed record MailFailure(MailFailureCode Code, string? Detail = null, bool IsPermanent = false)
{
    /// <summary>Whether every other mail would fail as well.</summary>
    public bool ConcernsServer => ServerCodes.Contains(Code);

    public static IReadOnlyList<MailFailureCode> ServerCodes { get; } =
    [
        MailFailureCode.PasswordMissing,
        MailFailureCode.PasswordNeedsEncryption,
        MailFailureCode.Unreachable,
        MailFailureCode.CertificateRefused,
        MailFailureCode.EncryptionUnavailable,
        MailFailureCode.SignInRefused,
        MailFailureCode.SenderRefused,
    ];
}

// Stored, so do not renumber.
public enum MailFailureCode
{
    /// <summary>There is a user name but no password for this server.</summary>
    PasswordMissing = 1,

    /// <summary>The password would be readable on the network.</summary>
    PasswordNeedsEncryption = 2,
    Unreachable = 3,
    CertificateRefused = 4,
    EncryptionUnavailable = 5,
    SignInRefused = 6,
    SenderRefused = 7,
    RecipientRefused = 8,
    MessageRefused = 9,

    /// <summary>The demo never sends anything.</summary>
    Demo = 10,
}
