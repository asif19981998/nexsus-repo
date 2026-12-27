namespace Nexus.Domain.Enums;

/// <summary>What an Admin account does. It narrows what the role allows. An institution has one account, always its Head.</summary>
public enum Duty
{
    /// <summary>Everything the role allows: approves payments and decides about accounts.</summary>
    Head = 1,

    /// <summary>Verifies documents.</summary>
    Documents = 2,

    /// <summary>Runs both programmes: batches, selection, attendance, evaluation and certificates. No payments.</summary>
    Programmes = 3,

    /// <summary>Pays what a head approved.</summary>
    Accounts = 4,

    /// <summary>As Programmes, for the UGC Internship only.</summary>
    Internship = 5,

    /// <summary>As Programmes, for the Soft Skill Training only.</summary>
    SoftSkill = 6,
}
