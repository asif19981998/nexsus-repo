"use client";

import { useState } from "react";
import { Badge, Button, DataTable, ErrorState, Modal, PageHeader, Tab, TabList, Tabs, Textarea } from "@/components/ui";
import { NoAccess } from "@/components/layout/InternshipShell";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { useOpenDocument } from "@/hooks/useOpenDocument";
import { api, qs } from "@/lib/api";
import { P } from "@/lib/internshipPermissions";
import { fileSizeLabel, formatDate } from "@/lib/formatters";

const STATUS = {
  Submitted: { tone: "amber", label: "To verify" },
  Verified: { tone: "green", label: "Verified" },
  Rejected: { tone: "red", label: "Sent back" },
};

const TABS = [
  { value: "Submitted", label: "Waiting" },
  { value: "Verified", label: "Verified" },
  { value: "Rejected", label: "Sent back" },
  { value: "all", label: "All" },
];

/** "Bachelor · 4th year" or "Master · result 2026-06", from the student's main education line. */
function studyLine(d) {
  const parts = [d.level];
  if (d.studyStatus === "Studying" && d.currentYear) parts.push(`year ${d.currentYear}`);
  else if (d.studyStatus === "Completed" && d.resultMonth) parts.push(`result ${d.resultMonth}`);
  else if (d.studyStatus) parts.push(d.studyStatus.toLowerCase());
  return parts.filter(Boolean).join(" · ");
}

/** The queue's documents folded into one row per student, in the order the API sent them. */
function byStudent(items) {
  const groups = new Map();
  for (const d of items) {
    let g = groups.get(d.studentId);
    if (!g) {
      g = { ...d, id: d.studentId, docs: [] };
      groups.set(d.studentId, g);
    }
    g.docs.push(d);
  }
  return [...groups.values()];
}

/** "2 to verify · 1 verified": how a student's documents stand, one badge per status. */
function StatusSummary({ docs }) {
  return (
    <div className="flex flex-wrap gap-1.5">
      {Object.entries(STATUS).map(([key, s]) => {
        const n = docs.filter((d) => d.status === key).length;
        return n ? (
          <Badge key={key} tone={s.tone}>
            {n} {s.label.toLowerCase()}
          </Badge>
        ) : null;
      })}
    </div>
  );
}

/**
 * An institution account's queue: the university documents (transcript, studentship and degree certificates,
 * student ID) of students whose main education is at this institution, one row per student. Reviewing a student
 * opens all their documents together: verify each (or all at once) so the student can use them in applications,
 * or send one back for a new file.
 */
