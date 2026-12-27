"use client";

import { useState } from "react";
import { Badge, Button, Checkbox, ConfirmDialog, ErrorState, Input, Modal } from "@/components/ui";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { useDebounce } from "@/hooks/useApp";
import { api, qs } from "@/lib/api";
import { P } from "@/lib/internshipPermissions";

const pathOf = (module, id) => `/institution/batches/${module}/${id}`;

/** Statuses in which a batch still takes students. The server applies the same rule. */
const ASSIGNABLE = ["Draft", "Applications open", "Selection", "Running"];

/** Whether the signed-in institution account can put its own students in this batch, which only its own batches allow. */
export function useCanAssign(batch) {
  const { can } = useSession();
  return Boolean(batch?.institutionId) && can(P.institutionBatches) && ASSIGNABLE.includes(batch.status);
}

/** Opens the list of the institution's students. `module`: "internship" or "softskill". */
export function AssignStudents({ module, batch, capacity, taken, onDone }) {
  const [open, setOpen] = useState(false);
  const left = capacity - taken;
  if (!useCanAssign(batch)) return null;
  return (
    <>
      <Button onClick={() => setOpen(true)} disabled={left < 1}>
        {left < 1 ? "All seats filled" : "Assign students"}
      </Button>
      {open ? (
        <AssignModal
          module={module}
          batch={batch}
          capacity={capacity}
          left={left}
          onClose={() => setOpen(false)}
          onSaved={() => {
            setOpen(false);
            onDone();
          }}
        />
      ) : null}
    </>
  );
}

/** Frees a selected student's seat before the placement or training starts. */
export function RemoveStudent({ module, batch, student, onDone }) {
  const [open, setOpen] = useState(false);
  const { run, busy } = useAction();
  const remove = async () => {
    const done = await run(async () => {
      await api.delete(`${pathOf(module, batch.id)}/students/${student.id}`);
      return true;
    }, `${student.name} removed`);
    setOpen(false);
    if (done) onDone();
  };
  return (
    <>
      <Button size="sm" variant="ghost" onClick={() => setOpen(true)}>
        Remove
      </Button>
      <ConfirmDialog
        open={open}
        onClose={() => setOpen(false)}
        onConfirm={remove}
        title={`Remove ${student.name}?`}
        description="Their seat becomes free and they are told."
        loading={busy}
        confirmLabel="Remove"
      />
    </>
  );
}

/** Choose many of the institution's students at once. Those who cannot join are listed with the reason. */
function AssignModal({ module, batch, capacity, left, onClose, onSaved }) {
  const path = pathOf(module, batch.id);
  const [search, setSearch] = useState("");
  const q = useDebounce(search.trim(), 300);
  const { data, error, reload } = useApiQuery(`${path}/candidates${qs({ search: q })}`);
  const { run, busy } = useAction();
  const [chosen, setChosen] = useState(() => new Set()); // kept while the search changes
  const [failed, setFailed] = useState(null);

  const ready = (data?.students || []).filter((s) => !s.problems.length);
  const blocked = (data?.students || []).filter((s) => s.problems.length);
  const allChosen = ready.length > 0 && ready.every((s) => chosen.has(s.id));
  const free = left - chosen.size;

  const change = (fn) => {
    setFailed(null);
    setChosen((c) => {
      const n = new Set(c);
      fn(n);
      return n;
    });
  };
  const toggle = (id) => change((n) => (n.has(id) ? n.delete(id) : n.add(id)));
  const toggleAll = () => change((n) => ready.forEach((s) => (allChosen ? n.delete(s.id) : n.add(s.id))));

  const save = async () => {
    setFailed(null);
    try {
      await run(() => api.post(`${path}/students`, { studentIds: [...chosen] }), `${chosen.size} student${chosen.size === 1 ? "" : "s"} assigned`, { silentError: true });
      onSaved();
    } catch (err) {
      setFailed(err.data?.length ? err.data : [err.message]);
      reload();
    }
  };

  const study = (s) => [s.email, s.programme, s.currentYear ? `year ${s.currentYear}` : null].filter(Boolean).join(" · ");

  return (
    <Modal open onClose={onClose} title="Assign students" description={`${batch.name} · ${left} of ${capacity} seats free`} size="lg">
      <div className="space-y-4">
        <p className="text-sm">
          <span className="font-medium">Who can join {module === "internship" ? "UGC Internship" : "UGC Soft Skill Training"}:</span> {data?.eligibility || "…"}
        </p>
        <Input label="Search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name, email or mobile number" />
        {error ? (
          <ErrorState title="Could not load the students" description={error.message} action={<Button onClick={reload}>Try again</Button>} />
        ) : !data ? (
          <p className="text-sm text-secondary">Loading…</p>
        ) : (
          <div className="max-h-[45vh] space-y-4 overflow-y-auto rounded-lg border border-slate-200 p-3 dark:border-slate-700">
            {ready.length ? (
              <>
                <Checkbox label={<span className="font-medium">Select all ({ready.length})</span>} checked={allChosen} onChange={toggleAll} />
                <ul className="space-y-2">
                  {ready.map((s) => (
                    <li key={s.id}>
                      <Checkbox
                        checked={chosen.has(s.id)}
                        onChange={() => toggle(s.id)}
                        label={
                          <>
                            <span className="font-medium">{s.fullName}</span> {s.applied ? <Badge tone="blue">Applied</Badge> : null}
                            <span className="block text-xs text-secondary">{study(s)}</span>
                          </>
                        }
                      />
                    </li>
                  ))}
                </ul>
              </>
            ) : (
              <p className="text-sm text-secondary">{q ? "No student who can be assigned matches." : "No student can be assigned now."}</p>
            )}
            {blocked.length ? (
              <div className="space-y-2 border-t border-slate-200 pt-3 dark:border-slate-700">
                <p className="text-sm font-medium">Cannot be assigned yet ({blocked.length})</p>
                <ul className="space-y-2">
                  {blocked.map((s) => (
                    <li key={s.id} className="text-sm">
                      <span className="font-medium">{s.fullName}</span>
                      <span className="block text-xs text-secondary">{study(s)}</span>
                      <span className="block text-xs text-opportunity-dark">{s.problems.join(" · ")}</span>
                    </li>
                  ))}
                </ul>
              </div>
            ) : null}
          </div>
        )}
        {free < 0 ? (
          <p role="alert" className="text-sm text-danger">
            {`You chose ${chosen.size} students for ${left} free seats. Choose fewer, or add seats to the batch.`}
          </p>
        ) : null}
        {failed ? (
          <div role="alert" className="rounded-lg bg-red-50 p-2 text-sm text-danger">
            <p>Nobody was assigned.</p>
            <ul className="list-disc pl-5">
              {failed.map((f) => (
                <li key={f}>{f}</li>
              ))}
            </ul>
          </div>
        ) : null}
        <div className="flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose} disabled={busy}>
            Cancel
          </Button>
          <Button onClick={save} disabled={busy || !chosen.size || free < 0}>
            {chosen.size ? `Assign ${chosen.size} student${chosen.size === 1 ? "" : "s"}` : "Assign"}
          </Button>
        </div>
      </div>
    </Modal>
  );
}
