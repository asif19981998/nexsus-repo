"use client";

import { useRef, useState } from "react";
import { Badge, Button, ErrorState, Modal } from "@/components/ui";
import { EMPTY_EDUCATION, EducationModal, LEVEL_LABEL, monthLabel, toForm } from "@/components/domain/EducationForm";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { P } from "@/lib/internshipPermissions";
import { useOpenDocument } from "@/hooks/useOpenDocument";
import { api } from "@/lib/api";
import { fileSizeLabel, formatDate } from "@/lib/formatters";

const CATEGORIES = ["Identity", "Academic", "Career", "Other"];
const STATUS = {
  Submitted: { tone: "amber", label: "To verify" },
  Verified: { tone: "green", label: "Verified" },
  Rejected: { tone: "red", label: "Sent back" },
};

function Heading({ children, action }) {
  return (
    <div className="flex items-center justify-between gap-2">
      <h3 className="text-xs font-semibold tracking-[0.14em] text-nexus-500 uppercase">{children}</h3>
      {action}
    </div>
  );
}

/** One of the institution's students: what each programme still needs, their education lines and their documents. */
export function StudentModal({ id, onClose, onChanged }) {
  const path = `/institution/students/${id}`;
  const detail = useApiQuery(path);
  const { run, busy } = useAction();
  const viewer = useOpenDocument();
  const [editing, setEditing] = useState(null); // { id?, form }
  const s = detail.data;

  const after = (updated) => {
    detail.setData(updated);
    onChanged();
  };
  const removeEducation = async (e) => {
    const saved = await run(() => api.delete(`${path}/educations/${e.id}`), "Education removed");
    if (saved) after(saved);
  };

  if (editing)
    return (
      <EducationModal
        id={editing.id}
        initial={editing.form}
        canBeMain={!s.mainLocked}
        basePath={`${path}/educations`}
        institution={s.institution}
        onClose={() => setEditing(null)}
        onSaved={(saved) => {
          setEditing(null);
          after(saved);
        }}
      />
    );

  return (
    <Modal open onClose={onClose} title={s?.fullName || "Student"} description={s ? [s.email, s.phone].filter(Boolean).join(" · ") : ""} size="xl">
      {detail.error ? (
        <ErrorState title="Could not load the student" description={detail.error.message} action={<Button onClick={detail.reload}>Try again</Button>} />
      ) : !s ? (
        <p className="text-sm text-secondary">Loading…</p>
      ) : (
        <div className="space-y-6">
          <section className="space-y-2">
            <Heading>Documents each programme needs</Heading>
            {s.checklists.map((c) => (
              <div key={c.module} className="rounded-lg border border-[#d5e3df] p-3 text-sm dark:border-nexus-800">
                <p className="flex flex-wrap items-center gap-2 font-medium">
                  {c.moduleName} <Badge tone={c.ready ? "green" : "amber"}>{c.ready ? "Complete" : `${c.missing.length} missing`}</Badge>
                </p>
                {c.ready ? null : <p className="mt-1 text-xs text-secondary">{c.missing.join(" · ")}</p>}
              </div>
            ))}
          </section>

          <section className="space-y-2">
            <Heading
              action={
                <Button size="sm" variant="outline" onClick={() => setEditing({ form: { ...EMPTY_EDUCATION, level: "Hsc", status: "Completed" } })}>
                  Add education
                </Button>
              }
            >
              Education
            </Heading>
            {s.mainLocked ? <p className="text-xs text-secondary">An application in progress relies on the main line, so it is locked.</p> : null}
            {s.educations.map((e) => (
              <div key={e.id} className="flex flex-wrap items-center gap-3 rounded-lg border border-[#d5e3df] p-3 dark:border-nexus-800">
                <div className="min-w-0 flex-1">
                  <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">
                    {LEVEL_LABEL[e.level] || e.level} {e.isMain ? <Badge tone="teal">Main</Badge> : null}
                  </p>
                  <p className="text-xs text-secondary">
                    {[e.institution, e.programme, e.status === "Studying" && e.currentYear ? `Year ${e.currentYear}` : e.status, monthLabel(e.resultMonth), e.result]
                      .filter(Boolean)
                      .join(" · ")}
                  </p>
                </div>
                <Button size="sm" variant="outline" disabled={busy || (e.isMain && s.mainLocked)} onClick={() => setEditing({ id: e.id, form: toForm(e) })}>
                  Edit
                </Button>
                {e.isMain ? null : (
                  <Button size="sm" variant="ghost" disabled={busy} onClick={() => removeEducation(e)}>
                    Remove
                  </Button>
                )}
              </div>
            ))}
          </section>

          <section className="space-y-2">
            <Heading>Documents</Heading>
            <DocumentRows path={path} student={s} viewer={viewer} onUploaded={after} />
            {s.documents.some((d) => d.status === "Submitted") ? (
              <p className="text-xs text-secondary">Files the student uploaded are verified on the Document verification page.</p>
            ) : null}
          </section>
        </div>
      )}
    </Modal>
  );
}

