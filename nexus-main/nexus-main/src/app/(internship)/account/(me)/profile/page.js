"use client";

import { useState } from "react";
import Link from "next/link";
import { CheckCircle2, Circle, GraduationCap, Lock, ShieldAlert, ShieldCheck, Star } from "lucide-react";
import { Badge, Button, ConfirmDialog, EmptyState, ErrorState, Input, SearchSelect } from "@/components/ui";
import { ClauseInfo } from "@/components/ui/ClauseInfo";
import { LuxuryLoader } from "@/components/brand/LuxuryLoader";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { P, isApplicant, isTrainer, roleLabel } from "@/lib/internshipPermissions";
import { SP, TRAINER_TONE } from "@/lib/softskillPermissions";
import { formatDate } from "@/lib/formatters";
import { cn } from "@/lib/cn";
import { renderClauses } from "@/components/ui/clauseText";
import { EMPTY_EDUCATION, EducationModal, LEVEL_LABEL, TERTIARY, monthLabel, toForm } from "@/components/domain/EducationForm";
import { PayoutAccountSection } from "@/components/domain/Payout";

function Section({ title, description, aside, children }) {
  return (
    <section className="card-surface space-y-4 p-5 text-sm">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h3 className="text-sm font-semibold uppercase tracking-wide text-slate-600 dark:text-slate-300">{title}</h3>
          {description ? <p className="mt-1 text-xs text-secondary">{description}</p> : null}
        </div>
        {aside}
      </div>
      {children}
    </section>
  );
}

function Fact({ label, children }) {
  return (
    <div>
      <dt className="text-xs text-secondary">{label}</dt>
      <dd className="font-medium break-words">{children || "—"}</dd>
    </div>
  );
}

