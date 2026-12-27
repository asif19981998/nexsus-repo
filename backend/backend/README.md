# Nexus — UGC Internship API

ASP.NET Core 8 backend for the UGC Internship module of the Nexus frontend (`../nexus-main - Copy`).
The layers follow the SVP reference project: Domain → Application → Infrastructure → API, plus BuildingBlocks.

```
Nexus.BuildingBlocks   exceptions (BadRequest/NotFound/Forbidden/…) and the ProblemDetails handler
Nexus.Domain           entities (Identity, Setup, Internships, Common), enums, status labels
Nexus.Application      repository interfaces, DTOs, services, permission catalogue, policy rules (Rules/InternshipRules.cs)
Nexus.Infrastructure   EF Core DbContext + configurations, repositories, UnitOfWork, JWT, migrations, seeder
Nexus.API              controllers, permission authorization, Program.cs
```

## Run

Requirements: .NET 8 runtime (SDK 8 or later), SQL Server LocalDB (`(localdb)\MSSQLLocalDB`).

```powershell
cd backend
dotnet run --project Nexus.API --launch-profile http
```

- API: http://localhost:5080 — Swagger: http://localhost:5080/swagger
- On start-up the API applies migrations, creates the `NexusInternship` database if needed and seeds it.
- Then start the frontend (`npm run dev` in `nexus-main - Copy`) and open http://localhost:3000/login.
  The frontend reads the API address from `NEXT_PUBLIC_API_URL` (default `http://localhost:5080`, see `.env.example`).

### Demo accounts (password `demo123`)

| Role | Email |
| --- | --- |
| Admin | admin@nexus.demo and secretary@nexus.demo (heads of office: a payment and a new account each take two people), then one per duty: documents@, programmes@, internship@, softskill@ and finance@nexus.demo (accounts officer) |
| Mentor | mentor@nexus.demo (Dr. Mahfuza Khatun, Research) — plus five more mentors, one per department |
| Student | student@nexus.demo (Ayesha Rahman, eligible, has not applied) — plus ten students with applications |
| Institution | du.registrar@nexus.demo and ru.registrar@nexus.demo, the one account of each |
| Trainer | du.trainer1@nexus.demo (coordinator), du.trainer2 … du.trainer4; the same with `ru.` |
| Monitor | monitor@nexus.demo |

Each of the two institutions also has 43 students, `du.student01@nexus.demo` to `du.student43@nexus.demo` (and `ru.`):

| Numbers | What they show |
| --- | --- |
| 01–04 | Completed internship batch (03 not certified, 04 waiting for the certificate) |
| 05–10 | Running internship: allowance at every step, leave requests (05, 06), one terminated (10) |
| 11–14, 15–18 | Internship batch in selection, and one open for applications |
| 19–23 | Completed Soft Skill batch (21 not certified, 22 waiting for the certificate, 23 report to review) |
| 24–29 | Running Soft Skill batch: a session today, stipends at every step, leave requests (24, 25) |
| 30–33, 34–36 | Soft Skill batch in selection, and one open for applications |
| 37–38, 39–40 | Ready to be assigned to an internship, to a Soft Skill batch |
| 41–43 | Documents to verify (41, 42), a rejected document (43) |

Demo data is added only while `Seed:DemoData` is `true` in `appsettings.json`: the first part into an empty database, the
institutions' part once into any database that does not have `du.student01@nexus.demo`. Its dates are counted from the day it is added.
It also sets the Soft Skill honorarium rates when all are 0, and three coming holidays when there are none.
Turn it off for a real deployment; an admin account (`Seed:AdminEmail`, a head of office) is still created, with the password in `Seed:DemoPassword`.

## Configuration

| Key | Purpose |
| --- | --- |
| `ConnectionStrings:DefaultConnection` | SQL Server connection |
| `Jwt:Key` | Token signing secret, 32+ characters. A random development key is in `appsettings.Development.json`; in production set the `Jwt__Key` environment variable. |
| `Jwt:ExpiryHours` | Token lifetime (default 8) |
| `Cors:Origins` | Frontend origins allowed to call the API |
| `Seed:*` | Demo data switch, demo password, admin email |
| `Email:Enabled`, `Email:Smtp:*`, `Email:FromAddress` | Sending email. While it is off, emails wait in `EmailMessages` and password links are shown on screen, see "New accounts take two people". Set the SMTP password with the `Email__Smtp__Password` environment variable. |
| `Email:AppBaseUrl` | The frontend's address; links in emails and password links start with it |