export default function VerificationPage() {
  const { can } = useSession();
  const allowed = can(P.institutionReview);
  const [status, setStatus] = useState("Submitted");
  const queue = useApiQuery(allowed ? `/institution/documents${qs({ status: status === "all" ? "all" : status })}` : null);
  const { run, busy } = useAction();
  const viewer = useOpenDocument();
  const [studentId, setStudentId] = useState(null);
  const [rejecting, setRejecting] = useState(null); // document id
  const [note, setNote] = useState("");

  if (!allowed) return <NoAccess what="document verification" />;

  const data = queue.data;
  const students = byStudent(data?.items || []);
  // Read from the latest queue, so the modal follows each verify and send-back.
  const open = students.find((g) => g.studentId === studentId) || null;
  const toVerify = open ? open.docs.filter((d) => d.status !== "Verified") : [];

  const closeStudent = () => {
    setStudentId(null);
    setRejecting(null);
    setNote("");
  };
  const verify = async (d) => {
    if (await run(() => api.post(`/documents/${d.id}/verify`), `${d.typeName} of ${d.studentName} verified`)) queue.reload();
  };
  const verifyAll = async () => {
    const ok = await run(async () => {
      for (const d of toVerify) await api.post(`/documents/${d.id}/verify`);
      return true;
    }, `${toVerify.length} documents of ${open.studentName} verified`);
    queue.reload();
    if (ok && status === "Submitted") closeStudent();
  };
  const reject = async (d) => {
    if (await run(() => api.post(`/documents/${d.id}/reject`, { note }), `${d.typeName} sent back to ${d.studentName}`)) {
      setRejecting(null);
      setNote("");
      queue.reload();
    }
  };

  return (
    <div className="space-y-4">
      <PageHeader
        title={data ? `Document verification · ${data.institution}` : "Document verification"}
        description="Your students' university documents, one row per student. Open a student to check every file against your records: verify them so the student can use them in their applications, or send one back with what is wrong."
      />

      <Tabs value={status} onChange={setStatus}>
        <TabList>
          {TABS.map((t) => (
            <Tab key={t.value} value={t.value}>
              <span className="inline-flex items-center gap-2">
                {t.label}
                {t.value === "Submitted" && data?.waiting ? (
                  <span className="rounded-full bg-opportunity px-1.5 py-0.5 text-[11px] leading-none font-semibold text-white">{data.waiting}</span>
                ) : null}
              </span>
            </Tab>
          ))}
        </TabList>
      </Tabs>

      {queue.error ? (
        <ErrorState title="Could not load the documents" description={queue.error.message} action={<Button onClick={queue.reload}>Try again</Button>} />
      ) : (
        <DataTable
          emptyMessage={!data ? "Loading…" : status === "Submitted" ? "Nothing waiting. New uploads appear here." : "No documents here."}
          rows={students}
          columns={[
            {
              key: "student",
              label: "Student",
              render: (g) => (
                <div>
                  <p className="font-medium">{g.studentName}</p>
                  <p className="text-xs text-secondary">{[g.studentEmail, g.studentPhone].filter(Boolean).join(" · ")}</p>
                </div>
              ),
            },
            {
              key: "study",
              label: "Programme",
              render: (g) => (
                <div>
                  <p className="text-sm">{g.programme || "—"}</p>
                  <p className="text-xs text-secondary">{studyLine(g)}</p>
                </div>
              ),
            },
            {
              key: "docs",
              label: "Documents",
              render: (g) => (
                <div className="max-w-md space-y-0.5 whitespace-normal">
                  <p className="text-sm font-medium">
                    {g.docs.length} document{g.docs.length === 1 ? "" : "s"}
                  </p>
                  <p className="text-xs text-secondary">{g.docs.map((d) => d.typeName).join(" · ")}</p>
                </div>
              ),
            },
            {
              key: "status",
              label: "Status",
              render: (g) => <StatusSummary docs={g.docs} />,
            },
            {
              key: "act",
              label: <span className="sr-only">Actions</span>,
              render: (g) => (
                <div className="flex justify-end">
                  <Button size="sm" variant={g.docs.some((d) => d.status === "Submitted") ? "primary" : "outline"} onClick={() => setStudentId(g.studentId)}>
                    Review
                  </Button>
                </div>
              ),
            },
          ]}
        />
      )}

      <Modal
        open={Boolean(open)}
        onClose={closeStudent}
        title={open ? `Documents — ${open.studentName}` : ""}
        description={open ? [open.programme, studyLine(open), open.studentEmail].filter(Boolean).join(" · ") : ""}
        size="xl"
      >
        {open ? (
          <div className="space-y-3">
            {toVerify.length > 1 ? (
              <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg bg-nexus-50 p-3 text-sm dark:bg-nexus-800/60">
                <span className="text-secondary">Checked every file against your records?</span>
                <Button size="sm" disabled={busy} onClick={verifyAll}>
                  Verify all {toVerify.length}
                </Button>
              </div>
            ) : null}
            {open.docs.map((d) => {
              const s = STATUS[d.status] || { tone: "slate", label: d.status };
              return (
                <div key={d.id} className="space-y-2 rounded-lg border border-[#d5e3df] p-3 dark:border-nexus-800">
                  <div className="flex flex-wrap items-center gap-3">
                    <div className="min-w-0 flex-1">
                      <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">
                        {d.typeName} <Badge tone={s.tone}>{s.label}</Badge>
                      </p>
                      <p className="truncate text-xs text-secondary">
                        {d.fileName} · {fileSizeLabel(d.sizeBytes)} · v{d.version} · uploaded {formatDate(d.uploadedAt)}
                      </p>
                      {d.reviewedAt ? (
                        <p className="text-xs text-secondary">
                          {d.status === "Verified" ? "Verified" : "Reviewed"} by {d.reviewedBy || "—"} on {formatDate(d.reviewedAt)}
                          {d.status === "Rejected" && d.reviewNote ? <span className="text-danger"> · {d.reviewNote}</span> : null}
                        </p>
                      ) : null}
                    </div>
                    <div className="flex flex-wrap gap-1.5">
                      <Button size="sm" variant="outline" disabled={viewer.busy} onClick={() => viewer.open(d)}>
                        View
                      </Button>
                      {d.status !== "Verified" ? (
                        <Button size="sm" disabled={busy} onClick={() => verify(d)}>
                          Verify
                        </Button>
                      ) : null}
                      {d.status !== "Rejected" ? (
                        <Button
                          size="sm"
                          variant="ghost"
                          disabled={busy}
                          onClick={() => {
                            setRejecting(d.id);
                            setNote("");
                          }}
                        >
                          Send back
                        </Button>
                      ) : null}
                    </div>
                  </div>
                  {rejecting === d.id ? (
                    <div className="space-y-2">
                      <Textarea
                        label="What is wrong?"
                        hint={`${d.studentName} gets your note by email and uploads a new file.`}
                        value={note}
                        onChange={(e) => setNote(e.target.value)}
                        rows={2}
                        maxLength={500}
                        placeholder="e.g. The CGPA does not match our records. Upload the transcript issued by the Controller of Examinations."
                      />
                      <div className="flex justify-end gap-2">
                        <Button size="sm" variant="ghost" onClick={() => setRejecting(null)}>
                          Cancel
                        </Button>
                        <Button size="sm" variant="danger" disabled={busy || !note.trim()} onClick={() => reject(d)}>
                          Send back
                        </Button>
                      </div>
                    </div>
                  ) : null}
                </div>
              );
            })}
          </div>
        ) : null}
      </Modal>
    </div>
  );
}
