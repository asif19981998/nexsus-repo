using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nexus.Application.Common;
using Nexus.Application.Rules;
using Nexus.Application.Security;
using Nexus.Application.Services.Common;
using Nexus.Domain.Entities.Common;
using Nexus.Domain.Entities.Documents;
using Nexus.Domain.Entities.Identity;
using Nexus.Domain.Entities.Internships;
using Nexus.Domain.Entities.Setup;
using Nexus.Domain.Entities.SoftSkills;
using Nexus.Domain.Enums;

namespace Nexus.Infrastructure.Seeders;

/// <summary>
/// Demo data for the two demo institutions (DU, RU), so that every section has something to look at and to try: students,
/// documents to verify, and for both programmes a batch in each stage with the work of that stage half done.
/// Dates are relative to the day it runs. Works on a database that already has data and is added once: the first
/// student's account (du.student01@nexus.demo) marks it as done. Only with Seed:DemoData on.
/// </summary>
public sealed partial class DatabaseSeeder
{
    private const string PhotoPng =
        "iVBORw0KGgoAAAANSUhEUgAAADwAAABLCAMAAAAbBRQ5AAAABlBMVEXi6PBkdIsezhxZAAAAcUlEQVR42u3VMQrAIBAFUef+l04ppBDcwSySP/1rgvk7Rkrpnqi6mbG7mnfGbmgQ2mCoaxD6hxiO6HztA2+78Zd0S+I2zK2n3G13MdItx73+wppObNPos87YpQahDYa6BqENhroGodswCN2GQejgL/ADTtEF7wYzy78AAAAASUVORK5CYII=";

    private static readonly string[] InternshipDocuments = ["PHOTO", "NID", "CV", "TRANSCRIPT", "STUDENTSHIP"];
    private static readonly string[] SoftSkillDocuments = ["PHOTO", "NID", "STUDENT_ID"];
    private static readonly string[] TrainerDocuments = ["PHOTO", "NID", "STAFF_ID", "CV"];

