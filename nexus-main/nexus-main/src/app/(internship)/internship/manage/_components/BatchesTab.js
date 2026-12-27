"use client";

import { useState } from "react";
import Link from "next/link";
import { Badge, Button, DataTable, ErrorState, Input, Modal, StatusBadge, Textarea } from "@/components/ui";
import { useSetup } from "@/components/layout/InternshipShell";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { P, isInstitution } from "@/lib/internshipPermissions";
import { formatCurrency, formatDate } from "@/lib/formatters";

export const NEXT = {
  Draft: { to: "Applications open", label: "Open applications" },
  "Applications open": { to: "Selection", label: "Close & start selection" },
  Selection: { to: "Running", label: "Start internship" },
  Running: { to: "Completed", label: "Mark completed" },
};

/** Statuses a batch can still be edited in. The server applies the same rules. */
export const EDITABLE = ["Draft", "Applications open", "Selection", "Running"];

export const batchHref = (id) => `/internship/manage/batches/${id}`;

/** Which fields are locked for a batch in this status (mirrors BatchService.UpdateAsync). */
function locks(status) {
  return {
    window: ["Selection", "Running"].includes(status),
    dates: status === "Running",
  };
}

const toForm = (b, policy) =>
  b
    ? {
        name: b.name,
        capacity: String(b.capacity),
        durationMonths: String(b.durationMonths),
        monthlyAllowance: String(b.monthlyAllowance),
        applyFrom: b.applyFrom || "",
        applyTo: b.applyTo || "",
        startDate: b.startDate || "",
        note: b.note || "",
      }
    : { name: "", capacity: "", durationMonths: "4", monthlyAllowance: String(policy.monthlyAllowance), applyFrom: "", applyTo: "", startDate: "", note: "" };

/**
 * Create a batch (no `batch`) or edit one (`batch` given). Calls `onSaved(batchDto)` after the server accepts it.
 */
export function BatchFormModal({ open, batch, onClose, onSaved }) {
  const { policy } = useSetup();
  const { run, busy } = useAction();
  const editing = Boolean(batch);
  const [form, setForm] = useState(() => toForm(batch, policy));
  const [formError, setFormError] = useState("");
  const lock = locks(batch?.status);

  const set = (k) => (e) => setForm({ ...form, [k]: e.target.value });

  const submit = async () => {
    setFormError("");
    const body = {
      name: form.name,
      capacity: form.capacity === "" ? null : Number(form.capacity),
      durationMonths: form.durationMonths === "" ? null : Number(form.durationMonths),
      monthlyAllowance: form.monthlyAllowance === "" ? null : Number(form.monthlyAllowance),
      applyFrom: form.applyFrom || null,
      applyTo: form.applyTo || null,
      startDate: form.startDate || null,
      note: form.note,
    };
    try {
      const saved = await run(
        () => (editing ? api.put(`/internship/batches/${batch.id}`, body) : api.post("/internship/batches", body)),
        editing ? "Batch updated" : "Batch created",
        { silentError: true },
      );
      onSaved?.(saved);
    } catch (e) {
      setFormError(e.message);
    }
  };

  const minSeats = batch?.seats?.taken || 0;
  const description = !editing
    ? "Choose the seats and the monthly allowance of this batch."
    : lock.dates
      ? "The batch is running: only the name, seats, allowance and note can change."
      : lock.window
        ? "Applications have closed: the application window can no longer change."
        : "Everything can change until applications close.";

  return (
    <Modal open={open} onClose={onClose} title={editing ? `Edit ${batch.name}` : "Create batch"} description={description} size="lg">
      <div className="space-y-4">
        <Input label="Batch name" value={form.name} onChange={set("name")} placeholder="e.g. 2027 Batch 2" required />
        <div className="grid gap-4 sm:grid-cols-2">
          <Input
            label="Seats"
            type="number"
            value={form.capacity}
            onChange={set("capacity")}
            min={Math.max(1, minSeats)}
            hint={minSeats ? `${minSeats} already filled` : undefined}
            required
          />
          <Input
            label="Duration (months)"
            type="number"
            value={form.durationMonths}
            onChange={set("durationMonths")}
            hint={`${policy.minMonths}–${policy.maxMonths}`}
            disabled={lock.dates}
          />
          <Input
            label="Monthly allowance (BDT)"
            type="number"
            value={form.monthlyAllowance}
            onChange={set("monthlyAllowance")}
            min={1}
            hint={lock.dates ? "Changes the months not paid yet; paid months stay as they are." : "Per intern, excluding VAT and tax"}
            required
          />
          <Input label="Internship starts" type="date" value={form.startDate} onChange={set("startDate")} disabled={lock.dates} />
          <Input label="Applications open" type="date" value={form.applyFrom} onChange={set("applyFrom")} disabled={lock.window} />
          <Input label="Applications close" type="date" value={form.applyTo} onChange={set("applyTo")} disabled={lock.window} />
        </div>
        <Textarea label="Note (optional)" value={form.note} onChange={set("note")} rows={2} />

        {formError ? (
          <p role="alert" className="text-sm text-danger">
            {formError}
          </p>
        ) : null}
        <div className="flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={submit} disabled={busy}>
            {editing ? "Save changes" : "Create batch"}
          </Button>
        </div>
      </div>
    </Modal>
  );
}

