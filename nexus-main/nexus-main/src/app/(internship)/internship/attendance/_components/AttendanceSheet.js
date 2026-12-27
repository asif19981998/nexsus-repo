"use client";

import { useState } from "react";
import { Badge, Button, Checkbox, Input, Modal } from "@/components/ui";
import { useAction } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { formatDate } from "@/lib/formatters";
import { DAY_TONE } from "@/lib/internshipPermissions";

const nowTime = () => new Date().toTimeString().slice(0, 5);

/**
 * Give the whole day's attendance at once: a tick is present. Only what the user changes is sent, so a punch
 * that arrives from the app while the sheet is open is not overwritten.
 */
export function AttendanceSheet({ day, today, onClose, onSaved }) {
  const wasPresent = (r) => r.kind === "present";
  const [ticked, setTicked] = useState(() => new Set(day.rows.filter(wasPresent).map((r) => r.applicationId)));
  const [search, setSearch] = useState("");
  const [checkIn, setCheckIn] = useState(day.shiftStart);
  // Before the shift ends today, nobody has signed out yet.
  const [checkOut, setCheckOut] = useState(day.date === today && nowTime() < day.shiftEnd ? "" : day.shiftEnd);
  const [error, setError] = useState("");
  const { run, busy } = useAction();

  const q = search.trim().toLowerCase();
  const shown = day.rows.filter((r) => !q || r.name.toLowerCase().includes(q) || r.email.toLowerCase().includes(q));
  const onLeave = (r) => r.kind === "leave" || r.kind === "leave-requested";
  // "Select all" leaves out people on leave; they can still be ticked one by one.
  const selectable = shown.filter((r) => !onLeave(r));
  const allTicked = selectable.length > 0 && selectable.every((r) => ticked.has(r.applicationId));

  const change = (fn) => {
    setError("");
    setTicked((t) => {
      const n = new Set(t);
      fn(n);
      return n;
    });
  };
  const toggle = (id) => change((n) => (n.has(id) ? n.delete(id) : n.add(id)));
  const toggleAll = () => change((n) => selectable.forEach((r) => (allTicked ? n.delete(r.applicationId) : n.add(r.applicationId))));

  const isTicked = (r) => ticked.has(r.applicationId);
  const present = day.rows.filter((r) => isTicked(r) && (!wasPresent(r) || (r.manual && !r.checkOut && checkOut)));
  const absent = day.rows.filter((r) => !isTicked(r) && wasPresent(r));

  const save = async () => {
    setError("");
    try {
      const ids = (rows) => rows.map((r) => r.applicationId);
      await run(
        () => api.post("/attendance/admin/day", { date: day.date, checkIn, checkOut: checkOut || null, present: ids(present), absent: ids(absent) }),
        "Attendance saved",
        { silentError: true },
      );
      onSaved();
      onClose();
    } catch (e) {
      setError(e.message);
    }
  };

  return (
    <Modal open onClose={onClose} title="Give attendance" description={`${formatDate(day.date, "EEEE, dd MMM yyyy")} · tick everyone who is present`} size="lg">
      <div className="space-y-4">
        <div className="grid gap-3 sm:grid-cols-[1fr_1fr_2fr]">
          <Input label="Check in" type="time" value={checkIn} onChange={(e) => setCheckIn(e.target.value)} />
          <Input label="Check out" type="time" value={checkOut} onChange={(e) => setCheckOut(e.target.value)} />
          <Input label="Search" placeholder="Name or email" value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <p className="text-xs text-secondary">
          These times are for those you tick now. Times from the app stay as they are. Leave check out empty if they are still at work; open this again later to add it.
        </p>

        <div className="max-h-[45vh] overflow-y-auto rounded-lg border border-slate-200 p-3 dark:border-slate-700">
          <div className="flex items-center justify-between gap-3 border-b border-slate-200 pb-2 dark:border-slate-700">
            <Checkbox label={<span className="font-medium">Select all ({selectable.length})</span>} checked={allTicked} onChange={toggleAll} disabled={!selectable.length} />
            <span className="text-sm text-secondary">
              {ticked.size} of {day.rows.length} present
            </span>
          </div>
          {shown.length ? (
            <ul className="divide-y divide-slate-200 dark:divide-slate-700">
              {shown.map((r) => (
                <li key={r.applicationId} className="flex items-center justify-between gap-3 py-2">
                  <Checkbox
                    className="flex-1"
                    checked={isTicked(r)}
                    onChange={() => toggle(r.applicationId)}
                    label={
                      <>
                        <span className="font-medium">{r.name}</span>
                        <span className="block text-xs text-secondary">{r.department}</span>
                      </>
                    }
                  />
                  <span className="flex shrink-0 items-center gap-2 text-xs text-secondary">
                    {r.checkIn ? `${r.checkIn} – ${r.checkOut || "…"}` : null}
                    <Badge tone={DAY_TONE[r.kind] || "slate"}>{r.label}</Badge>
                  </span>
                </li>
              ))}
            </ul>
          ) : (
            <p className="py-3 text-sm text-secondary">No intern matches.</p>
          )}
        </div>

        <p className="text-xs text-secondary">Anyone without a tick, a punch from the app or approved leave counts as absent once the day is over.</p>
        {absent.length ? <p className="text-sm text-opportunity-dark">Will be marked absent: {absent.map((r) => r.name).join(", ")}</p> : null}
        {error ? (
          <p role="alert" className="text-sm text-danger">
            {error}
          </p>
        ) : null}
        <div className="flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose} disabled={busy}>
            Cancel
          </Button>
          <Button onClick={save} disabled={busy || !(present.length || absent.length) || (present.length > 0 && !checkIn)}>
            Save attendance
          </Button>
        </div>
      </div>
    </Modal>
  );
}
