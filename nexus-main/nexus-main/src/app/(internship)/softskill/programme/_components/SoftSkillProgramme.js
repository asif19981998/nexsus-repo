"use client";

import { useState } from "react";
import { Award, CalendarRange, Clock, Percent, Wallet } from "lucide-react";
import {
  Badge,
  Button,
  ClauseInfo,
  DataTable,
  EmptyState,
  ErrorState,
  Modal,
  PageHeader,
  Select,
  StatCard,
  StatusBadge,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  Textarea,
  Input,
} from "@/components/ui";
import { LuxuryLoader } from "@/components/brand/LuxuryLoader";
import { NoAccess } from "@/components/layout/InternshipShell";
import { DocumentsLink, useSelf } from "@/components/domain/ActingStudent";
import { useAction, useApiQuery } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { ATTENDANCE_TONE, SESSION_TONE, SP, STIPEND_TONE } from "@/lib/softskillPermissions";
import { formatCurrency, formatDate } from "@/lib/formatters";
import { Card, ErrorText, Fact, Pct, RuleList, SOFTSKILL_POLICY, period } from "../../_components/ui";
import { renderClauses } from "@/components/ui/clauseText";
import { PaymentDetails } from "@/components/domain/Payout";

/** How the training runs, cl.6–15 of the UGC Soft Skill Training Policy. */
const JOURNEY = [
  ["Apply", "To an open batch, at your own university", "cl.9"],
  ["Selection", "The Commission screens and selects trainees up to the batch's seats at each university", "cl.9"],
  ["Sessions", "48 hours over 3 months, about 4 a week", "cl.8, cl.13"],
  ["Monthly assessment", "On that month's two topics; pass to earn the stipend", "cl.10, cl.14"],
  ["Learning report", "Or a small project, within 15 working days of the end", "cl.11 ঝ"],
  ["Certificate", "On the average of the three assessments", "cl.15"],
];

/** The student's Soft Skill programme: open batches, their application, their training. Also used by their institution (ActingStudent). */
export function SoftSkillProgramme() {
  const { can, path, acting, say } = useSelf();
  const canSelf = can(SP.selfView);
  const canProgramme = can(SP.programmeView);
  const setup = useApiQuery("/softskill/setup");
  const mine = useApiQuery(canSelf ? path("/softskill/me") : null);
  const [tab, setTab] = useState(null);

  if (!canSelf && !canProgramme) return <NoAccess what="the Soft Skill programme" />;
  if (setup.error || mine.error)
    return <ErrorState title="Could not load the programme" description={(setup.error || mine.error).message} action={<Button onClick={() => (setup.reload(), mine.reload())}>Try again</Button>} />;
  if (!setup.data || (canSelf && mine.data === undefined)) return <LuxuryLoader variant="compact" label="Loading the Soft Skill programme" />;

  const data = mine.data || null;
  const trainee = data?.trainee || null;
  const current = tab || (trainee ? "training" : data ? "application" : "programme");

  return (
    <div className="space-y-2">
      {acting ? null : (
        <PageHeader
          title="UGC Soft Skill Training"
          description="Communication, problem solving, innovation, entrepreneurship, AI tools and freelancing — 48 hours at your own university, with a stipend each month you pass."
        />
      )}
      <Tabs value={current} onChange={setTab}>
        <TabList>
          {canProgramme ? <Tab value="programme">Programme</Tab> : null}
          {data ? <Tab value="application">{say("My application", "Application")}</Tab> : null}
          {trainee ? <Tab value="training">{say("My training", "Training")}</Tab> : null}
        </TabList>
        {canProgramme ? (
          <TabPanel value="programme">
            <ProgrammeTab
              setup={setup.data}
              mine={data}
              onApplied={(next) => {
                mine.setData(next);
                setTab("application");
              }}
            />
          </TabPanel>
        ) : null}
        {data ? (
          <TabPanel value="application">
            <ApplicationTab app={data.application} onChange={mine.setData} />
          </TabPanel>
        ) : null}
        {trainee ? (
          <TabPanel value="training">
            <TrainingTab setup={setup.data} trainee={trainee} onChange={mine.setData} />
          </TabPanel>
        ) : null}
      </Tabs>
    </div>
  );
}

