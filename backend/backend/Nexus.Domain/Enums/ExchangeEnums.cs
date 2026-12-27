namespace Nexus.Domain.Enums;

/// <summary>Where a course of the National and Diaspora Exchange Program stands.</summary>
public enum ExchangeProposalStatus
{
    /// <summary>With the Commission. The institution can still change it.</summary>
    Submitted = 1,

    /// <summary>Accepted by the Commission: locked for good, and waiting for the money.</summary>
    Accepted = 2,

    /// <summary>Refused with a reason. The institution can change it and send it again.</summary>
    Rejected = 3,

    /// <summary>Accepted, and the Commission sent the amount to the institution.</summary>
    Paid = 4,
}

/// <summary>How the classes of an exchange course are held.</summary>
public enum ExchangeCourseMode
{
    Online = 1,
    InPerson = 2,

    /// <summary>Some classes online, some in person.</summary>
    Both = 3,
}
