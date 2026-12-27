"use client";

import { useState } from "react";
import Link from "next/link";
import { Badge, Button, DataTable, ErrorState, Input, Modal, PageHeader, StatusBadge, buttonClass } from "@/components/ui";
import { EMPTY_EDUCATION, EducationFields, educationBody, validateEducation } from "@/components/domain/EducationForm";
import { NoAccess } from "@/components/layout/InternshipShell";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { useDebounce } from "@/hooks/useApp";
import { api, qs } from "@/lib/api";
import { cn } from "@/lib/cn";
import { P } from "@/lib/internshipPermissions";
import { StudentModal } from "./_components/StudentModal";

const PROGRAMMES = [
  { key: "internship", label: "UGC Internship", has: (s) => Boolean(s.internship) },
  { key: "softSkill", label: "Soft Skill Training", has: (s) => Boolean(s.softSkill) },
  { key: "none", label: "Not in a programme", has: (s) => !s.internship && !s.softSkill },
];
const FILTERS = [{ key: "all", label: "All students", has: () => true }, ...PROGRAMMES];

/** Programme by programme, then batch, then name. With a filter on, its own programme's batch decides the order. */
function sortByProgramme(students, filter) {
  const keyed = students.map((s) => {
    const rank = filter === "all" ? PROGRAMMES.findIndex((p) => p.has(s)) : 0;
    const key = filter === "all" ? PROGRAMMES[rank].key : filter;
    return { s, rank, batch: s[key]?.batchName || "" };
  });
  keyed.sort((a, b) => a.rank - b.rank || a.batch.localeCompare(b.batch) || a.s.fullName.localeCompare(b.s.fullName));
  return keyed.map((k) => k.s);
}

/**
 * An institution account's own students: those who signed up and chose this institution, and those it added itself.
 * Adding one here makes the account; its education and documents follow in the student's window.
 */
export default function StudentsPage() {
  const { can } = useSession();
  const allowed = can(P.institutionStudents);
  const [search, setSearch] = useState("");
  const q = useDebounce(search.trim(), 300);
  const list = useApiQuery(allowed ? `/institution/students${qs({ search: q })}` : null);
  const [adding, setAdding] = useState(false);
  const [openId, setOpenId] = useState(null);
  const [filter, setFilter] = useState("all");

  if (!allowed) return <NoAccess what="students" />;

  const data = list.data;
  const all = data?.items || [];
  const current = FILTERS.find((f) => f.key === filter);
  const rows = sortByProgramme(all.filter(current.has), filter);
  return (
    <div className="space-y-4">
      <PageHeader
        title={data ? `Students · ${data.institution}` : "Students"}
        description="Students whose main education is at your institution. Add a student yourself, with education and documents, or open one who signed up."
        actions={
          <Button onClick={() => setAdding(true)} disabled={!data}>
            Add student
          </Button>
        }
      />
      <div className="max-w-sm">
        <Input label="Search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name, email or mobile number" />
      </div>
      <div role="group" aria-label="Filter by programme" className="flex flex-wrap gap-1.5">
        {FILTERS.map((f) => (
          <button
            key={f.key}
            type="button"
            aria-pressed={filter === f.key}
            onClick={() => setFilter(f.key)}
            className={cn(
              "inline-flex items-center gap-2 rounded-full border px-3 py-1.5 text-sm transition-colors",
              filter === f.key
                ? "border-ocean bg-ocean font-semibold text-white dark:border-sky dark:bg-sky dark:text-nexus-950"
                : "border-[#d5e3df] text-nexus-800 hover:border-ocean dark:border-nexus-700 dark:text-nexus-200",
            )}
          >
            {f.label}
            {data ? <span className="text-xs opacity-80">{all.filter(f.has).length}</span> : null}
          </button>
        ))}
      </div>

      {list.error ? (
        <ErrorState title="Could not load the students" description={list.error.message} action={<Button onClick={list.reload}>Try again</Button>} />
      ) : (
        <DataTable
          emptyMessage={!data ? "Loading…" : q ? "No student matches." : all.length ? "No student here." : "No students yet. Add the first one."}
          rows={rows}
          columns={[
            {
              key: "student",
              label: "Student",
              render: (s) => (
                <div className={s.isActive ? "" : "opacity-60"}>
                  <p className="font-medium">{s.fullName}</p>
                  <p className="text-xs text-secondary">{s.email}</p>
                  {s.phone ? <p className="text-xs text-secondary">{s.phone}</p> : null}
                </div>
              ),
            },
            {
              key: "programme",
              label: "Programme",
              render: (s) => (
                <div className="space-y-1.5">
                  <ProgrammeLine name="UGC Internship" entry={s.internship} />
                  <ProgrammeLine name="Soft Skill Training" entry={s.softSkill} />
                  {!s.internship && !s.softSkill ? <span className="text-secondary">—</span> : null}
                </div>
              ),
            },
            {
              key: "study",
              label: "Education",
              render: (s) => (
                <div>
                  <p className="max-w-40 whitespace-normal text-sm">{s.programme || "—"}</p>
                  <p className="text-xs text-secondary">
                    {[s.level, s.studyStatus === "Studying" && s.currentYear ? `year ${s.currentYear}` : s.studyStatus?.toLowerCase()].filter(Boolean).join(" · ")}
                  </p>
                </div>
              ),
            },
            {
              key: "docs",
              label: "Documents",
              render: (s) => (
                <div>
                  <Badge tone={s.identityVerified ? "green" : "amber"}>{s.identityVerified ? "Identity verified" : "Identity not verified"}</Badge>
                  <p className="mt-1 text-xs text-secondary">
                    {s.verified} of {s.documents} verified
                  </p>
                  {s.waiting ? <p className="text-xs text-opportunity-dark">{s.waiting} waiting</p> : null}
                </div>
              ),
            },
            {
              key: "act",
              label: <span className="sr-only">Actions</span>,
              render: (s) => (
                <div className="flex flex-wrap justify-end gap-1.5">
                  <Button size="sm" variant="outline" onClick={() => setOpenId(s.id)}>
                    Documents
                  </Button>
                  {can(P.institutionAct) ? (
                    <Link href={`/students/${s.id}`} className={buttonClass({ size: "sm", variant: "outline" })}>
                      Programmes
                    </Link>
                  ) : null}
                </div>
              ),
            },
          ]}
        />
      )}

      {adding ? (
        <AddStudentModal
          institution={data.institution}
          onClose={() => setAdding(false)}
          onCreated={(created) => {
            setAdding(false);
            list.reload();
            setOpenId(created.id);
          }}
        />
      ) : null}
      {openId ? <StudentModal id={openId} onClose={() => setOpenId(null)} onChanged={list.reload} /> : null}
    </div>
  );
}