/** The person's profile. It belongs to the account, so every programme (internship now, training and jobs later) reads it. */
export default function MyProfilePage() {
  const { can } = useSession();
  const profile = useApiQuery("/me/profile");
  const { run, busy } = useAction();
  const [editing, setEditing] = useState(null); // { id?, form }
  const [removing, setRemoving] = useState(null);

  if (profile.error)
    return <ErrorState title="Could not load your profile" description={profile.error.message} action={<Button onClick={profile.reload}>Try again</Button>} />;
  if (!profile.data) return <LuxuryLoader variant="compact" label="Loading your profile" />;

  const p = profile.data;
  if (!isApplicant(can)) return <StaffProfile p={p} />;
  if (isTrainer(can)) return <TrainerProfile p={p} onSaved={profile.setData} />;
  const student = p.identityVerified !== null && p.identityVerified !== undefined;
  const main = p.educations.find((e) => e.isMain);

  const setMain = async (e) => {
    const saved = await run(() => api.post(`/me/educations/${e.id}/main`), "Main education changed");
    if (saved) profile.setData(saved);
  };
  const remove = async () => {
    const saved = await run(() => api.delete(`/me/educations/${removing.id}`), "Education removed");
    setRemoving(null);
    if (saved) profile.setData(saved);
  };

  return (
    <div className="space-y-4">
      <div className="grid gap-4 lg:grid-cols-3">
        <div className="lg:col-span-2">
          <Section
            title={<>Education <ClauseInfo scheme="internship" clause="cl.7" note="The UGC Internship's eligibility check reads your main education line." /></>}
            description="Add each level you studied. Mark your bachelor's degree or higher as the main line: the UGC Internship's eligibility check reads it. Your institution verifies your documents against it, so changing it sends your academic documents for verification again."
            aside={
              <Button size="sm" onClick={() => setEditing({ form: { ...EMPTY_EDUCATION, isMain: !main } })}>
                Add education
              </Button>
            }
          >
            {p.mainLocked ? (
              <p className="flex items-start gap-2 rounded-lg bg-[#f7f1e6] p-3 text-xs text-opportunity-dark">
                <Lock className="mt-0.5 h-3.5 w-3.5 shrink-0" />
                An application in progress relies on your main education, so that line is locked. Other lines can still change.
              </p>
            ) : null}
            {!main && p.educations.some((e) => TERTIARY.includes(e.level)) ? (
              <p className="rounded-lg bg-[#f7f1e6] p-3 text-xs text-opportunity-dark">Choose which degree is your main line.</p>
            ) : null}

            {p.educations.length ? (
              <ul className="space-y-2">
                {p.educations.map((e) => {
                  const locked = e.isMain && p.mainLocked;
                  return (
                    <li
                      key={e.id}
                      className={cn(
                        "flex flex-wrap items-start gap-3 rounded-lg border p-3",
                        e.isMain ? "border-ocean/60" : "border-[#d5e3df] dark:border-nexus-800",
                      )}
                    >
                      <GraduationCap className="mt-0.5 h-5 w-5 shrink-0 text-nexus-600" />
                      <div className="min-w-0 flex-1">
                        <p className="flex flex-wrap items-center gap-2 font-semibold">
                          {LEVEL_LABEL[e.level] || e.level}
                          {e.isMain ? <Badge tone="teal">Main</Badge> : null}
                          <Badge tone={e.status === "Completed" ? "green" : "blue"}>{e.status === "Completed" ? "Completed" : "Studying"}</Badge>
                        </p>
                        <p className="text-sm">{[e.institution, e.programme].filter(Boolean).join(" · ")}</p>
                        <p className="text-xs text-secondary">
                          {[
                            e.status === "Studying" && e.currentYear ? `Year ${e.currentYear}` : null,
                            e.resultMonth ? `${e.status === "Completed" ? "Result" : "Expected"} ${monthLabel(e.resultMonth)}` : null,
                            e.result,
                          ]
                            .filter(Boolean)
                            .join(" · ") || "—"}
                        </p>
                      </div>
                      <div className="flex flex-wrap gap-1.5">
                        {!e.isMain && TERTIARY.includes(e.level) ? (
                          <Button size="sm" variant="ghost" disabled={busy || p.mainLocked} onClick={() => setMain(e)}>
                            <Star className="h-3.5 w-3.5" /> Make main
                          </Button>
                        ) : null}
                        <Button size="sm" variant="outline" disabled={busy || locked} onClick={() => setEditing({ id: e.id, form: toForm(e) })}>
                          Edit
                        </Button>
                        <Button size="sm" variant="ghost" disabled={busy || locked} onClick={() => setRemoving(e)}>
                          Remove
                        </Button>
                      </div>
                    </li>
                  );
                })}
              </ul>
            ) : (
              <EmptyState title="No education added" description="Add your current or latest degree first; programmes check it before you apply." />
            )}
          </Section>
        </div>

        <div className="space-y-4">
          <Section title="Account" description="Set when the account was created.">
            <dl className="space-y-3">
              <Fact label="Full name">{p.fullName}</Fact>
              <Fact label="Email">{p.email}</Fact>
              <Fact label="Mobile number">{p.phone}</Fact>
              <Fact label="Role">{p.role ? roleLabel(p.role) : null}</Fact>
            </dl>
          </Section>

          {student ? (
            <Section title="Identity" aside={<Badge tone={p.identityVerified ? "green" : "amber"}>{p.identityVerified ? "Verified" : "Not verified"}</Badge>}>
              <p className="flex items-start gap-2 text-xs text-secondary">
                {p.identityVerified ? (
                  <ShieldCheck className="mt-0.5 h-4 w-4 shrink-0 text-success" />
                ) : (
                  <ShieldAlert className="mt-0.5 h-4 w-4 shrink-0 text-opportunity-dark" />
                )}
                <span>
                  {p.identityVerified ? (
                    "Your identity is verified. Every programme accepts it."
                  ) : (
                    <>
                      Upload your National ID, birth registration or passport in{" "}
                      <Link href="/account/documents" className="font-medium text-nexus-700 hover:underline dark:text-nexus-300">
                        My documents
                      </Link>
                      . Your institution verifies it once, for every programme.
                    </>
                  )}
                </span>
              </p>
            </Section>
          ) : null}

          {student ? <PayoutAccountSection Section={Section} /> : null}

          {student && can([P.programmeView, P.selfView, SP.programmeView, SP.selfView]) ? (
            <Link href="/programmes" className="block text-center text-sm font-medium text-nexus-700 hover:underline dark:text-nexus-300">
              Check which programmes you qualify for →
            </Link>
          ) : null}
        </div>
      </div>

      {editing ? (
        <EducationModal
          id={editing.id}
          initial={editing.form}
          canBeMain={!p.mainLocked || !main}
          onClose={() => setEditing(null)}
          onSaved={(saved) => {
            profile.setData(saved);
            setEditing(null);
          }}
        />
      ) : null}

      <ConfirmDialog
        open={Boolean(removing)}
        onClose={() => setRemoving(null)}
        onConfirm={remove}
        loading={busy}
        danger
        title="Remove this education?"
        description={removing ? `${LEVEL_LABEL[removing.level] || removing.level}, ${removing.institution}.` : ""}
        confirmLabel="Remove"
      />
    </div>
  );
}

