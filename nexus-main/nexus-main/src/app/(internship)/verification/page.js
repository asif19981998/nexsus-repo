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

/**
 * An institution account's queue: the university documents (transcript, studentship and degree certificates,
 * student ID) of students whose main education is at this institution. Verifying one lets the student use it in
 * their applications; sending it back asks for a new file.
 */
export default function VerificationPage() {
  const { can } = useSession();
  const allowed = can(P.institutionReview);
  const [status, setStatus] = useState("Submitted");
  const queue = useApiQuery(allowed ? `/institution/documents${qs({ status: status === "all" ? "all" : status })}` : null);
  const { run, busy } = useAction();
  const viewer = useOpenDocument();
  const [rejecting, setRejecting] = useState(null);
  const [note, setNote] = useState("");

  if (!allowed) return <NoAccess what="document verification" />;

  const data = queue.data;
  const verify = async (d) => {
    if (await run(() => api.post(`/documents/${d.id}/verify`), `${d.typeName} of ${d.studentName} verified`)) queue.reload();
  };
  const reject = async () => {
    if (await run(() => api.post(`/documents/${rejecting.id}/reject`, { note }), `${rejecting.typeName} sent back to ${rejecting.studentName}`)) {
      setRejecting(null);
      setNote("");
      queue.reload();
    }
  };

  return (
    <div className="space-y-4">
      <PageHeader
        title={data ? `Document verification · ${data.institution}` : "Document verification"}
        description="Your students' university documents. Check each file against your records: verify it so the student can use it in their applications, or send it back with what is wrong."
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
          rows={data?.items || []}
          columns={[
            {
              key: "student",
              label: "Student",
              render: (d) => (
                <div>
                  <p className="font-medium">{d.studentName}</p>
                  <p className="text-xs text-secondary">{[d.studentEmail, d.studentPhone].filter(Boolean).join(" · ")}</p>
                </div>
              ),
            },
            {
              key: "study",
              label: "Programme",
              render: (d) => (
                <div>
                  <p className="text-sm">{d.programme || "—"}</p>
                  <p className="text-xs text-secondary">{studyLine(d)}</p>
                </div>
              ),
            },
            {
              key: "doc",
              label: "Document",
              render: (d) => (
                <div className="min-w-0">
                  <p className="text-sm font-medium">{d.typeName}</p>
                  <p className="truncate text-xs text-secondary">
                    {d.fileName} · {fileSizeLabel(d.sizeBytes)} · v{d.version} · {formatDate(d.uploadedAt)}
                  </p>
                </div>
              ),
            },
            {
              key: "status",
              label: "Status",
              render: (d) => {
                const s = STATUS[d.status] || { tone: "slate", label: d.status };
                return (
                  <div>
                    <Badge tone={s.tone}>{s.label}</Badge>
                    {d.reviewedAt ? (
                      <p className="mt-1 text-xs text-secondary">
                        {d.reviewedBy || "—"} · {formatDate(d.reviewedAt)}
                      </p>
                    ) : null}
                    {d.status === "Rejected" && d.reviewNote ? <p className="text-xs text-danger">{d.reviewNote}</p> : null}
                  </div>
                );
              },
            },
            {
              key: "act",
              label: <span className="sr-only">Actions</span>,
              render: (d) => (
                <div className="flex flex-wrap justify-end gap-1.5">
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
                        setRejecting(d);
                        setNote("");
                      }}
                    >
                      Send back
                    </Button>
                  ) : null}
                </div>
              ),
            },
          ]}
        />
      )}

      <Modal
        open={Boolean(rejecting)}
        onClose={() => setRejecting(null)}
        title={rejecting ? `Send back ${rejecting.typeName}` : ""}
        description={rejecting ? `${rejecting.studentName} gets your note by email and uploads a new file.` : ""}
        size="sm"
      >
        <div className="space-y-3">
          <Textarea
            label="What is wrong?"
            value={note}
            onChange={(e) => setNote(e.target.value)}
            rows={3}
            maxLength={500}
            placeholder="e.g. The CGPA does not match our records. Upload the transcript issued by the Controller of Examinations."
          />
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={() => setRejecting(null)}>
              Cancel
            </Button>
            <Button variant="danger" disabled={busy || !note.trim()} onClick={reject}>
              Send back
            </Button>
          </div>
        </div>
      </Modal>
    </div>
  );
}
