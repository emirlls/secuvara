namespace Secuvara.Domain.Detection;

// Values are ordered from least to most serious and are stored, so do not renumber them.

public enum Severity
{
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4,
}

public enum Confidence
{
    Low = 1,
    Medium = 2,
    High = 3,
}

public enum AttackStage
{
    None = 0,
    Reconnaissance = 1,
    AccessAttempt = 2,
    Access = 3,
    Persistence = 4,
    Impact = 5,
}

public enum AttackOutcome
{
    Unknown = 0,
    Attempted = 1,
    LikelySucceeded = 2,

    /// <summary>Only a person may conclude this.</summary>
    Confirmed = 3,
}