/** Staff do not apply to programmes: their profile is the account alone, with no education, identity or documents. */
function StaffProfile({ p }) {
  const { user, can } = useSession();
  // Coordinators and monitors are paid honoraria (Soft Skill cl.17), so they need somewhere to be paid.
  const paid = can([SP.universityGroupCoordinate, SP.monitorVisit]);
  return (
    <div className="max-w-xl space-y-4">
      <Section title="Account" description="Set by the administrator. Ask them if something here is wrong.">
        <dl className="grid gap-3 sm:grid-cols-2">
          <Fact label="Full name">{p.fullName}</Fact>
          <Fact label="Role">{p.role ? roleLabel(p.role) : null}</Fact>
          <Fact label="Email">{p.email}</Fact>
          <Fact label="Mobile number">{p.phone}</Fact>
          <Fact label="Designation">{user?.designation}</Fact>
          <Fact label="Department">{user?.department}</Fact>
        </dl>
      </Section>
      {paid ? <PayoutAccountSection Section={Section} /> : null}
    </div>
  );
}

/**
 * A university teacher's profile: the account and the workplace the Soft Skill trainer registration reads (cl.12 ক).
 * The university locks once a registration is waiting or approved, because the Commission reviewed it against that university.
 */
function TrainerProfile({ p, onSaved }) {
  const universities = useApiQuery("/universities");
  const { run, busy } = useAction();
  const t = p.trainer || {};
  const [form, setForm] = useState({
    universityId: t.universityId ? String(t.universityId) : "",
    designation: t.designation || "",
    academicDepartment: t.academicDepartment || "",
    employeeId: t.employeeId || "",
  });
  const [error, setError] = useState("");
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.value }));
  const options = (universities.data || []).map((u) => ({ value: String(u.id), label: u.name, sub: u.shortName, search: u.nameBn || "" }));

  const save = async (e) => {
    e.preventDefault();
    setError("");
    try {
      const saved = await run(
        () =>
          api.put("/me/trainer-profile", {
            universityId: form.universityId ? Number(form.universityId) : null,
            designation: form.designation.trim(),
            academicDepartment: form.academicDepartment.trim() || null,
            employeeId: form.employeeId.trim() || null,
          }),
        "Workplace saved",
        { silentError: true },
      );
      if (saved) onSaved(saved);
    } catch (err) {
      setError(err.message);
    }
  };

  return (
    <div className="grid gap-4 lg:grid-cols-3">
      <div className="lg:col-span-2">
        <Section
          title={<>Workplace <ClauseInfo scheme="softskill" clause="cl.12 ক" note="Soft Skill trainers are the university's own teachers." /></>}
          description="Soft Skill trainers are the university's own teachers. Your trainer registration and university groups follow this university."
          aside={t.university ? <Badge tone={t.universityIsPublic ? "green" : "amber"}>{t.universityIsPublic ? "Public university" : "Not public"}</Badge> : null}
        >
          {p.trainerLocked ? (
            <p className="flex items-start gap-2 rounded-lg bg-[#f7f1e6] p-3 text-xs text-opportunity-dark">
              <Lock className="mt-0.5 h-3.5 w-3.5 shrink-0" />
              Your trainer registration names this university, so it cannot change. Ask the administrator if you moved.
            </p>
          ) : null}
          <form onSubmit={save} className="space-y-4" noValidate>
            {p.trainerLocked ? (
              <Fact label="University">{t.university}</Fact>
            ) : (
              <div className="space-y-1">
                <p className="text-sm font-medium">University</p>
                <SearchSelect
                  value={form.universityId}
                  onChange={(v) => setForm((f) => ({ ...f, universityId: v }))}
                  options={options}
                  placeholder={universities.data ? "Search your university…" : "Loading…"}
                />
              </div>
            )}
            <div className="grid gap-4 sm:grid-cols-2">
              <Input label="Designation" value={form.designation} onChange={set("designation")} placeholder="e.g. Assistant Professor" maxLength={150} required />
              <Input label="Department" value={form.academicDepartment} onChange={set("academicDepartment")} placeholder="e.g. Department of English" maxLength={150} />
              <Input label="Staff id (optional)" value={form.employeeId} onChange={set("employeeId")} maxLength={50} />
            </div>
            {error ? (
              <p role="alert" className="rounded-lg bg-red-50 p-2 text-sm text-danger">
                {error}
              </p>
            ) : null}
            <div className="flex justify-end">
              <Button type="submit" disabled={busy}>
                {busy ? "Saving…" : "Save workplace"}
              </Button>
            </div>
          </form>
        </Section>
      </div>
      <div className="space-y-4">
        <Section title="Account" description="Set when the account was created.">
          <dl className="space-y-3">
            <Fact label="Full name">{p.fullName}</Fact>
            <Fact label="Email">{p.email}</Fact>
            <Fact label="Mobile number">{p.phone}</Fact>
            <Fact label="Role">{p.role ? roleLabel(p.role) : null}</Fact>
          </dl>
        </Section>
        <PayoutAccountSection Section={Section} />
        <TrainerRegistration />
        <TrainerDocuments />
      </div>
    </div>
  );
}