// ---------- programme and apply ----------

function ProgrammeTab({ setup, mine, onApplied }) {
  const policy = setup.policy;
  const { can, path, say } = useSelf();
  const elig = useApiQuery(path("/softskill/me/eligibility"));
  const batches = useApiQuery(path("/softskill/me/open-batches"));
  const { run, busy } = useAction();
  const [batch, setBatch] = useState(null);
  const [statement, setStatement] = useState("");
  const [error, setError] = useState("");
  // Each batch sets its own amount: show the range over the open ones.
  const amounts = (batches.data || []).map((b) => b.monthlyStipend);
  const [low, high] = [Math.min(...amounts), Math.max(...amounts)];
  const stipend = !amounts.length ? "—" : low === high ? formatCurrency(low) : `${formatCurrency(low)} – ${formatCurrency(high)}`;
  const eligible = Boolean(elig.data?.eligible);
  const blockedByLive = mine && !["Rejected", "Withdrawn"].includes(mine.application.status);

  const submit = async () => {
    setError("");
    try {
      const next = await run(() => api.post(path("/softskill/me/apply"), { batchId: batch.batchId, statement }), "Application submitted", { silentError: true });
      setBatch(null);
      setStatement("");
      elig.reload();
      batches.reload();
      onApplied?.(next);
    } catch (e) {
      setError(e.message);
    }
  };

  return (
    <div className="space-y-5">
      <div className="grid gap-4 sm:grid-cols-3">
        <StatCard label="Stipend per month passed" value={stipend} hint="Set for each batch, up to 3 months" clause="cl.10" clauseNote="A stipend for each monthly assessment passed, for at most 3 months." clausePolicy={SOFTSKILL_POLICY} icon={<Wallet className="h-5 w-5" />} tone="teal" />
        <StatCard label="Duration" value={`${policy.durationMonths} months`} hint={`${policy.totalHours} hours, not renewable`} clause="cl.8" clauseNote="The training runs for a fixed term at the university and is not renewed." clausePolicy={SOFTSKILL_POLICY} icon={<CalendarRange className="h-5 w-5" />} tone="blue" />
        <StatCard label="Attendance needed" value={`${policy.minAttendancePct}%`} hint="To finish the training" clause="cl.11 ছ" clauseNote="Minimum attendance; absence only for health or another acceptable reason." clausePolicy={SOFTSKILL_POLICY} icon={<Percent className="h-5 w-5" />} tone="amber" />
      </div>

      <div className="grid gap-5 lg:grid-cols-[3fr_2fr]">
        <div className="space-y-5">
          <Card title="Open batches" aside={batches.data ? <Badge tone="blue">{batches.data.length} open</Badge> : null}>
            {batches.error ? <p className="text-danger">{renderClauses(batches.error.message)}</p> : null}
            {batches.data?.length ? (
              <div className="space-y-3">
                {batches.data.map((b) => (
                  <div key={b.batchId} className="space-y-3 rounded-xl border border-slate-200 p-4 dark:border-slate-700">
                    <div className="flex flex-wrap items-start justify-between gap-3">
                      <div>
                        <p className="text-base font-semibold">
                          {b.name} <span className="text-xs font-normal text-secondary">{b.code}</span>
                        </p>
                        <p className="text-secondary">Training {period(b.startDate, b.endDate)} · {formatCurrency(b.monthlyStipend)}/month</p>
                      </div>
                      {can(SP.apply) ? (
                        <Button
                          disabled={!eligible || blockedByLive || !b.universityGroupId}
                          onClick={() => {
                            setError("");
                            setBatch(b);
                          }}
                        >
                          {blockedByLive ? "Application in progress" : "Apply"}
                        </Button>
                      ) : null}
                    </div>
                    <div className="grid gap-3 sm:grid-cols-2">
                      <Fact label="Applications">{period(b.applyFrom, b.applyTo)}</Fact>
                      {b.universityGroupId ? (
                        <Fact label={`Seats at ${b.university}`}>
                          {b.seatsLeft} of {b.capacity} open{b.venue ? ` · ${b.venue}` : ""}
                        </Fact>
                      ) : (
                        <Fact label={say("Your university", "The student's university")}>Not taking part in this batch</Fact>
                      )}
                    </div>
                  </div>
                ))}
              </div>
            ) : batches.data ? (
              <EmptyState title="No batch is open right now" description="A batch shows here once it opens for applications." />
            ) : (
              <p className="text-secondary">Loading…</p>
            )}
          </Card>

          <Card title="How it works" description="Held at your university, alongside your regular classes." clause="cl.8" clauseNote="Training is held at the trainee's own university, alongside regular classes.">
            <ol className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
              {JOURNEY.map(([title, text, clause], i) => (
                <li key={title} className="flex gap-3 rounded-xl bg-white/60 p-3 dark:bg-nexus-800/60">
                  <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-nexus-600 text-xs font-semibold text-white">{i + 1}</span>
                  <span>
                    <span className="flex items-center gap-1.5 font-semibold">
                      {title}
                      <ClauseInfo clause={clause} note={text} policy={SOFTSKILL_POLICY} />
                    </span>
                    <span className="text-xs text-secondary">{text}</span>
                  </span>
                </li>
              ))}
            </ol>
            <div>
              <p className="mb-2 flex items-center gap-1.5 text-xs font-semibold uppercase text-slate-500">
                Six topics, 8 hours each
                <ClauseInfo clause="cl.13" note="The six training topics and the hours given to each." policy={SOFTSKILL_POLICY} />
              </p>
              <ul className="grid gap-1 sm:grid-cols-2">
                {setup.topics.map((t) => (
                  <li key={t.id} className="text-xs">
                    <span className="font-medium">{t.name}</span> <span className="text-secondary">· month {t.assessmentNo}</span>
                  </li>
                ))}
              </ul>
            </div>
            <p className="text-xs text-secondary">Certificate categories: {setup.gradeBands.map((g) => `${g.grade} (${g.min}%+)`).join(" · ")}.</p>
          </Card>
        </div>

        <Card
          title={say("Your eligibility", "Eligibility")}
          description={say("Checked against the policy and your profile.", "Checked against the policy and the student's profile.")}
          clause="cl.7"
          clauseNote="Who may join the training: each rule below is one condition of this clause."
          aside={elig.data ? <Badge tone={eligible ? "green" : "red"}>{eligible ? "Eligible" : "Not eligible"}</Badge> : null}
          className="h-fit lg:sticky lg:top-24"
        >
          {elig.error ? <p className="text-danger">{renderClauses(elig.error.message)}</p> : null}
          {elig.loading && !elig.data ? <p className="text-secondary">Checking…</p> : null}
          <RuleList rules={elig.data?.rules} />
        </Card>
      </div>

      <Modal open={Boolean(batch)} onClose={() => setBatch(null)} title={`Apply to ${batch?.name || ""}`} description={<>At {batch?.university || ""}. The Commission screens every application. <ClauseInfo scheme="softskill" clause="cl.9" /></>} size="lg">
        <div className="space-y-4">
          <Textarea
            label={say("Why do you want to join?", "Why the student wants to join")}
            value={statement}
            onChange={(e) => setStatement(e.target.value)}
            rows={4}
            hint={`At least ${policy.minStatementLength} characters. The verified documents are attached as they are now.`}
            required
          />
          <p className="text-xs text-secondary">
            {say("By applying you agree", "By applying the student agrees")} to attend every session on time and keep to the rules of the policy. <ClauseInfo scheme="softskill" clause="cl.11" />{" "}
            <DocumentsLink>Check My documents</DocumentsLink>
          </p>
          <ErrorText>{error}</ErrorText>
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={() => setBatch(null)}>
              Cancel
            </Button>
            <Button onClick={submit} disabled={busy}>
              Submit application
            </Button>
          </div>
        </div>
      </Modal>
    </div>
  );
}