export function BatchesTab() {
  const { can, user } = useSession();
  const { data: batches, error, reload, setData } = useApiQuery("/internship/batches");
  const { run, busy } = useAction();
  // null: closed · "new": create · a batch: edit that batch
  const [modal, setModal] = useState(null);
  const manage = can(P.batchManage);

  const move = async (b, to) => {
    const updated = await run(() => api.post(`/internship/batches/${b.id}/status`, { status: to }), `${b.name}: ${to}`);
    if (updated) setData(batches.map((x) => (x.id === updated.id ? updated : x)));
  };

  const saved = (b) => {
    if (!b) return;
    setModal(null);
    reload();
  };

  if (error) return <ErrorState title="Could not load batches" description={error.message} action={<Button onClick={reload}>Try again</Button>} />;

  return (
    <div className="space-y-4">
      {manage ? (
        <div className="flex justify-end">
          <Button onClick={() => setModal("new")}>Create batch</Button>
        </div>
      ) : null}

      <DataTable
        emptyMessage={batches ? "No batches yet." : "Loading…"}
        rows={batches || []}
        columns={[
          {
            key: "name",
            label: "Batch",
            render: (b) => (
              <Link href={batchHref(b.id)} className="group block" title="Open batch details">
                <p className="font-medium text-nexus-700 group-hover:underline dark:text-nexus-200">{b.name}</p>
                <p className="text-xs text-secondary">{b.code}</p>
                {b.institution && !isInstitution(user) ? <Badge tone="blue">Opened by {b.institution}</Badge> : null}
              </Link>
            ),
          },
          { key: "status", label: "Status", render: (b) => <StatusBadge status={b.status} /> },
          { key: "window", label: "Apply window", render: (b) => `${formatDate(b.applyFrom)} – ${formatDate(b.applyTo)}` },
          {
            key: "run",
            label: "Internship",
            render: (b) => (
              <>
                <p>
                  {formatDate(b.startDate)} · {b.durationMonths} mo
                </p>
                <p className="text-xs text-secondary">{formatCurrency(b.monthlyAllowance)}/month</p>
              </>
            ),
          },
          {
            key: "seats",
            label: "Seats",
            render: (b) => (
              <Link href={batchHref(b.id)} className="hover:underline" title="See the students in this batch">
                {b.seats.taken}/{b.seats.capacity}
              </Link>
            ),
          },
          { key: "override", label: "", render: (b) => (b.override ? <Badge tone="amber">Override: {b.override.reason}</Badge> : null) },
          {
            key: "actions",
            label: "",
            render: (b) =>
              manage ? (
                <div className="flex flex-wrap gap-2">
                  {NEXT[b.status] ? (
                    <Button size="sm" disabled={busy} onClick={() => move(b, NEXT[b.status].to)}>
                      {NEXT[b.status].label}
                    </Button>
                  ) : null}
                  {EDITABLE.includes(b.status) ? (
                    <Button size="sm" variant="outline" disabled={busy} onClick={() => setModal(b)}>
                      Edit
                    </Button>
                  ) : null}
                  {(["Draft", "Applications open"].includes(b.status) || (b.institutionId && b.status === "Selection")) ? (
                    <Button size="sm" variant="ghost" disabled={busy} onClick={() => move(b, "Cancelled")}>
                      Cancel
                    </Button>
                  ) : null}
                </div>
              ) : null,
          },
        ]}
      />

      {modal ? (
        <BatchFormModal
          key={modal === "new" ? "new" : modal.id}
          open
          batch={modal === "new" ? null : modal}
          onClose={() => setModal(null)}
          onSaved={saved}
        />
      ) : null}
    </div>
  );
}
