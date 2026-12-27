"use client";

import { useState } from "react";
import Link from "next/link";
import { Badge, Button, Checkbox, DataTable, EmptyState, ErrorState, Input, Modal, SearchSelect, Select, StatusBadge, Textarea, buttonClass } from "@/components/ui";
import { ClauseInfo } from "@/components/ui/ClauseInfo";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { formatCurrency } from "@/lib/formatters";
import { isInstitution } from "@/lib/internshipPermissions";
import { SP } from "@/lib/softskillPermissions";
import { Card, ErrorText, period } from "../../_components/ui";

export const NEXT = {
  Draft: { to: "Applications open", label: "Open applications" },
  "Applications open": { to: "Selection", label: "Close & start selection" },
  Selection: { to: "Running", label: "Start training" },
  Running: { to: "Completed", label: "Mark completed" },
};

/** Statuses a batch can still be edited in. The server applies the same rules. */
export const EDITABLE = ["Draft", "Applications open", "Selection", "Running"];

export const batchHref = (id) => `/softskill/manage/batches/${id}`;

/**
 * Edit a batch's own fields (mirrors SoftSkillBatchService.UpdateAsync): the application window locks once selection
 * starts, the start date once training runs. Calls `onSaved(batchDto)` after the server accepts it.
 */
export function EditBatchModal({ batch, policy, onClose, onSaved }) {
  const { run, busy } = useAction();
  const [form, setForm] = useState({
    name: batch.name,
    applyFrom: batch.applyFrom || "",
    applyTo: batch.applyTo || "",
    startDate: batch.startDate || "",
    monthlyStipend: String(batch.monthlyStipend),
    note: batch.note || "",
  });
  const [formError, setFormError] = useState("");
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.value }));
  const windowLocked = ["Selection", "Running"].includes(batch.status);
  const startLocked = batch.status === "Running";

  const submit = async () => {
    setFormError("");
    try {
      const saved = await run(
        () =>
          api.put(`/softskill/batches/${batch.id}`, {
            name: form.name,
            applyFrom: form.applyFrom || null,
            applyTo: form.applyTo || null,
            startDate: form.startDate || null,
            monthlyStipend: form.monthlyStipend === "" ? null : Number(form.monthlyStipend),
            note: form.note,
          }),
        "Batch updated",
        { silentError: true },
      );
      if (saved) onSaved(saved);
    } catch (e) {
      setFormError(e.message);
    }
  };

  const description = startLocked
    ? "Training is running: only the name, stipend and note can change."
    : windowLocked
      ? "Applications have closed: the application window can no longer change. Planned sessions and visits must stay inside the new dates."
      : <>Training lasts {policy.durationMonths} months from the start date <ClauseInfo scheme="softskill" clause="cl.8" />. Planned sessions and visits must stay inside the new dates.</>;

  return (
    <Modal open onClose={onClose} title={`Edit ${batch.name}`} description={description} size="lg">
      <div className="space-y-4">
        <Input label="Batch name" value={form.name} onChange={set("name")} required />
        <div className="grid gap-4 sm:grid-cols-2">
          <Input label="Applications open" type="date" value={form.applyFrom} onChange={set("applyFrom")} disabled={windowLocked} />
          <Input label="Applications close" type="date" value={form.applyTo} onChange={set("applyTo")} disabled={windowLocked} />
          <Input label="Training starts" type="date" value={form.startDate} onChange={set("startDate")} disabled={startLocked} />
          <Input
            label="Monthly stipend (BDT)"
            type="number"
            min={1}
            value={form.monthlyStipend}
            onChange={set("monthlyStipend")}
            hint={startLocked ? "Changes the months not paid yet; paid months stay as they are." : "For each month a trainee passes"}
            required
          />
        </div>
        <p className="text-xs text-secondary">Universities and their seats are edited from the batch&apos;s university list.</p>
        <Textarea label="Note (optional)" value={form.note} onChange={set("note")} rows={2} />
        <ErrorText>{formError}</ErrorText>
        <div className="flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={submit} disabled={busy}>
            Save changes
          </Button>
        </div>
      </div>
    </Modal>
  );
}