    private async Task SeedShowcaseAsync()
    {
        if (await users.FindByEmailAsync("du.student01@nexus.demo") is not null) return;
        var du = await db.Universities.FirstOrDefaultAsync(u => u.Name == "University of Dhaka");
        var ru = await db.Universities.FirstOrDefaultAsync(u => u.Name == "University of Rajshahi");
        if (du is null || ru is null) return;

        log.LogInformation("Seeding demo data for the demo institutions");
        var files = new List<string>();
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var kit = await LoadKitAsync(files);
            await SeedInstitutionAsync(kit, du, "du", "du.registrar@nexus.demo",
                ["Rahman", "Hossain", "Akter", "Chowdhury", "Karim"], ["Dr. Kamrul Hasan", "Dr. Shirin Akhter", "Md. Tareq Aziz"]);
            await SeedInstitutionAsync(kit, ru, "ru", "ru.registrar@nexus.demo",
                ["Islam", "Sarker", "Khatun", "Mondal", "Haque"], ["Dr. Abdul Matin", "Dr. Rehana Parvin", "Md. Sohel Rana"]);
            await tx.CommitAsync();
            log.LogInformation("Demo data for the demo institutions seeded");
        }
        catch (Exception e)
        {
            // Demo data must not keep the API from starting. Nothing half-made is left behind.
            log.LogError(e, "Demo data for the demo institutions could not be added");
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            foreach (var f in files) storage.Delete(f);
        }
    }

    /// <summary>What every part of the demo data needs.</summary>
    private sealed record Kit(
        DateOnly Today, User Admin, User Monitor, List<User> Mentors, List<Department> Departments, PolicySnapshot Internship, SoftSkillSnapshot SoftSkill,
        Dictionary<string, DocumentType> Types, string PasswordHash, List<string> Files);

    private async Task<Kit> LoadKitAsync(List<string> files)
    {
        var today = clock.Today;
        if (!await db.Holidays.AnyAsync())
            foreach (var (month, day, name) in new[] { (2, 21, "International Mother Language Day"), (3, 26, "Independence Day"), (12, 16, "Victory Day") })
            {
                // Only days still ahead, so attendance already recorded keeps its meaning.
                var date = new DateOnly(today.Year, month, day);
                db.Holidays.Add(new Holiday { Date = date > today ? date : date.AddYears(1), Name = name });
            }

        // At a rate of 0 no honorarium can be paid, so there would be nothing to try.
        var ssPolicy = await db.SoftSkillPolicies.OrderBy(p => p.Id).FirstAsync();
        if (ssPolicy is { TrainerRatePerSession: 0, CoordinatorRatePerUniversityGroup: 0, ExpertRatePerVisit: 0 })
            (ssPolicy.TrainerRatePerSession, ssPolicy.CoordinatorRatePerUniversityGroup, ssPolicy.ExpertRatePerVisit) = (2000, 5000, 3000);
        await db.SaveChangesAsync();

        var policy = await db.InternshipPolicies.OrderBy(p => p.Id).FirstAsync();
        var calendar = WorkCalendar.From(policy, await db.Holidays.Select(h => h.Date).ToListAsync());
        var admin = await EnsureAdminAsync();
        return new Kit(
            today, admin,
            await EnsureUserAsync("monitor@nexus.demo", "Prof. Dr. Rafiqul Islam", Roles.Monitor, "Professor, Institute of Business Administration (expert)"),
            [
                await EnsureUserAsync("mentor@nexus.demo", "Dr. Mahfuza Khatun", Roles.Mentor, "Deputy Director, Research"),
                await EnsureUserAsync("shahidul.alam@nexus.demo", "Shahidul Alam", Roles.Mentor, "Senior System Analyst"),
            ],
            await db.Departments.Where(d => d.IsActive).OrderBy(d => d.SortOrder).ToListAsync(),
            new PolicySnapshot(policy, await db.EvaluationCriteria.ToListAsync(), await db.GradeBands.ToListAsync(), calendar),
            new SoftSkillSnapshot(ssPolicy, await db.SoftSkillTopics.Where(t => t.IsActive).OrderBy(t => t.AssessmentNo).ThenBy(t => t.SortOrder).ToListAsync(),
                await db.SoftSkillGradeBands.ToListAsync(), calendar),
            await db.DocumentTypes.ToDictionaryAsync(t => t.Code), users.PasswordHasher.HashPassword(admin, Password), files);
    }

    private async Task SeedInstitutionAsync(Kit k, University university, string prefix, string registrarEmail, string[] lastNames, string[] trainerNames)
    {
        var registrar = await users.FindByEmailAsync(registrarEmail);

        // The registrar approved every paid row two hours before paying it.
        void PaidInTwoSteps(IPaymentRecord row, int amount, DateTime paidAt)
        {
            if (registrar is not null) PayoutRules.Approve(row, amount, registrar.Id, registrar.FullName, paidAt.AddHours(-2));
        }
        string[] first =
        [
            "Ayman", "Nusrat", "Tanvir", "Sadia", "Rafi", "Mim", "Imran", "Farzana", "Sakib", "Jannat", "Mehedi", "Tania", "Arafat", "Sumaiya", "Nayeem",
            "Lamia", "Fahim", "Riya", "Zahid", "Tasnim", "Shakil", "Maliha", "Rifat", "Sabrina", "Ashik", "Nabila", "Rakib", "Afsana", "Touhid", "Mahi",
            "Asif", "Sanjida", "Habib", "Ishrat", "Munna", "Keya", "Siam", "Orin", "Tuhin", "Bristy", "Parvez", "Rumana", "Yasin",
        ];
        var next = 0;

        async Task<User> Student(int year, bool verified = true)
        {
            var i = next++;
            var user = await DemoUserAsync(k, $"{prefix}.student{i + 1:D2}@nexus.demo", $"{first[i]} {lastNames[i % lastNames.Length]}", Roles.Student, null, registrar?.Id);
            string[] programmes = year >= 4
                ? ["BSc in Computer Science and Engineering", "BSc in Statistics", "Bachelor of Business Administration", "BSS in Public Administration"]
                : ["BA in English", "BSS in Economics", "BSc in Physics", "BSS in Sociology"];
            db.StudentProfiles.Add(new StudentProfile { UserId = user.Id, IdentityVerified = verified });
            db.Educations.Add(new Education
            {
                UserId = user.Id, Level = EducationLevel.Bachelor, Institution = university.Name, UniversityId = university.Id,
                Programme = programmes[i % programmes.Length], Status = EducationStatus.Studying, CurrentYear = year, IsMain = true,
            });
            return user;
        }

        async Task<List<User>> Students(int count, int year)
        {
            var list = new List<User>();
            for (var i = 0; i < count; i++) list.Add(await Student(year));
            return list;
        }

        // The numbers of these accounts are listed in the README; new ones go at the end.
        await SeedInternshipsAsync(k, university, registrar, PaidInTwoSteps,
            completed: await Students(4, 4), running: await Students(6, 4), selection: await Students(4, 4), open: await Students(4, 4));
        await SeedSoftSkillsAsync(k, university, registrar, PaidInTwoSteps, prefix, trainerNames,
            completed: await Students(5, 2), running: await Students(6, 1), selection: await Students(4, 2), open: await Students(3, 1));

        // Ready to be assigned to a batch: two for each programme.
        foreach (var u in await Students(2, 4)) await DocumentsAsync(k, u, InternshipDocuments, DocumentStatus.Verified, registrar);
        foreach (var u in await Students(2, 2)) await DocumentsAsync(k, u, SoftSkillDocuments, DocumentStatus.Verified, registrar);

        // The verification queue: two waiting, one sent back.
        await DocumentsAsync(k, await Student(4, verified: false), InternshipDocuments, DocumentStatus.Submitted, null, university.Id);
        await DocumentsAsync(k, await Student(1, verified: false), SoftSkillDocuments, DocumentStatus.Submitted, null, university.Id);
        await DocumentsAsync(k, await Student(2, verified: false), ["NID"], DocumentStatus.Rejected, registrar, note: "The picture is not clear. Upload it again.");
        await db.SaveChangesAsync();
    }

    // ---------- UGC Internship ----------

    private async Task SeedInternshipsAsync(Kit k, University university, User? registrar, Action<IPaymentRecord, int, DateTime> approve, List<User> completed, List<User> running, List<User> selection, List<User> open)
    {
        var today = k.Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        const int Months = 4;

        async Task<InternshipBatch> Batch(string name, BatchStatus status, DateOnly from, DateOnly to, DateOnly start, int seats, decimal allowance)
        {
            var code = await FreeCodeAsync($"UGC-INT-{start.Year}-U{university.Id}-B", c => db.InternshipBatches.AnyAsync(b => b.Code == c));
            var b = new InternshipBatch
            {
                Code = code, Name = $"{university.ShortName} {name}", Year = start.Year, Status = status, Capacity = seats, DurationMonths = Months, MonthlyAllowance = allowance,
                ApplyFrom = from, ApplyTo = to, StartDate = start, InstitutionId = university.Id, Note = "Demo data", CreatedAt = At(from.AddDays(-5)),
            };
            db.InternshipBatches.Add(b);
            await db.SaveChangesAsync();
            return b;
        }

        async Task<InternshipApplication> App(InternshipBatch b, User student, int n, int? score, params (ApplicationStatus Status, DateOnly On, string? Note)[] steps)
        {
            var applied = b.ApplyFrom.AddDays(1 + n);
            var app = new InternshipApplication
            {
                BatchId = b.Id, StudentId = student.Id, Status = steps.Length > 0 ? steps[^1].Status : ApplicationStatus.Submitted, AppliedAt = At(applied),
                Statement = "I want to learn how the national higher-education regulator works and to use what I have studied in real office work.",
                Basis = "cl.7 (ক)", Documents = string.Join(",", InternshipDocuments), CreatedAt = At(applied), CreatedById = student.Id,
                ExamMode = score is null ? null : ExamMode.Written, ExamDate = score is null ? null : b.ApplyTo.AddDays(3), ExamScore = score,
            };
            for (var i = 0; i < Math.Min(2, k.Departments.Count); i++)
                app.PreferredDepartments.Add(new ApplicationPreferredDepartment { DepartmentId = k.Departments[(n + i) % k.Departments.Count].Id, Rank = i + 1 });
            app.History.Add(new ApplicationStatusHistory { Status = ApplicationStatus.Submitted, At = At(applied), ById = student.Id, ByName = student.FullName, Note = "Application submitted" });
            foreach (var s in steps)
                app.History.Add(new ApplicationStatusHistory { Status = s.Status, At = At(s.On), ById = registrar?.Id, ByName = registrar?.FullName, Note = s.Note });
            db.InternshipApplications.Add(app);
            await db.SaveChangesAsync();
            await AttachAsync(Modules.Internship, app.Id, await DocumentsAsync(k, student, InternshipDocuments, DocumentStatus.Verified, registrar));
            return app;
        }

        (ApplicationStatus, DateOnly, string?)[] Placed(InternshipBatch b, string department) =>
        [
            (ApplicationStatus.Shortlisted, b.ApplyTo.AddDays(1), null), (ApplicationStatus.Selected, b.ApplyTo.AddDays(6), null),
            (ApplicationStatus.Active, b.StartDate, $"Placed in {department}"),
        ];

        Internship Place(InternshipApplication app, InternshipBatch b, int n, Func<int, bool> absent)
        {
            var department = k.Departments[n % k.Departments.Count];
            var mentor = k.Mentors[n % k.Mentors.Count];
            var it = new Internship
            {
                ApplicationId = app.Id, DepartmentId = department.Id, MentorId = mentor.Id, StartDate = b.StartDate, EndDate = InternshipRules.EndDateFor(b.StartDate, Months),
                Tasks = "Data entry, document preparation, analysis and weekly reporting as assigned by the supervisor.",
            };
            it.Placements.Add(new InternshipPlacement { DepartmentId = department.Id, MentorId = mentor.Id, From = b.StartDate, Note = "Initial placement" });
            var days = InternshipRules.ClosedDays(it, today, k.Internship.Calendar);
            for (var i = 0; i < days.Count; i++)
            {
                if (absent(i)) continue; // no record: an unapproved absence
                it.Attendance.Add(i % 23 == 11
                    ? new AttendanceRecord { Date = days[i], Status = AttendanceStatus.Leave, Approved = true, Reason = "Family event", DecidedById = registrar?.Id }
                    : new AttendanceRecord { Date = days[i], Status = AttendanceStatus.Present, CheckIn = new TimeOnly(9, i * 7 % 20), CheckOut = new TimeOnly(17, i * 5 % 45) });
            }
            app.Internship = it;
            return it;
        }

        // stage: 0 not submitted, 1 waiting for evaluation, 2 waiting for approval, 3 paid
        void Bill(Internship it, decimal allowance, User student, string key, int stage)
        {
            if (stage == 0) return;
            var last = DateOnly.ParseExact(key + "-01", "yyyy-MM-dd").AddMonths(1).AddDays(-1);
            var bill = new AllowanceBill
            {
                Month = key, SubmittedAt = At(Earlier(last, today)),
                Report = "Entered and checked records, prepared two summaries for the department and helped with the monthly progress report.",
            };
            it.Bills.Add(bill);
            if (stage == 1) return;
            var mentor = k.Mentors.First(m => m.Id == it.MentorId);
            (bill.AttendanceScore, bill.ConductScore, bill.DisciplineScore, bill.WorkSkillScore, bill.Score) = (21, 22, 21, 20, 84);
            bill.EvaluationNote = "Good work this month.";
            bill.EvaluatedAt = At(Earlier(last.AddDays(2), today));
            (bill.EvaluatedById, bill.EvaluatedByName) = (mentor.Id, mentor.FullName);
            bill.AbsentDays = InternshipRules.MonthlyBills(it, allowance, today, k.Internship).First(v => v.Month == key).Attendance.Unapproved;
            if (stage == 2) return;
            bill.MonthlyAllowance = allowance;
            bill.PaidAmount = InternshipRules.MonthlyBills(it, allowance, today, k.Internship).First(v => v.Month == key).Net;
            bill.PaidAt = At(Earlier(last.AddDays(4), today));
            (bill.PaidById, bill.PaidByName) = (registrar?.Id, registrar?.FullName);
            approve(bill, bill.PaidAmount ?? 0, bill.PaidAt.Value);
            bill.SlipNumber = AllowanceBill.SlipNumberFor(it.Id, key);
            PayoutRules.Apply(bill, Account(student), $"DEMO-A{it.Id}-{key}", null);
        }

        // ---- completed: two certified, one below the attendance rule, one waiting for the certificate ----
        var done = await Batch("Internship: completed", BatchStatus.Completed, month.AddMonths(-7), month.AddMonths(-7).AddDays(20), month.AddMonths(-6), 10, 20000);
        for (var n = 0; n < completed.Count; n++)
        {
            var student = completed[n];
            var end = InternshipRules.EndDateFor(done.StartDate, Months);
            var app = await App(done, student, n, 72 + 5 * n, [.. Placed(done, k.Departments[n % k.Departments.Count].Name), (ApplicationStatus.Completed, end, "Internship period finished")]);
            var poor = n == 2;
            var it = Place(app, done, n, i => poor ? i % 4 == 0 : i % 19 == 5);
            it.Report = new InternshipReport
            {
                Text = "Over four months I worked on record keeping, data analysis and reporting. I learned how university proposals are received, checked and answered.",
                SubmittedAt = At(end.AddDays(3)), Status = ReportStatus.Accepted, ReviewNote = "Clear and complete.", ReviewedById = it.MentorId, ReviewedAt = At(end.AddDays(5)),
            };
            var evaluation = new InternshipEvaluation { Recommendation = "Reliable and quick to learn; recommended for the certificate.", EvaluatorId = it.MentorId, EvaluatedAt = At(end.AddDays(6)) };
            foreach (var c in k.Internship.Criteria) evaluation.Scores.Add(new EvaluationScore { CriterionId = c.Id, Score = c.MaxScore * (90 - 4 * n) / 100 });
            evaluation.Total = evaluation.Scores.Sum(s => s.Score);
            it.Evaluation = evaluation;
            await PayoutAccountAsync(student);
            await db.SaveChangesAsync();

            var months = InternshipRules.MonthsInRange(it.StartDate, it.EndDate);
            foreach (var key in months) Bill(it, done.MonthlyAllowance, student, key, n == 3 && key == months[^1] ? 2 : 3);
            if (n < 3)
            {
                var outcome = InternshipRules.ComputeOutcome(it, today, k.Internship);
                var issued = end.AddDays(10);
                if (outcome.Certifiable)
                {
                    it.CertificateNumber = InternshipRules.CertificateNumber(done.Code, n + 1);
                    it.CertificateGrade = outcome.Grade;
                    it.CertificateIssuedAt = At(issued);
                }
                else
                {
                    it.OutcomeResult = ApplicationStatus.NotCertified.Label();
                    it.OutcomeReasons = string.Join('\n', outcome.Reasons);
                }
                app.Status = outcome.Certifiable ? ApplicationStatus.Certified : ApplicationStatus.NotCertified;
                app.History.Add(new ApplicationStatusHistory
                {
                    Status = app.Status, At = At(issued), ById = registrar?.Id, ByName = registrar?.FullName,
                    Note = outcome.Certifiable ? $"Grade: {outcome.Grade}" : string.Join(' ', outcome.Reasons),
                });
            }
            await db.SaveChangesAsync();
        }

        // ---- running: two months over, each intern at a different point; the last one was terminated ----
        var now = await Batch("Internship: running", BatchStatus.Running, month.AddMonths(-3), month.AddMonths(-3).AddDays(20), month.AddMonths(-2), 10, 15000);
        (int First, int Second)[] bills = [(3, 2), (3, 1), (2, 1), (1, 0), (0, 0), (3, 0)];
        for (var n = 0; n < running.Count; n++)
        {
            var student = running[n];
            var app = await App(now, student, n, 70 + 4 * n, Placed(now, k.Departments[n % k.Departments.Count].Name));
            var it = Place(app, now, n, i => n == 3 ? i % 4 == 1 : (i + n) % 17 == 5);
            await PayoutAccountAsync(student);
            await db.SaveChangesAsync();
            Bill(it, now.MonthlyAllowance, student, InternshipRules.MonthKey(month.AddMonths(-2)), bills[n].First);
            Bill(it, now.MonthlyAllowance, student, InternshipRules.MonthKey(month.AddMonths(-1)), bills[n].Second);
            if (n < 2)
                it.Attendance.Add(new AttendanceRecord
                {
                    Date = InternshipRules.AddWorkingDays(today, n + 1, k.Internship.Calendar), Status = AttendanceStatus.LeaveRequested,
                    Reason = n == 0 ? "Semester final exam" : "Doctor's appointment",
                });
            if (n == running.Count - 1)
            {
                const string Reason = "Absent without notice for a long time.";
                it.OutcomeResult = ApplicationStatus.Terminated.Label();
                it.OutcomeReasons = Reason;
                app.Status = ApplicationStatus.Terminated;
                app.History.Add(new ApplicationStatusHistory { Status = app.Status, At = At(today.AddDays(-3)), ById = registrar?.Id, ByName = registrar?.FullName, Note = Reason });
            }
            await db.SaveChangesAsync();
        }

        // ---- selection: to place, to select, to decide ----
        var choosing = await Batch("Internship: selection", BatchStatus.Selection, today.AddDays(-30), today.AddDays(-6), today.AddDays(14), 15, 15000);
        var shortlisted = (ApplicationStatus.Shortlisted, choosing.ApplyTo.AddDays(1), (string?)null);
        await App(choosing, selection[0], 0, 82, shortlisted, (ApplicationStatus.Selected, today.AddDays(-1), null));
        await App(choosing, selection[1], 1, 78, shortlisted, (ApplicationStatus.Selected, today.AddDays(-1), null));
        await App(choosing, selection[2], 2, 74, shortlisted);
        await App(choosing, selection[3], 3, 61, shortlisted, (ApplicationStatus.Waitlisted, today.AddDays(-1), null));

        // ---- applications open: to screen ----
        var opened = await Batch("Internship: applications open", BatchStatus.ApplicationsOpen, today.AddDays(-10), today.AddDays(20), today.AddDays(45), 20, 18000);
        var newest = await App(opened, open[0], 0, null);
        await App(opened, open[1], 1, null);
        await App(opened, open[2], 2, null, (ApplicationStatus.Shortlisted, today.AddDays(-2), "Invited to the written test"));
        var rejected = await App(opened, open[3], 3, null, (ApplicationStatus.Rejected, today.AddDays(-2), "The statement does not say what you want to learn."));
        rejected.RejectionReason = "The statement does not say what you want to learn.";

        await Batch("Internship: draft", BatchStatus.Draft, today.AddDays(30), today.AddDays(60), today.AddDays(75), 20, 20000);

        Notify(registrar, "New internship application", $"{open[0].FullName} applied to {opened.Name}.", Links.InternshipApplication(newest.Id));
        await db.SaveChangesAsync();
    }

    // ---------- UGC Soft Skill Training ----------

    private async Task SeedSoftSkillsAsync(Kit k, University university, User? registrar, Action<IPaymentRecord, int, DateTime> approve, string prefix, string[] trainerNames,
        List<User> completed, List<User> running, List<User> selection, List<User> open)
    {
        var today = k.Today;
        var month = new DateOnly(today.Year, today.Month, 1);
        var policy = k.SoftSkill.Policy;

        // ---- trainers: two who can teach, one without the ToT, one waiting for a decision ----
        async Task<User> Trainer(int n, string name, TrainerStatus status, bool tot)
        {
            var user = await DemoUserAsync(k, $"{prefix}.trainer{n}@nexus.demo", name, Roles.Trainer, n == 3 ? "Lecturer" : "Associate Professor", null);
            db.TrainerProfiles.Add(new TrainerProfile { UserId = user.Id, UniversityId = university.Id, AcademicDepartment = n == 1 ? "Department of English" : "Department of Management", EmployeeId = $"T-10{n}" });
            var applied = month.AddMonths(-7).AddDays(n);
            var reg = new SoftSkillTrainer
            {
                UserId = user.Id, UniversityId = university.Id, Status = status, Statement = "I have taught communication and presentation courses for eight years and run student workshops.",
                AppliedAt = At(status == TrainerStatus.Submitted ? today.AddDays(-2) : applied),
                DecidedAt = status == TrainerStatus.Submitted ? null : At(applied.AddDays(3)), DecidedById = status == TrainerStatus.Submitted ? null : registrar?.Id,
                TotCompleted = tot, TotCompletedOn = tot ? applied.AddDays(12) : null, TotReference = tot ? $"UGC-TOT-DEMO-{prefix.ToUpperInvariant()}{n}" : null,
            };
            db.SoftSkillTrainers.Add(reg);
            await PayoutAccountAsync(user);
            await db.SaveChangesAsync();
            await AttachAsync(Modules.SoftSkillTrainer, reg.Id, await DocumentsAsync(k, user, TrainerDocuments, DocumentStatus.Verified, k.Admin));
            return user;
        }
        var lead = await Trainer(1, trainerNames[0], TrainerStatus.Approved, tot: true);
        var second = await Trainer(2, trainerNames[1], TrainerStatus.Approved, tot: true);
        await Trainer(3, trainerNames[2], TrainerStatus.Submitted, tot: false);
        await Trainer(4, $"Dr. Nilufar {(prefix == "du" ? "Yasmin" : "Begum")}", TrainerStatus.Approved, tot: false);
        await PayoutAccountAsync(k.Monitor);

        async Task<(SoftSkillBatch Batch, SoftSkillUniversityGroup Group)> Batch(string name, BatchStatus status, DateOnly from, DateOnly to, DateOnly start, int seats, decimal stipend)
        {
            var code = await FreeCodeAsync($"UGC-SSK-{start.Year}-U{university.Id}-B", c => db.SoftSkillBatches.AnyAsync(b => b.Code == c));
            var b = new SoftSkillBatch
            {
                Code = code, Name = $"{university.ShortName} {name}", Year = start.Year, Status = status, ApplyFrom = from, ApplyTo = to, StartDate = start,
                EndDate = InternshipRules.EndDateFor(start, policy.DurationMonths), MonthlyStipend = stipend, InstitutionId = university.Id, Note = "Demo data", CreatedAt = At(from.AddDays(-5)),
            };
            var group = new SoftSkillUniversityGroup { UniversityId = university.Id, Capacity = seats, CoordinatorId = status == BatchStatus.Draft ? null : lead.Id, Venue = "TSC Seminar Room" };
            b.UniversityGroups.Add(group);
            db.SoftSkillBatches.Add(b);
            await db.SaveChangesAsync();
            return (b, group);
        }

        async Task<SoftSkillApplication> App((SoftSkillBatch Batch, SoftSkillUniversityGroup Group) b, User student, int n, int year, int? score, params (ApplicationStatus Status, DateOnly On)[] steps)
        {
            var applied = b.Batch.ApplyFrom.AddDays(1 + n);
            var app = new SoftSkillApplication
            {
                BatchId = b.Batch.Id, UniversityGroupId = b.Group.Id, StudentId = student.Id, Status = steps.Length > 0 ? steps[^1].Status : ApplicationStatus.Submitted,
                AppliedAt = At(applied), Statement = "I want to speak and present with confidence, and learn to work in a team before I look for a job.",
                Basis = $"Year {year}, {university.Name}", Documents = string.Join(",", SoftSkillDocuments), ScreeningScore = score, CreatedAt = At(applied), CreatedById = student.Id,
            };
            app.History.Add(new SoftSkillApplicationHistory { Status = ApplicationStatus.Submitted, At = At(applied), ById = student.Id, ByName = student.FullName, Note = "Application submitted" });
            foreach (var s in steps)
                app.History.Add(new SoftSkillApplicationHistory { Status = s.Status, At = At(s.On), ById = registrar?.Id, ByName = registrar?.FullName });
            if (SoftSkillRules.TraineeStatuses.Contains(app.Status)) app.Trainee = new SoftSkillTrainee { UniversityGroupId = b.Group.Id };
            db.SoftSkillApplications.Add(app);
            await db.SaveChangesAsync();
            await AttachAsync(Modules.SoftSkill, app.Id, await DocumentsAsync(k, student, SoftSkillDocuments, DocumentStatus.Verified, registrar));
            return app;
        }

        // The whole plan of a batch: 4-hour sessions, spread evenly over the training.
        async Task<List<SoftSkillSession>> Sessions((SoftSkillBatch Batch, SoftSkillUniversityGroup Group) b)
        {
            var plan = k.SoftSkill.Topics.SelectMany(t => Enumerable.Range(0, Math.Max(1, t.Hours / 4)).Select(_ => t)).ToList();
            var length = b.Batch.EndDate.DayNumber - b.Batch.StartDate.DayNumber - 7;
            var sessions = new List<SoftSkillSession>();
            for (var i = 0; i < plan.Count; i++)
            {
                var date = b.Batch.StartDate.AddDays(length * i / plan.Count);
                while (!k.SoftSkill.Calendar.IsWorkingDay(date)) date = date.AddDays(1);
                sessions.Add(new SoftSkillSession
                {
                    UniversityGroupId = b.Group.Id, Topic = plan[i], TrainerId = i % 2 == 0 ? lead.Id : second.Id, Date = date,
                    StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(14, 0), Status = date < today ? SessionStatus.Held : SessionStatus.Scheduled,
                });
            }
            // One session today, so there is attendance to take.
            if (sessions.FirstOrDefault(s => s.Date >= today) is { } upcoming) upcoming.Date = today;
            db.SoftSkillSessions.AddRange(sessions);
            await db.SaveChangesAsync();
            return sessions;
        }

        void Attend(SoftSkillSession s, SoftSkillTrainee t, bool present, int late) => s.Attendance.Add(new SoftSkillAttendance
        {
            TraineeId = t.Id, Status = present ? AttendanceStatus.Present : AttendanceStatus.Absent,
            CheckIn = present ? s.StartTime.AddMinutes(late) : null, CheckOut = present ? s.EndTime : null, MarkedById = s.TrainerId, MarkedAt = At(s.Date),
        });

        async Task<SoftSkillAssessment> Assess((SoftSkillBatch Batch, SoftSkillUniversityGroup Group) b, int no, DateOnly date, List<SoftSkillTrainee> trainees, Func<int, (int? Marks, bool Absent)> result)
        {
            var a = new SoftSkillAssessment { UniversityGroupId = b.Group.Id, No = no, Date = date, MaxMarks = policy.AssessmentMaxMarks, PassMarks = policy.AssessmentPassMarks };
            for (var n = 0; n < trainees.Count; n++)
            {
                var (marks, absent) = result(n);
                a.Results.Add(new SoftSkillAssessmentResult
                {
                    TraineeId = trainees[n].Id, Marks = marks is { } m ? m * policy.AssessmentMaxMarks / 100m : null, Absent = absent, EnteredById = lead.Id, EnteredAt = At(date),
                });
            }
            db.SoftSkillAssessments.Add(a);
            await db.SaveChangesAsync();
            return a;
        }

        void PayStipend(SoftSkillBatch b, SoftSkillTrainee t, User student, int no, DateOnly on)
        {
            var row = new SoftSkillStipend
            {
                AssessmentNo = no, PaidAt = At(on), PaidById = registrar?.Id, PaidByName = registrar?.FullName, PaidAmount = (int)b.MonthlyStipend,
                SlipNumber = SoftSkillStipend.SlipNumberFor(b.Year, t.Id, no),
            };
            PayoutRules.Apply(row, Account(student), $"DEMO-S{t.Id}-{no}", null);
            approve(row, (int)b.MonthlyStipend, At(on));
            t.Stipends.Add(row);
        }

        void PayHonorarium(HonorariumKind kind, long source, User person, long groupId, decimal amount, DateOnly on)
        {
            if (amount <= 0) return;
            var row = new SoftSkillHonorarium
            {
                Kind = kind, SourceId = source, PersonId = person.Id, UniversityGroupId = groupId, Amount = (int)amount, PaidAt = At(on),
                PaidById = registrar?.Id, PaidByName = registrar?.FullName, SlipNumber = SoftSkillHonorarium.SlipNumberFor(kind, source),
            };
            PayoutRules.Apply(row, Account(person), $"DEMO-H{(int)kind}-{source}", null);
            approve(row, (int)amount, At(on));
            db.SoftSkillHonoraria.Add(row);
        }

        // ---- completed: two certified, one below standard, one waiting for the certificate, one report to review ----
        var ended = month.AddMonths(-1).AddDays(-1);
        while (InternshipRules.AddWorkingDays(ended, policy.ReportWorkingDays, k.SoftSkill.Calendar) >= today) ended = ended.AddMonths(-1);
        var began = new DateOnly(ended.Year, ended.Month, 1).AddMonths(1 - policy.DurationMonths);
        var done = await Batch("Soft Skill: completed", BatchStatus.Completed, began.AddDays(-40), began.AddDays(-15), began, 20, 5000);
        var end = done.Batch.EndDate;
        var trainees = new List<SoftSkillTrainee>();
        for (var n = 0; n < completed.Count; n++)
        {
            var app = await App(done, completed[n], n, 2, 65 + 5 * n, (ApplicationStatus.Shortlisted, began.AddDays(-13)), (ApplicationStatus.Selected, began.AddDays(-8)),
                (ApplicationStatus.Active, began), (ApplicationStatus.Completed, end));
            await PayoutAccountAsync(completed[n]);
            trainees.Add(app.Trainee!);
        }
        var sessions = await Sessions(done);
        for (var i = 0; i < sessions.Count; i++)
            for (var n = 0; n < trainees.Count; n++)
                Attend(sessions[i], trainees[n], present: n == 2 ? i % 3 != 1 : i != 2 + n, late: (i + n) % 8);
        int[] average = [92, 84, 58, 76, 81];
        for (var no = 1; no <= SoftSkillRules.AssessmentCount; no++)
        {
            var date = Earlier(sessions.Where(s => s.Topic.AssessmentNo == no).Select(s => s.Date).DefaultIfEmpty(end).Max().AddDays(2), end);
            await Assess(done, no, date, trainees, n => (average[n] + no - 2, false));
            for (var n = 0; n < trainees.Count; n++)
                if (n < 3 || no < SoftSkillRules.AssessmentCount) PayStipend(done.Batch, trainees[n], completed[n], no, date.AddDays(4));
        }
        for (var n = 0; n < trainees.Count; n++)
            trainees[n].Report = new SoftSkillLearningReport
            {
                Type = n == 1 ? LearningReportType.MiniProject : LearningReportType.Report, Title = n == 1 ? "A CV clinic for first-year students" : "What the training changed for me",
                Text = "The sessions on communication and problem solving helped me most. I presented in front of a class for the first time, led a small team and learned to use AI tools with care.",
                SubmittedAt = At(end.AddDays(3 + n)), Status = n == 4 ? ReportStatus.Submitted : ReportStatus.Accepted,
                ReviewedById = n == 4 ? null : lead.Id, ReviewedAt = n == 4 ? null : At(end.AddDays(9)), ReviewNote = n == 4 ? null : "Well written.",
            };
        done.Group.FinalReport = "All planned sessions were held. Trainees took part actively, and group work and presentations improved clearly from the first month to the third.";
        done.Group.FinalRecommendation = "Give more time to the sessions on AI tools and freelancing, and keep groups below thirty.";
        (done.Group.FinalReportAt, done.Group.FinalReportById) = (At(end.AddDays(10)), lead.Id);
        var visited = new SoftSkillMonitoringVisit
        {
            UniversityGroupId = done.Group.Id, MonitorId = k.Monitor.Id, SessionId = sessions[3].Id, PlannedOn = sessions[3].Date, Status = VisitStatus.Submitted, Purpose = "Mid-term check",
            VisitedOn = sessions[3].Date, DeliveryRating = 4, EngagementRating = 5, AttendanceRating = 4, FacilitiesRating = 3, SubmittedAt = At(sessions[3].Date.AddDays(1)),
            Findings = "The trainer explained with examples and every trainee took part. Attendance was recorded on time. The projector was weak.", Recommendations = "Arrange a better projector and more seats.",
        };
        db.SoftSkillMonitoringVisits.Add(visited);
        await db.SaveChangesAsync();

        // Honoraria: the first half of the sessions and the coordinator are paid; the rest and the monitor are due.
        foreach (var s in sessions.Take(sessions.Count / 2))
            PayHonorarium(HonorariumKind.Session, s.Id, s.TrainerId == lead.Id ? lead : second, done.Group.Id, policy.TrainerRatePerSession, s.Date.AddDays(7));
        PayHonorarium(HonorariumKind.Coordination, done.Group.Id, lead, done.Group.Id, policy.CoordinatorRatePerUniversityGroup, end.AddDays(12));

        for (var n = 0; n < 3; n++)
        {
            var t = trainees[n];
            var outcome = SoftSkillRules.Outcome(t, done.Group, today, k.SoftSkill);
            t.AverageScore = outcome.Average;
            if (outcome.Certifiable)
            {
                t.CertificateNumber = SoftSkillRules.CertificateNumberFor(done.Batch.Year, t.Id);
                t.CertificateGrade = outcome.Grade;
                t.CertificateIssuedAt = At(end.AddDays(14));
            }
            else t.OutcomeReasons = string.Join('\n', outcome.Reasons);
            t.Application.Status = outcome.Certifiable ? ApplicationStatus.Certified : ApplicationStatus.NotCertified;
            t.Application.History.Add(new SoftSkillApplicationHistory
            {
                Status = t.Application.Status, At = At(end.AddDays(14)), ById = registrar?.Id, ByName = registrar?.FullName,
                Note = outcome.Certifiable ? $"Certificate {t.CertificateNumber}, {outcome.Grade}" : outcome.Reasons.FirstOrDefault(),
            });
        }
        await db.SaveChangesAsync();

        // ---- running: halfway; the first assessment is done ----
        var start = today.AddDays(-45);
        var now = await Batch("Soft Skill: running", BatchStatus.Running, start.AddDays(-40), start.AddDays(-15), start, 20, 6000);
        trainees = [];
        for (var n = 0; n < running.Count; n++)
        {
            var app = await App(now, running[n], n, 1, 60 + 5 * n, (ApplicationStatus.Shortlisted, start.AddDays(-13)), (ApplicationStatus.Selected, start.AddDays(-8)), (ApplicationStatus.Active, start));
            await PayoutAccountAsync(running[n]);
            trainees.Add(app.Trainee!);
        }
        sessions = await Sessions(now);
        var held = sessions.Where(s => s.Status == SessionStatus.Held).ToList();
        for (var i = 0; i < held.Count; i++)
            for (var n = 0; n < trainees.Count; n++) Attend(held[i], trainees[n], present: (i + n) % 6 != 5, late: (i * 3 + n) % 12);
        var ahead = sessions.Where(s => s.Date > today).ToList();
        for (var n = 0; n < Math.Min(2, ahead.Count); n++)
            ahead[n].Attendance.Add(new SoftSkillAttendance
            {
                TraineeId = trainees[n].Id, Status = AttendanceStatus.LeaveRequested, ReasonType = n == 0 ? LeaveReasonType.Health : LeaveReasonType.Other,
                Reason = n == 0 ? "I have a hospital appointment that day." : "My class test is at the same time.",
            });
        var firstDate = Earlier(sessions.Where(s => s.Topic.AssessmentNo == 1).Select(s => s.Date).DefaultIfEmpty(start).Max().AddDays(2), today.AddDays(-1));
        int?[] marks = [88, 74, 66, 91, 38, null];
        await Assess(now, 1, firstDate, trainees, n => (marks[n], marks[n] is null));
        PayStipend(now.Batch, trainees[0], running[0], 1, Earlier(firstDate.AddDays(4), today));
        trainees[1].Stipends.Add(new SoftSkillStipend { AssessmentNo = 1, WithheldReason = "Conduct is being checked.", WithheldAt = At(Earlier(firstDate.AddDays(4), today)), WithheldById = registrar?.Id });
        if (ahead.Count > 0)
            db.SoftSkillMonitoringVisits.Add(new SoftSkillMonitoringVisit { UniversityGroupId = now.Group.Id, MonitorId = k.Monitor.Id, SessionId = ahead[0].Id, PlannedOn = ahead[0].Date, Purpose = "See a class and the attendance register" });
        db.SoftSkillMonitoringVisits.Add(new SoftSkillMonitoringVisit { UniversityGroupId = now.Group.Id, MonitorId = k.Monitor.Id, PlannedOn = today, Purpose = "Check the venue" });

        // ---- selection and applications open ----
        var choosing = await Batch("Soft Skill: selection", BatchStatus.Selection, today.AddDays(-30), today.AddDays(-6), today.AddDays(10), 25, 6000);
        var shortlisted = (ApplicationStatus.Shortlisted, today.AddDays(-5));
        await App(choosing, selection[0], 0, 2, 81, shortlisted, (ApplicationStatus.Selected, today.AddDays(-1)));
        await App(choosing, selection[1], 1, 2, 77, shortlisted, (ApplicationStatus.Selected, today.AddDays(-1)));
        await App(choosing, selection[2], 2, 2, 70, shortlisted);
        await App(choosing, selection[3], 3, 2, 55, shortlisted, (ApplicationStatus.Waitlisted, today.AddDays(-1)));

        var opened = await Batch("Soft Skill: applications open", BatchStatus.ApplicationsOpen, today.AddDays(-10), today.AddDays(20), today.AddDays(40), 30, 7000);
        await App(opened, open[0], 0, 1, null);
        await App(opened, open[1], 1, 1, null);
        await App(opened, open[2], 2, 1, null, (ApplicationStatus.Shortlisted, today.AddDays(-2)));

        await Batch("Soft Skill: draft", BatchStatus.Draft, today.AddDays(30), today.AddDays(55), today.AddDays(70), 30, 5000);

        Notify(registrar, "New Soft Skill application", $"{open[0].FullName} applied to {opened.Batch.Name}.", $"{Links.SoftSkillManage}?tab=applications");
        Notify(registrar, "A teacher wants to be a trainer", $"{trainerNames[2]} registered as a trainer.", $"{Links.SoftSkillManage}?tab=trainers");
        Notify(k.Monitor, "Monitoring visit planned", $"{now.Batch.Name}: visit planned for {today:dd MMM yyyy}.", Links.SoftSkillMonitoring);
        await db.SaveChangesAsync();
    }

    // ---------- helpers ----------

    private async Task<User> DemoUserAsync(Kit k, string email, string name, string role, string? designation, long? createdById)
    {
        // One hash for every account: hashing each password separately would make the first start slow.
        var user = new User
        {
            UserName = email, Email = email, EmailConfirmed = true, FullName = name, Designation = designation, CreatedAt = clock.UtcNow, CreatedById = createdById, PasswordHash = k.PasswordHash,
        };
        var result = await users.CreateAsync(user);
        if (!result.Succeeded) throw new InvalidOperationException($"Seeding {email} failed: {string.Join(" ", result.Errors.Select(e => e.Description))}");
        await users.AddToRoleAsync(user, role);
        return user;
    }

    /// <summary>The person's documents, each with its own small sample file.</summary>
    private async Task<List<UserDocument>> DocumentsAsync(Kit k, User user, string[] codes, DocumentStatus status, User? reviewer, long? reviewerInstitutionId = null, string? note = null)
    {
        var list = new List<UserDocument>();
        foreach (var code in codes)
        {
            if (!k.Types.TryGetValue(code, out var type)) continue;
            var photo = code == "PHOTO";
            var extension = photo ? ".png" : ".pdf";
            var bytes = photo ? Convert.FromBase64String(PhotoPng) : DemoPdf(type.Name);
            var stored = await storage.SaveAsync(new MemoryStream(bytes), extension);
            k.Files.Add(stored);
            var decided = status != DocumentStatus.Submitted;
            list.Add(new UserDocument
            {
                UserId = user.Id, DocumentTypeId = type.Id, FileName = $"{code.ToLowerInvariant()}{extension}", StoredName = stored,
                ContentType = photo ? "image/png" : "application/pdf", SizeBytes = bytes.Length, Status = status, ReviewerInstitutionId = reviewerInstitutionId, ReviewNote = note,
                ReviewedAt = decided ? clock.UtcNow : null, ReviewedById = decided ? reviewer?.Id : null, ReviewedByName = decided ? reviewer?.FullName : null,
            });
        }
        db.UserDocuments.AddRange(list);
        await db.SaveChangesAsync();
        return list;
    }

    private async Task AttachAsync(string module, long applicationId, List<UserDocument> documents)
    {
        foreach (var d in documents) db.ApplicationDocuments.Add(new ApplicationDocument { Module = module, ApplicationId = applicationId, UserDocumentId = d.Id });
        await db.SaveChangesAsync();
    }

    /// <summary>A made-up account: the number is built from the user's id and belongs to a bank that does not exist.</summary>
    private static PayoutAccount Account(User user) => new()
    {
        UserId = user.Id, Method = PayoutMethod.Bank, AccountName = user.FullName, AccountNumber = $"{9900000000 + user.Id}",
        BankName = "Demo Bank", BranchName = "Demo", RoutingNumber = "000000000",
    };

    private async Task PayoutAccountAsync(User user)
    {
        if (!await db.PayoutAccounts.AnyAsync(a => a.UserId == user.Id)) db.PayoutAccounts.Add(Account(user));
    }

    private void Notify(User? user, string title, string body, string link)
    {
        if (user is not null) db.Notifications.Add(new Notification { UserId = user.Id, Title = title, Body = body, Link = link, CreatedAt = clock.UtcNow });
    }

    private static async Task<string> FreeCodeAsync(string prefix, Func<string, Task<bool>> taken)
    {
        var n = 1;
        while (await taken($"{prefix}{n}")) n++;
        return $"{prefix}{n}";
    }

    /// <summary>10 in the morning, Bangladesh time.</summary>
    private static DateTime At(DateOnly d) => BangladeshClock.ToUtc(d, new TimeOnly(10, 0));

    private static DateOnly Earlier(DateOnly a, DateOnly b) => a < b ? a : b;

    /// <summary>A one-page PDF that says it is a sample.</summary>
    private static byte[] DemoPdf(string title)
    {
        var name = new string(title.Where(c => c is >= ' ' and <= '~' and not ('(' or ')' or '\\')).ToArray());
        var text = $"BT /F1 20 Tf 60 760 Td (Sample document) Tj 0 -32 Td /F1 14 Tf ({name}) Tj 0 -24 Td (Demo data. Not a real document.) Tj ET";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {text.Length} >>\nstream\n{text}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) pdf.Append($"{o:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
