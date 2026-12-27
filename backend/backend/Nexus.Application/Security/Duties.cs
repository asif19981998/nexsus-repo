using Nexus.BuildingBlocks.Exceptions;
using Nexus.Domain.Enums;
using P = Nexus.Application.Security.Permissions;

namespace Nexus.Application.Security;

/// <summary>
/// What each duty of the Commission's accounts (Admin) covers. Such an account can do what its role holds in the
/// RolePermission table <b>and</b> its duty covers, so a grant removed from the role is gone for every duty. An institution
/// has one account, always its head, which does everything there. The other roles have no duties and get all their role holds.
/// </summary>
public static class Duties
{
    /// <summary>Payments, and reading the interns and batches they are for.</summary>
    private static readonly string[] Accounts =
    [
        P.OverviewView, P.BatchView, P.InternViewAll, P.BillView, P.BillPay,
        P.SoftSkill.OverviewView, P.SoftSkill.BatchView, P.SoftSkill.StipendView, P.SoftSkill.StipendPay,
        P.SoftSkill.HonorariumView, P.SoftSkill.HonorariumPay,
    ];

    /// <summary>The Commission's work on one programme. Its officers see payments but cannot approve or pay them.</summary>
    private static readonly string[] CommissionInternship = [.. P.InternshipOfficeCodes.Except(P.PaymentCodes), P.SettingsManage];
    private static readonly string[] CommissionSoftSkill = [.. P.SoftSkillOfficeCodes.Except(P.PaymentCodes)];

    // The head is in neither list: that duty covers everything the role holds.
    private static readonly Dictionary<Duty, string[]> Commission = new()
    {
        [Duty.Documents] = [P.UsersView, P.DocumentsReview],
        [Duty.Programmes] = [.. CommissionInternship, .. CommissionSoftSkill, P.Exchange.ProposalView],
        [Duty.Internship] = CommissionInternship,
        [Duty.SoftSkill] = CommissionSoftSkill,
        [Duty.Accounts] = Accounts,
    };

    /// <summary>None: an account that still holds another duty than head, from when there were several, may do nothing.</summary>
    private static readonly Dictionary<Duty, string[]> Institution = [];

    /// <summary>The duties of a role besides the head, with what each covers; null when the role has none.</summary>
    private static Dictionary<Duty, string[]>? Of(string? role) => role switch
    {
        Roles.Admin => Commission,
        Roles.Institution => Institution,
        _ => null,
    };

    /// <summary>An Admin or Institution account without a duty may do nothing: one is always set.</summary>
    public static bool Allows(string? role, Duty? duty, string code) =>
        Of(role) is not { } duties || duty == Duty.Head || (duty is { } d && duties.TryGetValue(d, out var codes) && codes.Contains(code));

    /// <summary>The duties of a role that cover a permission, for queries over accounts.</summary>
    public static List<Duty?> With(string role, string code) =>
        Enum.GetValues<Duty>().Where(d => Allows(role, d, code)).Select(d => (Duty?)d).ToList();

    public static Duty Parse(string role, string? value)
    {
        Duty[] choices = [Duty.Head, .. Of(role)!.Keys];
        if (Enum.TryParse<Duty>(value, true, out var d) && choices.Contains(d)) return d;
        var labels = choices.Select(Label).ToList();
        throw new BadRequestException($"Choose what this account does: {string.Join(", ", labels[..^1])} or {labels[^1]}.");
    }

    public static string Label(Duty duty) => duty switch
    {
        Duty.Head => "Head of office",
        Duty.Documents => "Document officer",
        Duty.Programmes => "Programme officer",
        Duty.Internship => "Internship officer",
        Duty.SoftSkill => "Soft Skill officer",
        _ => "Accounts officer",
    };
}
