"use client";

import { useState } from "react";
import { Receipt } from "lucide-react";
import { Badge, Button, DataTable, ErrorState, Select, StatCard, StatusBadge } from "@/components/ui";
import { ClauseInfo } from "@/components/ui/ClauseInfo";
import { PaymentSlipModal, attendanceLabel, monthLabel } from "@/components/domain/PaymentSlip";
import { ApprovedBy, PayModal, PaymentDetails, PaymentSteps, PayoutTo, SendBackModal } from "@/components/domain/Payout";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { api, qs } from "@/lib/api";
import { P } from "@/lib/internshipPermissions";
import { formatCurrency } from "@/lib/formatters";
import { renderClauses } from "@/components/ui/clauseText";

const BILL_STATUSES = ["Report due", "Awaiting evaluation", "Awaiting approval", "Ready to pay", "Withheld", "Paid", "Accruing"];

export function StipendTab() {
  const { can } = useSession();
  const [filter, setFilter] = useState("all");
  const [slip, setSlip] = useState(null);
  const [paying, setPaying] = useState(null);
  const [returning, setReturning] = useState(null);
  const { run, busy } = useAction();
  const { data, error, reload, setData } = useApiQuery(`/internship/bills${qs({ status: filter })}`);
  const rows = (data || []).map((b) => ({ ...b, id: `${b.applicationId}-${b.month}` }));
  const sum = (status) => rows.filter((b) => b.status === status).reduce((n, b) => n + (b.net ?? b.gross), 0);

  const post = (b, step, body) => api.post(`/internship/bills/${b.applicationId}/${b.month}/${step}${qs({ status: filter })}`, body);
  const approve = async (b) => {
    const next = await run(() => post(b, "approve"), `Approved: ${b.studentName}, ${monthLabel(b.month)}`);
    if (next) setData(next);
  };

  // Paid outside the system first; the modal records the reference and receipt. Throws on failure so the modal shows it.
  const pay = async (b, form) => {
    const next = await api.upload(`/internship/bills/${b.applicationId}/${b.month}/pay${qs({ status: filter })}`, form);
    setData(next);
    // The slip is generated on payment; show it straight away.
    const paid = next.find((x) => x.applicationId === b.applicationId && x.month === b.month);
    if (paid?.slipNumber) setTimeout(() => setSlip(paid), 0);
    return next;
  };

  if (error) return <ErrorState title="Could not load bills" description={error.message} action={<Button onClick={reload}>Try again</Button>} />;

  return (
    <div className="space-y-4">
      <div className="grid gap-4 sm:grid-cols-3 xl:grid-cols-5">
        <StatCard label="Awaiting evaluation" value={formatCurrency(sum("Awaiting evaluation"))} hint="Monthly report not yet scored" />
        <StatCard label="Awaiting approval" value={formatCurrency(sum("Awaiting approval"))} hint="Report evaluated" tone="amber" />
        <StatCard label="Ready to pay" value={formatCurrency(sum("Ready to pay"))} hint="Approved" tone="blue" />
        <StatCard label="Withheld" value={formatCurrency(sum("Withheld"))} hint="Last month, final report not accepted" clause="cl.11 ট" clauseScheme="internship" tone="red" />
        <StatCard label="Paid" value={formatCurrency(sum("Paid"))} hint="Slip issued" tone="green" />
      </div>

      <p className="text-sm text-secondary">
        The monthly allowance is set on each batch and excludes VAT and tax <ClauseInfo scheme="internship" clause="cl.10" />. A month appears once it starts. When evaluating the intern&apos;s
        monthly report, the mentor enters the absent days to deduct (one day = monthly allowance ÷ working days in that month). One account then approves the
        amount and a different account pays it, which issues a slip.
      </p>

      <Select
        label="Status"
        value={filter}
        onChange={(e) => setFilter(e.target.value)}
        options={[{ value: "all", label: "Billable months" }, ...BILL_STATUSES.map((s) => ({ value: s, label: s }))]}
      />

      <DataTable
        emptyMessage={data ? "No bills in this view." : "Loading…"}
        rows={rows}
        columns={[
          {
            key: "name",
            label: "Intern",
            render: (b) => (
              <div>
                <p className="font-medium">{b.studentName}</p>
                <p className="text-xs text-secondary">
                  {monthLabel(b.month)} · {b.department}
                </p>
              </div>
            ),
          },
          {
            key: "att",
            label: "Attendance",
            render: (b) => (
              <div className="text-xs">
                <p>{attendanceLabel(b.attendance)}</p>
                <p className="text-secondary">{b.score != null ? `Evaluated ${b.score}/100` : "Not evaluated yet"}</p>
              </div>
            ),
          },
          {
            key: "net",
            label: "Amount",
            render: (b) => (
              <div>
                <p className="font-semibold">{formatCurrency(b.net ?? b.gross)}</p>
                {b.deductDays == null ? (
                  <p className="text-xs text-secondary">before deductions</p>
                ) : b.deductDays ? (
                  <Badge tone="red">
                    −{formatCurrency(b.deduction)} · {b.deductDays} day{b.deductDays > 1 ? "s" : ""}
                  </Badge>
                ) : null}
              </div>
            ),
          },
          {
            key: "status",
            label: "Status",
            render: (b) => (
              <div className="flex max-w-52 flex-col items-start gap-1">
                <StatusBadge status={b.status} />
                <ApprovedBy approval={b.approval} />
                {b.status === "Paid" ? <PaymentDetails payment={b.payment} /> : ["Awaiting approval", "Ready to pay"].includes(b.status) ? <PayoutTo value={b.payoutTo} /> : null}
              </div>
            ),
          },
          {
            key: "act",
            label: "",
            render: (b) =>
              ["Awaiting approval", "Ready to pay"].includes(b.status) ? (
                <PaymentSteps
                  status={b.status}
                  approval={b.approval}
                  busy={busy}
                  payLabel="Pay"
                  onApprove={can(P.billApprove) ? () => approve(b) : null}
                  onPay={
                    can(P.billPay)
                      ? () =>
                          setPaying({
                            bill: b,
                            payeeId: b.payeeId,
                            payeeName: b.studentName,
                            amount: b.net,
                            title: `Allowance for ${monthLabel(b.month)} · ${b.department}`,
                            okMessage: `Paid: ${b.studentName}, ${monthLabel(b.month)}`,
                          })
                      : null
                  }
                  onSendBack={() => setReturning({ bill: b, title: `${b.studentName}, ${monthLabel(b.month)}` })}
                />
              ) : b.status === "Paid" ? (
                <Button size="sm" variant="outline" onClick={() => setSlip(b)}>
                  <Receipt className="h-3.5 w-3.5" /> Slip
                </Button>
              ) : b.withheldReason && b.status === "Withheld" ? (
                <span className="text-xs text-secondary">{renderClauses(b.withheldReason)}</span>
              ) : null,
          },
        ]}
      />

      <PayModal target={paying} onClose={() => setPaying(null)} onSubmit={(form) => pay(paying.bill, form)} />
      <SendBackModal target={returning} onClose={() => setReturning(null)} onSubmit={async (reason) => setData(await post(returning.bill, "send-back", { reason }))} />
      <PaymentSlipModal slip={slip} onClose={() => setSlip(null)} />
    </div>
  );
}