/** Document type id → the programmes asking for it, with whether it is still required once an alternative is verified. */
function programmeNeeds(checklists) {
  const map = {};
  for (const c of checklists)
    for (const row of c.rows)
      for (const t of row.types) {
        const covered = row.met && row.document?.documentTypeId !== t.id;
        (map[t.id] ||= []).push({ programme: c.moduleName, required: row.required && !covered, anyOne: row.types.length > 1 && !row.met });
      }
  return map;
}

/** Every document a student can have, one row each, so what is missing and where to upload it shows at a glance. */
function DocumentRows({ path, student, viewer, onUploaded }) {
  const { can } = useSession();
  const types = useApiQuery("/document-types");
  if (types.error)
    return <ErrorState title="Could not load the document list" description={types.error.message} action={<Button onClick={types.reload}>Try again</Button>} />;
  if (!types.data) return <p className="text-sm text-secondary">Loading…</p>;

  const needs = programmeNeeds(student.checklists);
  const byType = Object.fromEntries(student.documents.map((d) => [d.documentTypeId, d]));
  const shown = types.data.filter((t) => t.reviewedByInstitution || byType[t.id]);
  return (
    <div className="space-y-4">
      <p className="text-xs text-secondary">
        {can(P.institutionReview) ? "What you upload is marked verified at once, so check it first." : "What you upload waits for your institution to verify it."}
      </p>
      {CATEGORIES.map((category) => {
        const rows = shown.filter((t) => t.category === category);
        if (!rows.length) return null;
        return (
          <div key={category} className="space-y-2">
            <h4 className="text-xs font-semibold text-secondary">{category}</h4>
            {rows.map((t) => (
              <DocumentRow key={t.id} path={path} type={t} doc={byType[t.id]} needs={needs[t.id] || []} viewer={viewer} onUploaded={onUploaded} />
            ))}
          </div>
        );
      })}
    </div>
  );
}

/** One document type: choose a file, check its name, then upload. Uploading again replaces the current file. */
function DocumentRow({ path, type, doc, needs, viewer, onUploaded }) {
  const { run, busy } = useAction();
  const input = useRef(null);
  const [file, setFile] = useState(null);
  const [error, setError] = useState("");
  const status = doc ? STATUS[doc.status] || { tone: "slate", label: doc.status } : null;

  const pick = (e) => {
    const f = e.target.files?.[0] || null;
    e.target.value = ""; // lets the same file be chosen again
    if (!f) return;
    const tooBig = f.size > type.maxBytes;
    setError(tooBig ? `${type.name} can be at most ${fileSizeLabel(type.maxBytes)}.` : "");
    setFile(tooBig ? null : f);
  };
  const upload = async () => {
    setError("");
    const body = new FormData();
    body.append("documentTypeId", String(type.id));
    body.append("file", file);
    try {
      const saved = await run(() => api.upload(`${path}/documents`, body), `${type.name} added`, { silentError: true });
      setFile(null);
      onUploaded(saved);
    } catch (err) {
      setError(err.message);
    }
  };

  return (
    <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[#d5e3df] p-3 dark:border-nexus-800">
      <div className="min-w-0 flex-1">
        <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">
          {type.name} {status ? <Badge tone={status.tone}>{status.label}</Badge> : <Badge tone="slate">Not uploaded</Badge>}
        </p>
        <p className="truncate text-xs text-secondary">
          {doc
            ? `${doc.fileName} · ${fileSizeLabel(doc.sizeBytes)} · ${formatDate(doc.uploadedAt)}${doc.reviewedBy ? ` · checked by ${doc.reviewedBy}` : ""}`
            : `${type.extensions.join(", ")}, up to ${fileSizeLabel(type.maxBytes)}`}
        </p>
        {needs.map((n) => (
          <p key={n.programme} className="text-xs text-secondary">
            <span className={n.required ? "font-semibold text-danger" : "font-semibold"}>{n.required ? "Required" : "Optional"}</span> for {n.programme}
            {n.required && n.anyOne ? " (any one identity document)" : ""}
          </p>
        ))}
        {doc?.status === "Rejected" && doc.reviewNote ? <p className="text-xs text-danger">{doc.reviewNote}</p> : null}
        {file ? (
          <p className="mt-1 text-xs font-medium break-all">
            Chosen: {file.name} · {fileSizeLabel(file.size)}
          </p>
        ) : null}
        {error ? (
          <p role="alert" className="text-xs text-danger">
            {error}
          </p>
        ) : null}
      </div>
      <input ref={input} type="file" className="hidden" aria-label={`File for ${type.name}`} accept={type.extensions.join(",")} onChange={pick} />
      <div className="flex flex-wrap gap-1.5">
        {file ? (
          <>
            <Button size="sm" disabled={busy} onClick={upload}>
              {busy ? "Uploading…" : "Confirm upload"}
            </Button>
            <Button size="sm" variant="ghost" disabled={busy} onClick={() => setFile(null)}>
              Cancel
            </Button>
          </>
        ) : (
          <>
            {doc ? (
              <Button size="sm" variant="outline" disabled={viewer.busy} onClick={() => viewer.open(doc)}>
                View
              </Button>
            ) : null}
            <Button size="sm" variant={doc ? "outline" : "primary"} onClick={() => input.current?.click()}>
              {doc ? "Replace" : "Upload"}
            </Button>
          </>
        )}
      </div>
    </div>
  );
}