/** Where the trainer registration stands (cl.12 খ): the Commission approves it and records the Training of Trainers. */
function TrainerRegistration() {
  const mine = useApiQuery("/softskill/trainers/me");
  const reg = mine.data?.registration;
  return (
    <Section
      title="Trainer registration"
      aside={mine.data ? <Badge tone={reg ? TRAINER_TONE[reg.status] || "slate" : "amber"}>{reg ? reg.status : "Not registered"}</Badge> : null}
    >
      {mine.error ? (
        <p className="text-xs text-danger">{renderClauses(mine.error.message)}</p>
      ) : !mine.data ? (
        <p className="text-xs text-secondary">Loading…</p>
      ) : reg ? (
        <dl className="space-y-3">
          <Fact label="Applied">{formatDate(reg.appliedAt)}</Fact>
          <Fact label="Training of Trainers">{reg.totCompleted ? `Completed ${formatDate(reg.totCompletedOn)}` : "Not recorded yet"}</Fact>
          <Fact label="Can take sessions">{reg.canTrain ? "Yes" : "Not yet"}</Fact>
        </dl>
      ) : (
        <p className="text-xs text-secondary">Save your workplace and upload the documents below, then send your registration to the Commission.</p>
      )}
      <Link href="/softskill/trainer" className="block text-sm font-medium text-nexus-700 hover:underline dark:text-nexus-300">
        {reg ? "Open my training work →" : "Register as a trainer →"}
      </Link>
    </Section>
  );
}

/** The trainer registration's document checklist, against the person's library. */
function TrainerDocuments() {
  const reqs = useApiQuery("/me/requirements");
  const list = reqs.data?.find((m) => m.module === "softskill-trainer");
  if (reqs.error || (reqs.data && !list)) return null;
  return (
    <Section
      title="Registration documents"
      aside={list ? <Badge tone={list.ready ? "green" : "amber"}>{list.ready ? "Complete" : `${list.missing.length} missing`}</Badge> : null}
    >
      {!list ? (
        <p className="text-xs text-secondary">Loading…</p>
      ) : (
        <ul className="space-y-2">
          {list.rows.map((r) => (
            <li key={r.groupKey} className="flex items-start gap-2 text-xs">
              {r.met ? (
                <CheckCircle2 className="mt-0.5 h-4 w-4 shrink-0 text-success" />
              ) : (
                <Circle className={cn("mt-0.5 h-4 w-4 shrink-0", r.required ? "text-opportunity-dark" : "text-slate-400")} />
              )}
              <span>
                <span className="font-medium">{r.types.map((t) => t.name).join(" or ")}</span>
                {r.required ? null : <span className="text-secondary"> (optional)</span>}
                {r.note ? <span className="block text-secondary">{r.note}</span> : null}
              </span>
            </li>
          ))}
        </ul>
      )}
      <Link href="/account/documents" className="block text-sm font-medium text-nexus-700 hover:underline dark:text-nexus-300">
        Upload in My documents →
      </Link>
    </Section>
  );
}
