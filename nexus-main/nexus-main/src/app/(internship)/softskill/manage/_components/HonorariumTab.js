"use client";

import { useState } from "react";
import { Button, ErrorState, Input, Select } from "@/components/ui";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { api, qs } from "@/lib/api";
import { HONORARIUM_KIND, SP } from "@/lib/softskillPermissions";
import { formatCurrency } from "@/lib/formatters";
import { Card, ErrorText } from "../../_components/ui";
import { HonorariumTable, honorariumTotals } from "../../_components/oversight";
import { PayModal, SendBackModal } from "@/components/domain/Payout";

/**
 * cl.17: honoraria of trainers (per session held), coordinators (per university group, after the final report) and monitors
 * (per visit reported), at rates set from the government's notices. One account approves the amount, a different one pays it and a slip is issued.
 */
export function HonorariumTab() {
  const { can } = useSession();
  const batches = useApiQuery("/softskill/batches");
  const [batchId, setBatchId] = useState("all");
  const [status, setStatus] = useState("all");
  const [kind, setKind] = useState("all");
  const list = useApiQuery(`/softskill/honoraria${qs({ batchId, status, kind })}`);
  const [paying, setPaying] = useState(null);
  const [returning, setReturning] = useState(null);
  const { run, busy } = useAction();
  const step = (h, name, body) => api.post(`/softskill/honoraria/${h.kind}/${h.sourceId}/${name}`, body);
  const approve = async (h) => {
    if (await run(() => step(h, "approve"), `Approved ${formatCurrency(h.amount)} for ${h.person.name}`)) list.reload();
  };

  const pay = (h) =>
    setPaying({
      row: h,
      payeeId: h.person.id,
      payeeName: h.person.name,
      amount: h.amount,
      title: `${HONORARIUM_KIND[h.kind] || h.kind} · ${h.university} · ${h.batchCode}`,
      okMessage: `Paid ${formatCurrency(h.amount)} to ${h.person.name}`,
    });
  // Through the pay modal, which shows the person's account and throws on failure.
  const submit = async (h, form) => {
    const res = await api.upload(`/softskill/honoraria/${h.kind}/${h.sourceId}/pay`, form);
    list.reload();
    return res;
  };

  if (list.error) return <ErrorState title="Could not load honoraria" description={list.error.message} action={<Button onClick={list.reload}>Try again</Button>} />;
  const totals = honorariumTotals(list.data);

  return (
    <div className="space-y-5">
      {can(SP.honorariumRates) ? <RatesCard onSaved={list.reload} /> : null}
      <Card title="Honoraria" description={`On this page: paid ${formatCurrency(totals.paid)}, due ${formatCurrency(totals.due)}. One account approves, a different one pays.`}>
        <div className="grid gap-3 sm:grid-cols-3">
          <Select
            label="Batch"
            value={batchId}
            onChange={(e) => setBatchId(e.target.value)}
            options={[{ value: "all", label: "All batches" }, ...(batches.data || []).map((b) => ({ value: String(b.id), label: `${b.name} (${b.code})` }))]}
          />
          <Select
            label="Status"
            value={status}
            onChange={(e) => setStatus(e.target.value)}
            options={["all", "Awaiting approval", "Ready to pay", "Rate not set", "Paid"].map((s) => ({ value: s, label: s === "all" ? "All" : s }))}
          />
          <Select
            label="For"
            value={kind}
            onChange={(e) => setKind(e.target.value)}
            options={[{ value: "all", label: "All" }, ...Object.entries(HONORARIUM_KIND).map(([value, label]) => ({ value, label }))]}
          />
        </div>
        <HonorariumTable
          rows={list.data}
          busy={busy}
          onApprove={can(SP.honorariumApprove) ? approve : null}
          onPay={can(SP.honorariumPay) ? pay : null}
          onSendBack={(h) => setReturning({ row: h, title: `${h.person.name} · ${h.university}` })}
          emptyMessage={list.data ? "Nothing here." : "Loading…"}
        />
      </Card>
      <SendBackModal
        target={returning}
        onClose={() => setReturning(null)}
        onSubmit={async (reason) => {
          await step(returning.row, "send-back", { reason });
          list.reload();
        }}
      />
      <PayModal target={paying} onClose={() => setPaying(null)} onSubmit={(form) => submit(paying.row, form)} />
    </div>
  );
}

function RatesCard({ onSaved }) {
  const rates = useApiQuery("/softskill/honoraria/rates");
  const { run, busy } = useAction();
  const [form, setForm] = useState(null);
  const [error, setError] = useState("");
  const f = form || (rates.data ? { trainerPerSession: String(rates.data.trainerPerSession), coordinatorPerUniversityGroup: String(rates.data.coordinatorPerUniversityGroup), expertPerVisit: String(rates.data.expertPerVisit) } : null);
  const set = (k) => (e) => setForm({ ...f, [k]: e.target.value });

  const save = async () => {
    setError("");
    try {
      const saved = await run(
        () =>
          api.put("/softskill/honoraria/rates", {
            trainerPerSession: f.trainerPerSession === "" ? null : Number(f.trainerPerSession),
            coordinatorPerUniversityGroup: f.coordinatorPerUniversityGroup === "" ? null : Number(f.coordinatorPerUniversityGroup),
            expertPerVisit: f.expertPerVisit === "" ? null : Number(f.expertPerVisit),
          }),
        "Rates saved",
        { silentError: true },
      );
      rates.setData(saved);
      setForm(null);
      onSaved();
    } catch (e) {
      setError(e.message);
    }
  };

  return (
    <Card title="Rates (BDT)" clause="cl.17" clauseNote="Honoraria for trainers, coordinators and monitors." description="From the government's notices. A rate of 0 means not set; nothing is paid at 0. Already-paid amounts do not change.">
      {f ? (
        <div className="space-y-3">
          <div className="grid gap-4 sm:grid-cols-3">
            <Input label="Trainer, per session" type="number" value={f.trainerPerSession} onChange={set("trainerPerSession")} />
            <Input label="Coordinator, per university group" type="number" value={f.coordinatorPerUniversityGroup} onChange={set("coordinatorPerUniversityGroup")} />
            <Input label="Monitor, per visit" type="number" value={f.expertPerVisit} onChange={set("expertPerVisit")} />
          </div>
          <ErrorText>{error}</ErrorText>
          <Button onClick={save} disabled={busy || !form}>
            Save rates
          </Button>
        </div>
      ) : (
        <p className="text-secondary">Loading…</p>
      )}
    </Card>
  );
}