export function BatchesTab({ setup }) {
  const policy = setup.policy;
  const { can, user } = useSession();
  const own = isInstitution(user);
  const manage = can(SP.batchManage);
  const { data: batches, error, reload, setData } = useApiQuery("/softskill/batches");
  const { run, busy } = useAction();
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState(null); // the batch being edited
  const [universityGroupEdit, setUniversityGroupEdit] = useState(null); // { batch, universityGroup?, form }
  const [coordinator, setCoordinator] = useState(null); // { universityGroup, value }
  const [formError, setFormError] = useState("");

  const replace = (updated) => updated && setData(batches.map((b) => (b.id === updated.id ? updated : b)));
  const reset = () => setFormError("");

  /** Runs a form's write and shows its error in the form; returns the result or null. */
  const save = async (fn, ok) => {
    setFormError("");
    try {
      return await run(fn, ok, { silentError: true });
    } catch (e) {
      setFormError(e.message);
      return null;
    }
  };

  const move = async (b, to) => replace(await run(() => api.post(`/softskill/batches/${b.id}/status`, { status: to }), `${b.name}: ${to}`));

  const saveUniversityGroup = async () => {
    const { batch, universityGroup, form } = universityGroupEdit;
    const body = {
      universityId: form.universityId ? Number(form.universityId) : null,
      capacity: form.capacity === "" ? null : Number(form.capacity),
      venue: form.venue,
    };
    const updated = await save(
      () => (universityGroup ? api.put(`/softskill/batches/university-groups/${universityGroup.id}`, body) : api.post(`/softskill/batches/${batch.id}/university-groups`, body)),
      universityGroup ? "University group updated" : "University added",
    );
    if (updated) {
      replace(updated);
      setUniversityGroupEdit(null);
      reset();
    }
  };

  const removeUniversityGroup = async (c) => replace(await run(() => api.delete(`/softskill/batches/university-groups/${c.id}`), `${c.university.name} removed`));

  if (error) return <ErrorState title="Could not load batches" description={error.message} action={<Button onClick={reload}>Try again</Button>} />;

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <p className="text-sm text-secondary">
          Training runs {policy.durationMonths} months, {policy.totalHours} hours <ClauseInfo scheme="softskill" clause="cl.8" />.
        </p>
        {manage ? (
          <Button
            onClick={() => {
              reset();
              setCreating(true);
            }}
          >
            Create batch
          </Button>
        ) : null}
      </div>

      {!batches ? <p className="text-secondary">Loading…</p> : null}
      {batches && !batches.length ? <EmptyState title="No batches yet" description={own ? "Create a batch, then open applications or assign your students." : "Create a batch, add the taking part universities, then open applications."} /> : null}

      {(batches || []).map((b) => (
        <Card
          key={b.id}
          title={
            <Link href={batchHref(b.id)} className="text-nexus-700 hover:underline dark:text-nexus-200" title="Open batch details">
              {b.name}
            </Link>
          }
          description={
            <>
              {b.code} · apply {period(b.applyFrom, b.applyTo)} · training {period(b.startDate, b.endDate)} · stipend {formatCurrency(b.monthlyStipend)}/month ·{" "}
              <Link href={batchHref(b.id)} className="hover:underline" title="See the students in this batch">
                {b.taken}/{b.capacity} selected
              </Link>
            </>
          }
          aside={
            <div className="flex flex-wrap items-center gap-2">
              <StatusBadge status={b.status} />
              {b.institution && !isInstitution(user) ? <Badge tone="blue">Opened by {b.institution}</Badge> : null}
              {b.overrideReason ? <Badge tone="amber">Override: {b.overrideReason}</Badge> : null}
              {manage && NEXT[b.status] ? (
                <Button size="sm" disabled={busy} onClick={() => move(b, NEXT[b.status].to)}>
                  {NEXT[b.status].label}
                </Button>
              ) : null}
              {manage && EDITABLE.includes(b.status) ? (
                <Button size="sm" variant="outline" disabled={busy} onClick={() => setEditing(b)}>
                  Edit
                </Button>
              ) : null}
              {manage && ["Draft", "Applications open", "Selection"].includes(b.status) ? (
                <Button size="sm" variant="ghost" disabled={busy} onClick={() => move(b, "Cancelled")}>
                  Cancel batch
                </Button>
              ) : null}
            </div>
          }
        >
          <DataTable
            emptyMessage="No university added yet."
            rows={b.universityGroups}
            columns={[
              { key: "uni", label: "University", render: (c) => <span className="font-medium">{c.university.name}</span> },
              { key: "seats", label: "Seats", render: (c) => `${c.taken}/${c.capacity}${c.overrideReason ? " *" : ""}` },
              {
                key: "coord",
                label: <>Coordinator <ClauseInfo scheme="softskill" clause="cl.12 গ" note="An approved trainer of the university group's own university." /></>,
                render: (c) =>
                  c.coordinator ? (
                    c.coordinator.name
                  ) : (
                    <Badge tone="amber">Not named</Badge>
                  ),
              },
              { key: "venue", label: "Venue", render: (c) => c.venue || "—" },
              { key: "final", label: "Final report", render: (c) => (c.finalReportSubmitted ? <Badge tone="green">Sent</Badge> : "—") },
              {
                key: "act",
                label: "",
                render: (c) => (
                  <div className="flex flex-wrap gap-1.5">
                    <Link href={`/softskill/university-groups/${c.id}`} className={buttonClass({ size: "sm", variant: "outline" })}>
                      Open
                    </Link>
                    {manage ? (
                      <>
                        <Button size="sm" variant="ghost" onClick={() => setCoordinator({ universityGroup: c, value: c.coordinator ? String(c.coordinator.id) : "" })}>
                          Coordinator
                        </Button>
                        <Button
                          size="sm"
                          variant="ghost"
                          onClick={() => {
                            reset();
                            setUniversityGroupEdit({ batch: b, universityGroup: c, form: { universityId: String(c.university.id), capacity: String(c.capacity), venue: c.venue || "" } });
                          }}
                        >
                          Edit
                        </Button>
                        {!b.institutionId && ["Draft", "Applications open"].includes(b.status) && c.taken === 0 ? (
                          <Button size="sm" variant="ghost" disabled={busy} onClick={() => removeUniversityGroup(c)}>
                            Remove
                          </Button>
                        ) : null}
                      </>
                    ) : null}
                  </div>
                ),
              },
            ]}
          />
          {manage && !b.institutionId && ["Draft", "Applications open"].includes(b.status) ? (
            <Button
              size="sm"
              variant="outline"
              onClick={() => {
                reset();
                setUniversityGroupEdit({ batch: b, universityGroup: null, form: { universityId: "", capacity: "", venue: "" } });
              }}
            >
              Add university
            </Button>
          ) : null}
        </Card>
      ))}

      {creating ? (
        <CreateBatchModal
          setup={setup}
          own={own}
          onClose={() => {
            setCreating(false);
            reset();
          }}
          save={save}
          formError={formError}
          busy={busy}
          onCreated={(b) => {
            setData([b, ...(batches || [])]);
            setCreating(false);
            reset();
          }}
        />
      ) : null}

      <Modal
        open={Boolean(universityGroupEdit)}
        onClose={() => {
          setUniversityGroupEdit(null);
          reset();
        }}
        title={universityGroupEdit?.universityGroup ? `${universityGroupEdit.universityGroup.university.name}` : "Add a university"}
      >
        {universityGroupEdit ? (
          <div className="space-y-4">
            {!universityGroupEdit.universityGroup ? (
              <div className="space-y-1">
                <p className="text-sm font-medium">University</p>
                <SearchSelect
                  value={universityGroupEdit.form.universityId}
                  onChange={(v) => setUniversityGroupEdit((x) => ({ ...x, form: { ...x.form, universityId: v } }))}
                  options={setup.universities
                    .filter((u) => u.isPublic && !universityGroupEdit.batch.universityGroups.some((c) => c.university.id === u.id))
                    .map((u) => ({ value: String(u.id), label: u.name, sub: u.shortName }))}
                />
              </div>
            ) : null}
            <div className="grid gap-4 sm:grid-cols-2">
              <Input label="Seats" type="number" min={1} required value={universityGroupEdit.form.capacity} onChange={(e) => setUniversityGroupEdit((x) => ({ ...x, form: { ...x.form, capacity: e.target.value } }))} />
              <Input label="Venue" value={universityGroupEdit.form.venue} onChange={(e) => setUniversityGroupEdit((x) => ({ ...x, form: { ...x.form, venue: e.target.value } }))} placeholder="Room / building" />
            </div>
            <ErrorText>{formError}</ErrorText>
            <div className="flex justify-end gap-2">
              <Button variant="ghost" onClick={() => setUniversityGroupEdit(null)}>
                Cancel
              </Button>
              <Button onClick={saveUniversityGroup} disabled={busy}>
                Save
              </Button>
            </div>
          </div>
        ) : null}
      </Modal>

      {editing ? (
        <EditBatchModal
          key={editing.id}
          batch={editing}
          policy={policy}
          onClose={() => setEditing(null)}
          onSaved={(b) => {
            replace(b);
            setEditing(null);
          }}
        />
      ) : null}

      {coordinator ? <CoordinatorModal state={coordinator} onClose={() => setCoordinator(null)} onSaved={(b) => (replace(b), setCoordinator(null))} /> : null}
    </div>
  );
}

