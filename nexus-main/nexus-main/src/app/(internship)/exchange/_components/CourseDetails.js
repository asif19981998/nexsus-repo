"use client";

import { useState } from "react";
import { BookOpen, CalendarDays, CircleCheck, Clock, FileText, Lock, UserRound, Users, Wallet } from "lucide-react";
import { Badge, Button, Modal, Textarea } from "@/components/ui";
import { PayModal, PaymentDetails } from "@/components/domain/Payout";
import { useAction, useSession } from "@/hooks/useApi";
import { useOpenFile } from "@/hooks/useOpenDocument";
import { api } from "@/lib/api";
import { cn } from "@/lib/cn";
import { COURSE_MODE, EP, PROPOSAL_STATUS } from "@/lib/exchangePermissions";
import { formatCurrency, formatDate } from "@/lib/formatters";
import { DialogFooter, ErrorLine, Part, PATH, Wide } from "./shared";

/** One course in full, with what this person may do to it: the institution changes or deletes it, UGC decides and pays. */
export function CourseDetails({ p, onClose, onDone, onEdit }) {
  const { can } = useSession();
  const { run, busy } = useAction();
  const cv = useOpenFile();
  const [step, setStep] = useState(null); // "reject" or "delete", after the first click
  const [paying, setPaying] = useState(false);
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");

  const act = async (call, message) => {
    setError("");
    try {
      await run(call, message, { silentError: true });
      onDone();
    } catch (e) {
      setError(e.message);
    }
  };
  const decide = (name, message) => act(() => api.post(`${PATH}/${p.id}/${name}`, { revision: p.revision, reason: reason.trim() || null }), message);

  // In place of this dialog, so only one is open at a time.
  if (paying)
    return (
      <PayModal
        target={{
          accountPath: `${PATH}/${p.id}/bank-account`,
          payeeId: p.id,
          payeeName: p.institution,
          amount: p.amount,
          title: `${p.topic} · ${p.lecturerName}`,
          okMessage: `Paid ${formatCurrency(p.amount)} to ${p.institution}`,
        }}
        onClose={() => setPaying(false)}
        onSubmit={async (form) => {
          await api.upload(`${PATH}/${p.id}/pay`, form);
          onDone();
          return true;
        }}
      />
    );

  const accepted = p.status === "Accepted" || p.status === "Paid";
  const decides = can(EP.decide) && p.status === "Submitted";
  const pays = can(EP.decide) && p.status === "Accepted";
  const changes = can(EP.manage) && !accepted;
  const dates = [p.startDate && `${p.endDate ? "" : "From "}${formatDate(p.startDate)}`, p.endDate && `${p.startDate ? "to" : "Until"} ${formatDate(p.endDate)}`]
    .filter(Boolean)
    .join(" ");
  // One line instead of an empty row each, so whoever decides still sees what the institution left out.
  const missing = [
    [p.cvUrl, "CV"],
    [p.isDiaspora, "diaspora or not"],
    [p.audience, "who it is for"],
    [p.studentCount, "number of students"],
    [p.outline, "course outline"],
    [p.purpose, "why it is needed"],
    [dates || null, "dates"],
    [p.mode, "online or in person"],
  ].filter(([value]) => value == null);

  return (
    <Modal open onClose={onClose} title={p.topic} description={p.institution} size="lg" className="max-w-3xl">
      <div className="space-y-4 text-sm">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <Badge tone={PROPOSAL_STATUS[p.status].tone}>{PROPOSAL_STATUS[p.status].label}</Badge>
          <p className="text-xs text-secondary">Sent to UGC on {formatDate(p.sentAt)}</p>
        </div>

        {p.status === "Rejected" ? (
          <div className="rounded-xl bg-[#f7f1e6] p-3 text-opportunity-dark">
            <p className="text-xs font-semibold">Why UGC rejected it</p>
            <p className="mt-1 [overflow-wrap:anywhere] whitespace-pre-line">{p.rejectReason}</p>
          </div>
        ) : null}
        {accepted ? (
          <div className="space-y-2 rounded-xl border border-success/40 bg-success/10 p-3">
            <p className="flex items-start gap-2">
              <Lock className="mt-0.5 h-4 w-4 shrink-0" aria-hidden /> Accepted by {p.decidedByName}, UGC, on {formatDate(p.decidedAt)}. It can no longer be
              changed.
            </p>
            {p.paidAt ? (
              <div className="flex items-start gap-2">
                <CircleCheck className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
                <div>
                  Money sent on {formatDate(p.paidAt)} by {p.paidByName}, UGC.
                  <PaymentDetails payment={p.payment} />
                </div>
              </div>
            ) : null}
          </div>
        ) : null}

        <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          <Figure icon={Wallet} label="Amount" value={formatCurrency(p.amount)} note={`${formatCurrency(Math.round(p.amount / p.totalHours))} per hour`} strong />
          <Figure icon={Clock} label="Teaching time" value={`${p.totalHours} hours`} note={`${p.classCount} × ${p.hoursPerClass} hours`} />
          <Figure icon={Users} label="Students" value={p.studentCount} note={p.audience} />
          <Figure icon={CalendarDays} label="Schedule" value={COURSE_MODE[p.mode]} note={dates} />
        </dl>

        <Part icon={UserRound} title="Lecturer">
          <Wide>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="min-w-0 [overflow-wrap:anywhere]">
                <p className="flex flex-wrap items-center gap-2 text-base font-semibold">
                  {p.lecturerName}
                  {p.isDiaspora ? <Badge tone="blue">Diaspora</Badge> : null}
                </p>
                <p className="text-secondary">
                  {p.lecturerExpertise}, {p.lecturerCountry}
                </p>
                {p.isDiaspora === false ? <p className="text-xs text-secondary">Not a Bangladeshi living abroad</p> : null}
              </div>
              {p.cvUrl ? (
                <Button size="sm" variant="outline" disabled={cv.busy} title={p.cvFileName} onClick={() => cv.open(p.cvUrl)}>
                  <FileText className="h-4 w-4" aria-hidden /> View CV
                </Button>
              ) : null}
            </div>
          </Wide>
        </Part>

        {p.outline || p.purpose || p.note ? (
          <Part icon={BookOpen} title="About the course">
            <Prose label="Why it is needed">{p.purpose}</Prose>
            <Prose label="Course outline">{p.outline}</Prose>
            <Prose label="Note">{p.note}</Prose>
          </Part>
        ) : null}

        {missing.length ? <p className="text-xs text-secondary">Not given: {missing.map(([, label]) => label).join(", ")}.</p> : null}

        {decides || pays || changes || error ? (
          <DialogFooter>
            {step === "reject" ? (
              <Textarea label="Why do you reject it?" value={reason} onChange={(e) => setReason(e.target.value)} hint="The institution reads this." rows={3} maxLength={1000} required />
            ) : null}
            <ErrorLine>{error}</ErrorLine>
            {/* On the left on a phone, where the assistant button floats over the right corner. */}
            <div className="flex flex-wrap gap-2 sm:justify-end">
              {decides && step === "reject" ? (
                <>
                  <Button variant="ghost" onClick={() => setStep(null)}>
                    Cancel
                  </Button>
                  <Button disabled={busy || !reason.trim()} onClick={() => decide("reject", "Course rejected")}>
                    Confirm rejection
                  </Button>
                </>
              ) : null}
              {decides && step !== "reject" ? (
                <>
                  <Button variant="outline" disabled={busy} onClick={() => setStep("reject")}>
                    Reject
                  </Button>
                  <Button disabled={busy} onClick={() => decide("accept", "Course accepted")}>
                    Accept
                  </Button>
                </>
              ) : null}
              {pays ? <Button onClick={() => setPaying(true)}>Pay the institution</Button> : null}
              {changes ? (
                <>
                  <Button variant="ghost" disabled={busy} onClick={() => (step === "delete" ? act(() => api.delete(`${PATH}/${p.id}`), "Course deleted") : setStep("delete"))}>
                    {step === "delete" ? "Delete for good?" : "Delete"}
                  </Button>
                  <Button disabled={busy} onClick={onEdit}>
                    {p.status === "Rejected" ? "Change and send again" : "Change"}
                  </Button>
                </>
              ) : null}
            </div>
          </DialogFooter>
        ) : null}
      </div>
    </Modal>
  );
}

/** One of the figures a decision rests on. */
function Figure({ icon: Icon, label, value, note, strong }) {
  return (
    <div
      className={cn(
        "rounded-2xl border p-3 [overflow-wrap:anywhere]",
        strong ? "border-nexus-600 bg-nexus-600 text-white" : "border-[#d5e3df] bg-nexus-50/70 dark:border-nexus-700 dark:bg-nexus-800/40",
      )}
    >
      <dt className={cn("flex items-center gap-1.5 text-xs", strong ? "text-white/85" : "text-secondary")}>
        <Icon className="h-3.5 w-3.5 shrink-0" aria-hidden /> {label}
      </dt>
      <dd className="mt-1.5">
        <p className="text-base font-semibold">{value ?? "—"}</p>
        {note ? <p className={cn("text-xs", strong ? "text-white/85" : "text-secondary")}>{note}</p> : null}
      </dd>
    </div>
  );
}

function Prose({ label, children }) {
  return children ? (
    <Wide>
      <p className="text-xs text-secondary">{label}</p>
      <p className="mt-0.5 leading-relaxed [overflow-wrap:anywhere] whitespace-pre-line">{children}</p>
    </Wide>
  ) : null;
}