## Roles and permissions

Each user has one role: **Admin**, **Institution**, **Mentor**, **Student**, **Trainer** or **Monitor**. It is fixed once the account exists.
Admin accounts also have a duty, which narrows the role: see "Duties". An institution has one account.

What a role may do is the `RolePermissions` table (role ↔ `Permissions.Code`). Edit it directly in the database;
the change applies on the user's next request (the API reads permissions from the database, not from the token),
and the frontend picks it up the next time a page in the portal loads.

```sql
-- Let mentors also mark internships complete
INSERT INTO RolePermissions (RoleId, PermissionId)
SELECT r.Id, p.Id FROM Roles r, Permissions p
WHERE r.Name = 'Mentor' AND p.Code = 'internship.intern.complete';

-- No administrator may terminate an internship any more, whatever their duty
DELETE rp FROM RolePermissions rp
JOIN Roles r ON r.Id = rp.RoleId JOIN Permissions p ON p.Id = rp.PermissionId
WHERE r.Name = 'Admin' AND p.Code = 'internship.intern.terminate';

-- See what each role holds
SELECT r.Name, p.Code FROM RolePermissions rp
JOIN Roles r ON r.Id = rp.RoleId JOIN Permissions p ON p.Id = rp.PermissionId ORDER BY r.Name, p.Code;
```

The seeder grants the defaults in `Nexus.Application/Security/Permissions.cs` only to a role that has **no** permissions,
so your edits are never overwritten. A code that is new in an update is granted once, to the roles that hold it by default.
Permission codes are listed in the same file (and in `Permissions` table).

Default grants:

- **Student**: programme view, apply/withdraw, own application and internship, today's sign-in status (signing in and out is in the mobile app: `api/v1/attendance/me/*`) and leave, submit monthly reports (each is that month's allowance bill), submit final report.
- **Mentor**: interns assigned to them only (`internship.intern.view_assigned`), their attendance register with punch photos and locations, decide leave and mark absences, evaluate monthly reports (score + note), review the final report, submit the final evaluation.
- **Admin**: everything else — overview, batches, holidays and office punch locations, editing punch times, screening, tests, selection, placement, all interns, transfer, completion, certificates, termination, allowance payment with slips, users. Its duty decides which part of this an account gets.
- **Institution**: the same internship and soft skill work as the Admin, for the batches of its own university only (the Commission's national batches are not visible to it); also gives its interns' attendance for a whole day at once (`POST api/v1/attendance/admin/day`), verifies its students' documents, adds students, assigns them to batches, and can do for them what they do themselves in the programmes: apply, withdraw, ask for leave, submit monthly, final and learning reports (`api/v1/institution/students/{id}/internship/*` and `/softskill/*`, permission `institution.students.act`; the student is notified). Their payout account stays theirs alone. Holidays, weekend, office locations, honorarium rates, users and institutions stay with the Admin.

### Duties

Every Admin account has a duty (`Users.Duty`). It narrows the role: an account can do what the role holds in
`RolePermissions` **and** its duty covers (`Nexus.Application/Security/Duties.cs`). Menus, API and notifications all follow it, and a change
applies on the account's next request.

| Duty | What it covers |
| --- | --- |
| Head of office | Everything the role allows. Only heads approve payments, accept exchange courses, set honorarium rates, and manage users and institutions |
| Document officer | Verifies documents; sees the users |
| Programme officer | Both programmes: batches, selection, attendance, holidays and office locations, evaluation, certificates, monitoring; sees payments and exchange courses only |
| Internship officer | The programme officer's work for the UGC Internship only |
| Soft Skill officer | The programme officer's work for the Soft Skill Training only |
| Accounts officer | Pays what a head approved; reads batches and interns |

A head sets another administrator's duty on the Users page (`PUT api/v1/users/{id}/duty`), never their own, so one active head always
stays. A changed duty needs no second approval. Accounts from before duties existed are heads.

### One account per institution

An institution has one account, made when it is registered, and it does all the institution's work, payments and bank account included. The
API refuses a second one while the first is active or waiting for approval. To replace it, a head of the Commission deactivates it on the
Users page, then adds a new one on the Institutions page. The deactivated account stays, with its name on what it did. In the database it
is a head of office (`Users.Duty` = 1); an institution's account with any other duty may do nothing.

### The Commission's payments take two accounts

Allowance bills, stipends and honoraria go "Awaiting approval", "Ready to pay", "Paid". One account approves the amount
(the `*.approve` permissions) and, at the Commission, a **different** account pays it (`*.pay`); the API refuses the approver. An approval holds
for that amount only: a new evaluation, mark, rate or batch amount asks for it again. Either side can send an approved payment back with a
reason. Rows paid before this have no approver. An institution has only one account, so that one both approves and pays, still in two steps.

### National and Diaspora Exchange Program

An institution agrees a course with an outside lecturer, then sends it to the Commission: lecturer (a teacher or a practical expert, with their profession or expertise and country), topic, number of classes, hours per class
and the lecturer's charge, with the lecturer's CV (PDF, up to 5 MB, required; kept in private storage). Optional: whether the lecturer is of the diaspora, why the course is needed, outline, who it is for and how many, online or in person, dates, note. The institution sends (`exchange.proposal.manage`); the Commission accepts, or rejects
with a reason (`exchange.proposal.decide`). Until it is accepted the institution can change or delete it; a rejected one goes back to the
Commission when it is changed. Accepted, it is locked, and the Commission sends the amount to the
institution's bank account and records the reference. The same permission covers both, and the person who accepted may pay. The institution
sets that bank account once (`exchange.bank_account.manage`). Paying the lecturer is the institution's own business. Page `/exchange`, endpoints `api/v1/exchange/proposals`.

### New accounts take two people

Admin and Institution accounts can approve or pay (`Roles.NeedApproval`), so one person cannot open one and use it alone:

1. A head of the Commission asks for the account on the Users or Institutions page, and chooses an administrator's duty. It is saved without a password, inactive, with `Users.AwaitingApproval` set.
2. Somebody else approves it: another head of the Commission (`users.manage`).
   Endpoints: `GET api/v1/account-requests`, `POST …/{userId}/approve`, `POST …/{userId}/reject` with a reason. The person who asked can only
   withdraw the request. Rejecting or withdrawing deletes the account, which nobody has used.
3. The owner gets an email with a link to choose the password. It works once, for 7 days; after that "Forgot password" sends a new one.

Nobody types a password for these accounts any more, and their email address cannot be changed, because password links go to it. A
head of the Commission can email a link again (`POST api/v1/users/{id}/password-link`). Accounts from before this rule count as approved.

- **No email** (`Email:Enabled` is `false`): the approver sees the link on screen and hands it over. A lost first link can be shown again
  to any head of the Commission except the one who asked for the account. A forgotten password of such an account cannot
  be reset without email. Whoever sees the link could use it. Turn email on for a real
  deployment.
- **Only one administrator:** the second administrator's account starts at once, because nobody exists to approve it, and must be a head of
  office. From then on every new account needs the approval, even while the other administrators are deactivated.
- **One head beside officers:** officers cannot approve accounts. The head makes one of them a head on the Users page first.
- **No head left who can sign in:** set `Seed:AdminEmail` to a new address and `Seed:DemoPassword` to a password only you know, then
  restart the API. It creates that administrator as a head of office. Set `Seed:DemoPassword` back afterwards.

## Policy settings

Seats and the interns' monthly allowance are set on each batch (`MonthlyAllowance` in the policy, BDT 20,000, is only the suggested amount for a new one; changing a batch's amount affects months not paid yet) and a year can have any number of batches. The other policy numbers (3–6 months, 80 % attendance, 15 working days…) are the single
row in `InternshipPolicy`. A Soft Skill batch sets its trainees' monthly stipend the same way (`MonthlyStipend` in `SoftSkillPolicy`, BDT 5,000, is only the suggested amount). Departments, evaluation criteria and grade bands are in `Departments`, `EvaluationCriteria`
and `GradeBands`. Change them in the database; screens read them from `GET /api/v1/internship/setup`.

## Migrations

```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project Nexus.Infrastructure --startup-project Nexus.Infrastructure
```

`dotnet ef database update` uses LocalDB by default, or the `NEXUS_CONNECTION` environment variable.
The API also migrates on start-up.
