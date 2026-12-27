"use client";

import { useState } from "react";
import { useSearchParams } from "next/navigation";
import { Badge, Button, DataTable, ErrorState, Modal, Select, Textarea } from "@/components/ui";
import { ClauseInfo } from "@/components/ui/ClauseInfo";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { api, qs } from "@/lib/api";
import { SP, STIPEND_TONE } from "@/lib/softskillPermissions";
import { formatCurrency, formatDate } from "@/lib/formatters";
import { ErrorText } from "../../_components/ui";
import { renderClauses } from "@/components/ui/clauseText";
import { ApprovedBy, PayModal, PaymentDetails, PaymentSteps, PayoutTo, SendBackModal } from "@/components/domain/Payout";

const STATUSES = ["Awaiting approval", "Ready to pay", "Withheld", "Paid", "Not eligible", "Awaiting assessment"];

/**
 * cl.10: one stipend per trainee per month passed. The finance section checks attendance, conduct and discipline,
 * one account approves (or withholds with a reason) and a different account pays, which issues a slip.
 */
export function StipendsTab() {
  const { can } = useSession();
  const batches = useApiQuery("/softskill/batches");
  // A notification link (?batch=3) opens filtered to that batch.
  const linkedBatch = useSearchParams().get("batch");
  const [batchId, setBatchId] = useState(linkedBatch || "all");
  const [status, setStatus] = useState(can(SP.stipendApprove) ? "Awaiting approval" : "Ready to pay");
  const list = useApiQuery(`/softskill/stipends${qs({ batchId, status })}`);
  const { run, busy } = useAction();
  const [withholding, setWithholding] = useState(null);
  const [paying, setPaying] = useState(null);
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [returning, setReturning] = useState(null);
  const pay = can(SP.stipendPay);
  const approve = can(SP.stipendApprove);

  const act = async (r, path, body, ok) => {
    const res = await run(() => api.post(`/softskill/stipends/${r.traineeId}/${r.no}/${path}`, body), ok);
    if (res) list.reload();
    return res;
  };
  // Through the pay modal, which shows the trainee's account and throws on failure.
  const payStipend = async (r, form) => {
    const res = await api.upload(`/softskill/stipends/${r.traineeId}/${r.no}/pay`, form);
    list.reload();
    return res;
  };
  const withhold = async () => {
    setError("");
    try {
      await run(() => api.post(`/softskill/stipends/${withholding.traineeId}/${withholding.no}/withhold`, { reason }), "Stipend withheld", { silentError: true });
      setWithholding(null);
      setReason("");
      list.reload();
    } catch (e) {
      setError(e.message);
    }
  };

  if (list.error) return <ErrorState title="Could not load stipends" description={list.error.message} action={<Button onClick={list.reload}>Try again</Button>} />;
  const total = (s) => (list.data || []).filter((r) => r.status === s).reduce((n, r) => n + r.amount, 0);
  const [toApprove, toPay] = [total("Awaiting approval"), total("Ready to pay")];

  return (
    <div className="space-y-4">
      <div className="grid gap-3 sm:grid-cols-3">
        <Select
          label="Batch"
          value={batchId}
          onChange={(e) => setBatchId(e.target.value)}
          options={[{ value: "all", label: "All batches" }, ...(batches.data || []).map((b) => ({ value: String(b.id), label: `${b.name} (${b.code})` }))]}
        />
        <Select label="Status" value={status} onChange={(e) => setStatus(e.target.value)} options={[{ value: "all", label: "All" }, ...STATUSES.map((s) => ({ value: s, label: s }))]} />
      </div>
      <p className="text-sm text-secondary">
        The stipend is set on each batch and earned for each month passed; a failed month earns nothing and several tests in one month earn one stipend <ClauseInfo scheme="softskill" clause="cl.10 গ, ঘ" />.
        {" "}One account approves, a different one pays.
        {toApprove ? ` To approve on this page: ${formatCurrency(toApprove)}.` : ""}
        {toPay ? ` Ready to pay on this page: ${formatCurrency(toPay)}.` : ""}
      </p>
      <DataTable
        emptyMessage={list.data ? "Nothing here." : "Loading…"}
        rows={list.data || []}
        getRowKey={(r) => `${r.traineeId}-${r.no}`}
        columns={[
          {
            key: "who",
            label: "Trainee",
            render: (r) => (
              <div>
                <p className="font-medium">{r.student}</p>
                <p className="text-xs text-secondary">
                  {r.university} · {r.batchCode}
                </p>
              </div>
            ),
          },
          { key: "no", label: "Month", render: (r) => r.no },
          { key: "marks", label: "Marks", render: (r) => (r.marks != null ? `${r.marks}/${r.maxMarks}` : "—") },
          { key: "att", label: "Month attendance", render: (r) => `${r.monthAttendancePct}%` },
          {
            key: "status",
            label: "Status",
            render: (r) => (
              <div>
                <Badge tone={STIPEND_TONE[r.status]}>{r.status}</Badge>
                {r.reason ? <p className="mt-1 text-xs text-secondary">{renderClauses(r.reason)}</p> : null}
                {r.slipNumber ? (
                  <p className="mt-1 text-xs text-secondary">
                    {r.slipNumber} · {formatDate(r.paidAt)} · {r.paidBy}
                  </p>
                ) : null}
                <ApprovedBy approval={r.approval} />
                {r.status === "Paid" ? <PaymentDetails payment={r.payment} className="mt-1 flex flex-wrap items-center gap-x-2 text-xs text-secondary" /> : null}
                {["Awaiting approval", "Ready to pay"].includes(r.status) ? (
                  <div className="mt-1">
                    <PayoutTo value={r.payoutTo} />
                  </div>
                ) : null}
              </div>
            ),
          },
          { key: "amount", label: "Amount", render: (r) => (r.amount ? formatCurrency(r.amount) : "—") },
          {
            key: "act",
            label: "",
            render: (r) =>
              pay || approve ? (
                <div className="flex flex-wrap items-center gap-1.5">
                  {["Awaiting approval", "Ready to pay"].includes(r.status) ? (
                    <>
                      <PaymentSteps
                        status={r.status}
                        approval={r.approval}
                        busy={busy}
                        onApprove={approve ? () => act(r, "approve", {}, `Approved month ${r.no} for ${r.student}`) : null}
                        onPay={
                          pay
                            ? () =>
                                setPaying({
                                  row: r,
                                  payeeId: r.payeeId,
                                  payeeName: r.student,
                                  amount: r.amount,
                                  title: `Month ${r.no} stipend · ${r.university} · ${r.batchCode}`,
                                  okMessage: `Paid month ${r.no} to ${r.student}`,
                                })
                            : null
                        }
                        onSendBack={() => setReturning({ row: r, title: `Month ${r.no} stipend · ${r.student}` })}
                      />
                      <Button size="sm" variant="ghost" onClick={() => (setError(""), setWithholding(r))}>
                        Withhold
                      </Button>
                    </>
                  ) : null}
                  {r.status === "Withheld" ? (
                    <Button size="sm" variant="outline" disabled={busy} onClick={() => act(r, "release", {}, "Released")}>
                      Release
                    </Button>
                  ) : null}
                </div>
              ) : null,
          },
        ]}
      />
      <SendBackModal
        target={returning}
        onClose={() => setReturning(null)}
        onSubmit={async (reason) => {
          await api.post(`/softskill/stipends/${returning.row.traineeId}/${returning.row.no}/send-back`, { reason });
          list.reload();
        }}
      />
      <PayModal target={paying} onClose={() => setPaying(null)} onSubmit={(form) => payStipend(paying.row, form)} />
      <Modal open={Boolean(withholding)} onClose={() => setWithholding(null)} title={`Withhold month ${withholding?.no || ""} for ${withholding?.student || ""}`} description={<>After checking attendance, conduct and discipline. <ClauseInfo scheme="softskill" clause="cl.10 খ" /></>}>
        <div className="space-y-4">
          <Textarea label="Reason" value={reason} onChange={(e) => setReason(e.target.value)} rows={3} required />
          <ErrorText>{error}</ErrorText>
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={() => setWithholding(null)}>
              Cancel
            </Button>
            <Button onClick={withhold} disabled={busy || !reason.trim()}>
              Withhold
            </Button>
          </div>
        </div>
      </Modal>
    </div>
  );
}