function ProgrammeLine({ name, entry }) {
  if (!entry) return null;
  return (
    <div>
      <p className="flex items-center gap-2 text-sm">
        {name} <StatusBadge status={entry.status} />
      </p>
      <p className="max-w-56 truncate text-xs text-secondary" title={entry.batchName}>
        {entry.batchName}
      </p>
    </div>
  );
}

function AddStudentModal({ institution, onClose, onCreated }) {
  const { run, busy } = useAction();
  const [account, setAccount] = useState({ fullName: "", email: "", phone: "", password: "" });
  const [education, setEducation] = useState({ ...EMPTY_EDUCATION, isMain: true });
  const [errors, setErrors] = useState({});
  const [error, setError] = useState("");
  const setField = (k) => (e) => setAccount((a) => ({ ...a, [k]: e.target.value }));
  const setLine = (key) => (value) => {
    setEducation((f) => ({ ...f, [key]: value }));
    if (errors[key]) setErrors((x) => ({ ...x, [key]: undefined }));
  };

  const save = async (e) => {
    e.preventDefault();
    const found = validateEducation(education, institution);
    setErrors(found);
    setError("");
    if (Object.keys(found).length) return;
    try {
      const created = await run(() => api.post("/institution/students", { ...account, education: educationBody(education) }), "Student added", { silentError: true });
      onCreated(created);
    } catch (err) {
      setError(err.message);
    }
  };

  return (
    <Modal open onClose={onClose} title="Add student" description="Creates the student's account. Add their documents in the next step." size="lg">
      <form onSubmit={save} className="space-y-5" noValidate>
        <div className="grid gap-4 sm:grid-cols-2">
          <Input label="Full name" value={account.fullName} onChange={setField("fullName")} maxLength={150} required />
          <Input label="Email" type="email" value={account.email} onChange={setField("email")} required />
          <Input label="Mobile number" value={account.phone} onChange={setField("phone")} placeholder="01712345678" required />
          <Input
            label="Initial password"
            type="password"
            autoComplete="new-password"
            value={account.password}
            onChange={setField("password")}
            hint="At least 6 characters with a digit. It is emailed with the sign-in details."
            required
          />
        </div>
        <fieldset className="space-y-3 rounded-xl border border-slate-200 p-4 dark:border-slate-700">
          <legend className="px-1 text-sm font-medium">Education at your institution</legend>
          <EducationFields form={education} errors={errors} set={setLine} institution={institution} />
        </fieldset>
        {error ? (
          <p role="alert" className="text-sm text-danger">
            {error}
          </p>
        ) : null}
        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={onClose} disabled={busy}>
            Cancel
          </Button>
          <Button type="submit" disabled={busy}>
            {busy ? "Saving…" : "Add student"}
          </Button>
        </div>
      </form>
    </Modal>
  );
}