// ---------- application ----------

function ApplicationTab({ app, onChange }) {
  const { can, path } = useSelf();
  const { run, busy } = useAction();
  const withdrawable = ["Submitted", "Shortlisted", "Waitlisted", "Selected"].includes(app.status);

  const withdraw = async () => {
    const next = await run(() => api.post(path("/softskill/me/withdraw")), "Application withdrawn");
    if (next) onChange(next);
  };

  return (
    <div className="grid gap-5 lg:grid-cols-[3fr_2fr]">
      <Card title={app.batchName} description={`${app.batchCode} · ${app.university}`} aside={<StatusBadge status={app.status} />}>
        <dl className="grid gap-3 sm:grid-cols-2">
          <Fact label="Applied">{formatDate(app.appliedAt)}</Fact>
          <Fact label="Qualified as">{app.basis}</Fact>
          <Fact label="Documents sent">{app.documents.join(", ") || "—"}</Fact>
          {app.screeningScore != null ? <Fact label="Screening score">{app.screeningScore}/100</Fact> : null}
        </dl>
        <div>
          <p className="text-xs text-secondary">Statement</p>
          <p className="whitespace-pre-line">{app.statement}</p>
        </div>
        {app.rejectionReason ? <p className="rounded-lg bg-red-50 p-3 text-danger">{app.rejectionReason}</p> : null}
        {withdrawable && can(SP.apply) ? (
          <Button variant="outline" disabled={busy} onClick={withdraw}>
            Withdraw application
          </Button>
        ) : null}
      </Card>
      <Card title="History">
        <ol className="space-y-3">
          {app.history.map((h, i) => (
            <li key={i} className="flex gap-3">
              <span className="mt-1.5 h-2 w-2 shrink-0 rounded-full bg-nexus-600" />
              <span>
                <span className="font-medium">{h.status}</span> <span className="text-xs text-secondary">{formatDate(h.at, "dd MMM yyyy, HH:mm")}</span>
                {h.note ? <span className="block text-xs text-secondary">{h.note}</span> : null}
              </span>
            </li>
          ))}
        </ol>
      </Card>
    </div>
  );
}