/** `own`: an institution account's batch, which has one university, its own; the server sets it. */
function CreateBatchModal({ setup, own, onClose, save, formError, busy, onCreated }) {
  const [form, setForm] = useState({ name: "", applyFrom: "", applyTo: "", startDate: "", monthlyStipend: String(setup.policy.monthlyStipend), note: "", seats: "", universityIds: [] });
  const [filter, setFilter] = useState("");
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.value }));
  const publicUnis = setup.universities.filter((u) => u.isPublic && `${u.name} ${u.shortName || ""}`.toLowerCase().includes(filter.toLowerCase()));
  const toggle = (id) => setForm((f) => ({ ...f, universityIds: f.universityIds.includes(id) ? f.universityIds.filter((x) => x !== id) : [...f.universityIds, id] }));

  const submit = async () => {
    const created = await save(
      () =>
        api.post("/softskill/batches", {
          name: form.name,
          applyFrom: form.applyFrom || null,
          applyTo: form.applyTo || null,
          startDate: form.startDate || null,
          monthlyStipend: form.monthlyStipend === "" ? null : Number(form.monthlyStipend),
          note: form.note,
          universityIds: form.universityIds,
          seatsPerUniversity: form.seats === "" ? null : Number(form.seats),
        }),
      "Batch created",
    );
    if (created) onCreated(created);
  };

  return (
    <Modal open onClose={onClose} title="Create batch" description={<>Training lasts {setup.policy.durationMonths} months from the start date <ClauseInfo scheme="softskill" clause="cl.8" />.</>} size="lg">
      <div className="space-y-4">
        <Input label="Batch name" value={form.name} onChange={set("name")} placeholder="e.g. Soft Skill 2027 — Batch 1" required />
        <div className="grid gap-4 sm:grid-cols-2">
          <Input label="Applications open" type="date" value={form.applyFrom} onChange={set("applyFrom")} />
          <Input label="Applications close" type="date" value={form.applyTo} onChange={set("applyTo")} />
          <Input label="Training starts" type="date" value={form.startDate} onChange={set("startDate")} />
          <Input
            label="Monthly stipend (BDT)"
            type="number"
            min={1}
            value={form.monthlyStipend}
            onChange={set("monthlyStipend")}
            hint="For each month a trainee passes"
            required
          />
        </div>
        {own ? null : (
          <div className="space-y-2">
            <div className="flex items-end justify-between gap-2">
              <p className="text-sm font-medium">
                Universities taking part <span className="text-xs font-normal text-secondary">({form.universityIds.length} chosen)</span>
              </p>
              <Input placeholder="Filter…" value={filter} onChange={(e) => setFilter(e.target.value)} className="max-w-48" />
            </div>
            <div className="grid max-h-56 gap-1 overflow-y-auto rounded-lg border border-slate-200 p-2 sm:grid-cols-2 dark:border-slate-700">
              {publicUnis.map((u) => (
                <Checkbox key={u.id} label={u.name} checked={form.universityIds.includes(u.id)} onChange={() => toggle(u.id)} />
              ))}
            </div>
            <p className="text-xs text-secondary">Universities can also be added later, until selection starts.</p>
          </div>
        )}
        {own || form.universityIds.length ? (
          <Input
            label={own ? "Seats" : "Seats for each university"}
            type="number"
            min={1}
            value={form.seats}
            onChange={set("seats")}
            hint={own ? "Seats, venue and coordinator can be set later from the batch." : "Each university's seats can be changed later."}
            required
          />
        ) : null}
        <Textarea label="Note (optional)" value={form.note} onChange={set("note")} rows={2} />
        <ErrorText>{formError}</ErrorText>
        <div className="flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={submit} disabled={busy}>
            Create batch
          </Button>
        </div>
      </div>
    </Modal>
  );
}