// ---------- the running training ----------

function TrainingTab({ setup, trainee: t, onChange }) {
  const { can, path, say } = useSelf();
  const { run, busy } = useAction();
  const policy = setup.policy;
  const [leave, setLeave] = useState(null);
  const [leaveForm, setLeaveForm] = useState({ reasonType: "Health", reason: "" });
  const [report, setReport] = useState(null);
  const [error, setError] = useState("");
  const running = t.status === "Active";
  const reportOpen = ["Active", "Completed"].includes(t.status) && t.report?.status !== "Accepted";

  const askLeave = async () => {
    setError("");
    try {
      const next = await run(() => api.post(path("/softskill/me/leave"), { sessionId: leave.id, ...leaveForm }), "Leave requested", { silentError: true });
      onChange(next);
      setLeave(null);
    } catch (e) {
      setError(e.message);
    }
  };
  const sendReport = async () => {
    setError("");
    try {
      const next = await run(() => api.post(path("/softskill/me/report"), report), "Report submitted", { silentError: true });
      onChange(next);
      setReport(null);
    } catch (e) {
      setError(e.message);
    }
  };

  return (
    <div className="space-y-5">
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Attendance" value={`${t.attendance.pct}%`} hint={`${t.attendance.attendedHours} of ${t.attendance.heldHours} hours held · need ${policy.minAttendancePct}%`} icon={<Clock className="h-5 w-5" />} tone={t.attendance.belowMin ? "amber" : "teal"} />
        <StatCard label="Assessments passed" value={`${t.assessments.filter((a) => a.passed).length} of 3`} hint={`Pass mark ${policy.assessmentPassMarks}/${policy.assessmentMaxMarks}`} icon={<Percent className="h-5 w-5" />} tone="blue" />
        <StatCard label="Stipend paid" value={formatCurrency(t.stipends.filter((s) => s.status === "Paid").reduce((n, s) => n + s.amount, 0))} hint="One per month passed" clause="cl.10" clauseNote="A stipend for each monthly assessment passed, for at most 3 months." clausePolicy={SOFTSKILL_POLICY} icon={<Wallet className="h-5 w-5" />} tone="violet" />
        <StatCard label="Certificate" value={t.certificate?.grade || (t.computed.grade ? `${t.computed.grade} (so far)` : "—")} hint={t.computed.average != null ? `Average ${t.computed.average}%` : "After all three assessments"} icon={<Award className="h-5 w-5" />} tone="green" />
      </div>

      {t.cancelReason ? <p className="rounded-lg bg-red-50 p-3 text-sm text-danger">Participation cancelled: {renderClauses(t.cancelReason)}</p> : null}
      {t.certificate ? (
        <Card title="Certificate" aside={<Badge tone="green">{t.certificate.grade}</Badge>}>
          <dl className="grid gap-3 sm:grid-cols-3">
            <Fact label="Number">{t.certificate.number}</Fact>
            <Fact label="Average">{t.certificate.average}%</Fact>
            <Fact label="Issued">{formatDate(t.certificate.issuedAt)}</Fact>
          </dl>
        </Card>
      ) : null}
      {t.outcomeReasons?.length ? (
        <Card title="Not certified">
          <ul className="list-disc pl-5 text-danger">
            {t.outcomeReasons.map((r) => (
              <li key={r}>{renderClauses(r)}</li>
            ))}
          </ul>
        </Card>
      ) : null}

      <div className="grid gap-5 2xl:grid-cols-[2fr_1fr] [&>*]:min-w-0">
        <Card title="Sessions" description={`${t.university.name}${t.venue ? ` · ${t.venue}` : ""} · ${period(t.startDate, t.endDate)}`}>
          <DataTable
            emptyMessage="The coordinator has not scheduled sessions yet."
            rows={t.sessions}
            getRowKey={(s) => s.session.id}
            columns={[
              { key: "date", label: "Date", render: (s) => `${formatDate(s.session.date)} · ${s.session.startTime}–${s.session.endTime}` },
              { key: "topic", label: "Topic", render: (s) => <span title={s.session.trainer.name}>{s.session.topic}</span> },
              {
                key: "att",
                label: "Attendance",
                render: (s) =>
                  s.attendance ? (
                    <Badge tone={ATTENDANCE_TONE[s.attendance] || "slate"}>{s.attendance}</Badge>
                  ) : (
                    <Badge tone={SESSION_TONE[s.session.status]}>{s.session.status}</Badge>
                  ),
              },
              {
                key: "act",
                label: "",
                render: (s) =>
                  running && can(SP.selfLeave) && s.session.status === "Scheduled" && !s.attendance ? (
                    <Button size="sm" variant="ghost" onClick={() => (setError(""), setLeave(s.session))}>
                      Ask leave
                    </Button>
                  ) : s.reason ? (
                    <span className="text-xs text-secondary">{renderClauses(s.reason)}</span>
                  ) : null,
              },
            ]}
          />
        </Card>

        <div className="space-y-5">
          <Card title="Monthly assessments" description="Each covers that month's two topics." clause="cl.14 ক" clauseNote="One assessment a month, on that month's two topics.">
            <ul className="space-y-2">
              {t.assessments.map((a) => (
                <li key={a.no} className="flex items-center justify-between gap-2">
                  <span>
                    Month {a.no} <span className="text-xs text-secondary">{a.date ? formatDate(a.date) : "not set"}</span>
                  </span>
                  {a.passed == null ? (
                    <Badge tone="slate">Pending</Badge>
                  ) : a.absent ? (
                    <Badge tone="red">Absent</Badge>
                  ) : (
                    <Badge tone={a.passed ? "green" : "red"}>
                      {a.marks}/{a.maxMarks}
                    </Badge>
                  )}
                </li>
              ))}
            </ul>
          </Card>
          <Card title="Stipend" description={say("Paid by the Commission's finance section for each month you pass.", "Paid for each month passed.")} clause="cl.10" clauseNote="A stipend for each monthly assessment passed, for at most 3 months.">
            <ul className="space-y-2">
              {t.stipends.map((s) => (
                <li key={s.no} className="space-y-0.5">
                  <div className="flex items-center justify-between gap-2">
                    <span>Month {s.no}</span>
                    <Badge tone={STIPEND_TONE[s.status]}>
                      {s.status}
                      {s.status === "Paid" ? ` · ${formatCurrency(s.amount)}` : ""}
                    </Badge>
                  </div>
                  {s.reason ? <p className="text-xs text-secondary">{renderClauses(s.reason)}</p> : null}
                  {s.slipNumber ? <p className="text-xs text-secondary">Slip {s.slipNumber}</p> : null}
                  <PaymentDetails payment={s.payment} />
                </li>
              ))}
            </ul>
          </Card>
          <Card
            title="Learning report"
            description={`A report or small project, due by ${formatDate(t.reportDeadline)}.`}
            clause="cl.11 ঝ"
            clauseNote="A learning report or small project within 15 working days of the end of training."
            aside={t.report ? <StatusBadge status={t.report.status} /> : null}
          >
            {t.report ? (
              <div className="space-y-1">
                <p className="font-medium">
                  {t.report.title} <span className="text-xs text-secondary">({t.report.type === "MiniProject" ? "small project" : "report"})</span>
                </p>
                <p className="text-xs text-secondary">
                  Submitted {formatDate(t.report.submittedAt)}
                  {t.report.late ? " · late" : ""}
                </p>
                {t.report.reviewNote ? <p className="rounded-lg bg-[#f7f1e6] p-2 text-xs">{t.report.reviewNote}</p> : null}
              </div>
            ) : (
              <p className="text-secondary">Not submitted yet.</p>
            )}
            {reportOpen && can(SP.selfReport) ? (
              <Button
                size="sm"
                onClick={() => {
                  setError("");
                  setReport({ type: t.report?.type || "Report", title: t.report?.title || "", text: t.report?.text || "" });
                }}
              >
                {t.report ? "Revise and resubmit" : "Submit report"}
              </Button>
            ) : null}
          </Card>
        </div>
      </div>

      <Modal open={Boolean(leave)} onClose={() => setLeave(null)} title="Ask the coordinator for leave" description={leave ? `${leave.topic}, ${formatDate(leave.date)}` : ""}>
        <div className="space-y-4">
          <Select
            label="Reason"
            value={leaveForm.reasonType}
            onChange={(e) => setLeaveForm((f) => ({ ...f, reasonType: e.target.value }))}
            options={[
              { value: "Health", label: "Health" },
              { value: "Other", label: "Another acceptable reason" },
            ]}
          />
          <Textarea label="Details" value={leaveForm.reason} onChange={(e) => setLeaveForm((f) => ({ ...f, reason: e.target.value }))} rows={3} hint={<>Absence only for health or another acceptable reason. 80% is still needed overall. <ClauseInfo scheme="softskill" clause="cl.11 ছ" /></>} />
          <ErrorText>{error}</ErrorText>
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={() => setLeave(null)}>
              Cancel
            </Button>
            <Button onClick={askLeave} disabled={busy}>
              Send request
            </Button>
          </div>
        </div>
      </Modal>

      <Modal open={Boolean(report)} onClose={() => setReport(null)} title="Learning report or small project" size="lg">
        {report ? (
          <div className="space-y-4">
            <Select
              label="Type"
              value={report.type}
              onChange={(e) => setReport((r) => ({ ...r, type: e.target.value }))}
              options={[
                { value: "Report", label: "Learning report" },
                { value: "MiniProject", label: "Small project" },
              ]}
            />
            <Input label="Title" value={report.title} onChange={(e) => setReport((r) => ({ ...r, title: e.target.value }))} maxLength={200} required />
            <Textarea
              label={say("What you learned or built", "What the student learned or built")}
              value={report.text}
              onChange={(e) => setReport((r) => ({ ...r, text: e.target.value }))}
              rows={8}
              hint={`At least ${policy.minReportLength} characters.`}
              required
            />
            <ErrorText>{error}</ErrorText>
            <div className="flex justify-end gap-2">
              <Button variant="ghost" onClick={() => setReport(null)}>
                Cancel
              </Button>
              <Button onClick={sendReport} disabled={busy}>
                Submit
              </Button>
            </div>
          </div>
        ) : null}
      </Modal>
    </div>
  );
}