/** cl.12 (গ): the coordinator is an approved trainer of the university group's own university. */
function CoordinatorModal({ state, onClose, onSaved }) {
  const { universityGroup } = state;
  const trainers = useApiQuery(`/softskill/trainers?status=Approved&universityId=${universityGroup.university.id}`);
  const { run, busy } = useAction();
  const [value, setValue] = useState(state.value);
  const save = async () => {
    const b = await run(() => api.put(`/softskill/batches/university-groups/${universityGroup.id}/coordinator`, { coordinatorId: value ? Number(value) : null }), "Coordinator saved");
    if (b) onSaved(b);
  };
  return (
    <Modal open onClose={onClose} title={`Coordinator — ${universityGroup.university.name}`} description="Choose an approved trainer of this university.">
      <div className="space-y-4">
        {trainers.data && !trainers.data.length ? (
          <p className="rounded-lg bg-[#f7f1e6] p-3 text-xs">No approved trainer at this university yet. Approve one in the Trainers tab first.</p>
        ) : null}
        <Select
          label="Coordinator"
          value={value}
          placeholder={trainers.data ? "Choose a trainer" : "Loading…"}
          onChange={(e) => setValue(e.target.value)}
          options={[{ value: "", label: "— none —" }, ...(trainers.data || []).map((t) => ({ value: String(t.person.id), label: `${t.person.name}${t.person.designation ? `, ${t.person.designation}` : ""}` }))]}
        />
        <div className="flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={save} disabled={busy}>
            Save
          </Button>
        </div>
      </div>
    </Modal>
  );
}
