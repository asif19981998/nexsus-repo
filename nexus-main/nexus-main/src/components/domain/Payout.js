"use client";

import { useState } from "react";
import { AlertTriangle, Copy, FileText, Wallet } from "lucide-react";
import { Badge, Button, Input, Modal, Select, Textarea } from "@/components/ui";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { useOpenFile } from "@/hooks/useOpenDocument";
import { api } from "@/lib/api";
import { formatCurrency, formatDate } from "@/lib/formatters";
import { isInstitution } from "@/lib/internshipPermissions";

export const PAYOUT_METHODS = [
  { value: "Bkash", label: "bKash" },
  { value: "Nagad", label: "Nagad" },
  { value: "Rocket", label: "Rocket" },
  { value: "Bank", label: "Bank account" },
];
const EMPTY = {
  method: "Bkash",
  accountName: "",
  accountNumber: "",
  bankName: "",
  branchName: "",
  routingNumber: "",
};
const PROOF_ACCEPT = ".pdf,.jpg,.jpeg,.png";
const MAX_PROOF_BYTES = 5 * 1024 * 1024;

function toForm(a) {
  if (!a) return EMPTY;
  return {
    method: a.method,
    accountName: a.accountName || "",
    accountNumber: a.accountNumber || "",
    bankName: a.bankName || "",
    branchName: a.branchName || "",
    routingNumber: a.routingNumber || "",
  };
}

function Line({ label, value, copy }) {
  return (
    <div className="flex items-center justify-between gap-3 border-b border-dashed border-slate-300 py-1.5 last:border-b-0 dark:border-slate-600">
      <span className="text-secondary">{label}</span>
      <span className="flex items-center gap-1.5 font-medium break-all">
        {value || "—"}
        {copy && value ? (
          <button
            type="button"
            className="text-secondary hover:text-nexus-700"
            aria-label={`Copy ${label}`}
            onClick={() => navigator.clipboard?.writeText(value)}
          >
            <Copy className="h-3.5 w-3.5" />
          </button>
        ) : null}
      </span>
    </div>
  );
}

/** A payout account in full: what the payer sends money to. */
export function PayoutAccountCard({ account }) {
  const bank = account.method === "Bank";
  return (
    <div className="rounded-xl bg-white/60 p-3 text-sm dark:bg-nexus-800/60">
      <Line label="Method" value={account.methodLabel} />
      <Line label="Account name" value={account.accountName} copy />
      <Line label={bank ? "Account number" : "Wallet number"} value={account.accountNumber} copy />
      {bank ? (
        <>
          <Line label="Bank" value={account.bankName} />
          <Line label="Branch" value={account.branchName} />
          <Line label="Routing number" value={account.routingNumber} copy />
        </>
      ) : null}
    </div>
  );
}

/**
 * The signed-in person's payout account, on their profile: where the Commission sends their allowance, stipend or
 * honorarium. Rendered inside the page's own section frame (passed as `Section`).
 */
export function PayoutAccountSection({ Section }) {
  const mine = useApiQuery("/me/payout-account");
  const { run, busy } = useAction();
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState(EMPTY);
  const [error, setError] = useState("");
  const account = mine.data?.account;
  const bank = form.method === "Bank";
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.value }));

  const start = () => {
    setForm(toForm(account));
    setError("");
    setEditing(true);
  };

  const save = async (e) => {
    e.preventDefault();
    setError("");
    try {
      const saved = await run(
        () =>
          api.put("/me/payout-account", {
            method: form.method,
            accountName: form.accountName.trim(),
            accountNumber: form.accountNumber.trim(),
            bankName: bank ? form.bankName.trim() : null,
            branchName: bank ? form.branchName.trim() : null,
            routingNumber: bank ? form.routingNumber.trim() : null,
          }),
        "Payment account saved",
        { silentError: true },
      );
      if (saved) {
        mine.setData(saved);
        setEditing(false);
      }
    } catch (err) {
      setError(err.message);
    }
  };

  return (
    <Section
      title="Payment account"
      description="Where the Commission sends your allowance, stipend or honorarium. Give an account in your own name."
      aside={account ? <Badge tone="green">Set</Badge> : mine.data ? <Badge tone="amber">Not set</Badge> : null}
    >
      {editing ? (
        <form onSubmit={save} className="space-y-3" noValidate>
          <Select label="Paid by" value={form.method} onChange={set("method")} options={PAYOUT_METHODS} />
          <Input label="Account holder's name" value={form.accountName} onChange={set("accountName")} maxLength={100} required />
          <Input
            label={bank ? "Account number" : "Wallet number"}
            value={form.accountNumber}
            onChange={set("accountNumber")}
            inputMode="numeric"
            placeholder={bank ? "e.g. 1234567890123" : "01XXXXXXXXX"}
            maxLength={30}
            required
          />
          {bank ? (
            <>
              <Input label="Bank" value={form.bankName} onChange={set("bankName")} placeholder="e.g. Sonali Bank PLC" maxLength={100} required />
              <Input label="Branch" value={form.branchName} onChange={set("branchName")} maxLength={100} required />
              <Input
                label="Routing number"
                value={form.routingNumber}
                onChange={set("routingNumber")}
                inputMode="numeric"
                placeholder="9 digits"
                maxLength={9}
                required
              />
            </>
          ) : null}
          {error ? (
            <p role="alert" className="rounded-lg bg-red-50 p-2 text-sm text-danger">
              {error}
            </p>
          ) : null}
          <div className="flex justify-end gap-2">
            <Button type="button" variant="ghost" onClick={() => setEditing(false)}>
              Cancel
            </Button>
            <Button type="submit" disabled={busy}>
              {busy ? "Saving…" : "Save account"}
            </Button>
          </div>
        </form>
      ) : account ? (
        <div className="space-y-3">
          <PayoutAccountCard account={account} />
          <div className="flex items-center justify-between gap-2">
            <p className="text-xs text-secondary">Updated {formatDate(account.updatedAt, "dd MMM yyyy")}</p>
            <Button size="sm" variant="outline" onClick={start}>
              Change
            </Button>
          </div>
        </div>
      ) : mine.data ? (
        <div className="space-y-3">
          <p className="flex items-start gap-2 rounded-lg bg-[#f7f1e6] p-3 text-xs text-opportunity-dark">
            <AlertTriangle className="mt-0.5 h-3.5 w-3.5 shrink-0" />
            No account yet. Payments cannot be made to you until you add one.
          </p>
          <div className="flex justify-end">
            <Button size="sm" onClick={start}>
              <Wallet className="h-3.5 w-3.5" /> Add payment account
            </Button>
          </div>
        </div>
      ) : (
        <p className="text-xs text-secondary">{mine.error ? mine.error.message : "Loading…"}</p>
      )}
    </Section>
  );
}

/** For a row waiting to be paid: the payee's account, or a warning that there is none. */
export function PayoutTo({ value }) {
  return value ? (
    <span className="text-xs text-secondary">{value}</span>
  ) : (
    <Badge tone="amber" className="h-5">
      No payment account
    </Badge>
  );
}

/** For a paid row: where it went, the reference and the receipt. */
export function PaymentDetails({ payment, className }) {
  const viewer = useOpenFile();
  if (!payment) return null;
  return (
    <span className={className || "flex flex-wrap items-center gap-x-2 text-xs text-secondary"}>
      {payment.paidTo ? <span>{payment.paidTo}</span> : null}
      {payment.transactionRef ? <span className="font-mono">Ref {payment.transactionRef}</span> : null}
      {payment.proofUrl ? (
        <button
          type="button"
          disabled={viewer.busy}
          className="inline-flex items-center gap-1 font-medium text-nexus-700 hover:underline dark:text-nexus-300"
          onClick={() => viewer.open(payment.proofUrl)}
        >
          <FileText className="h-3 w-3" /> Receipt
        </button>
      ) : null}
    </span>
  );
}

/** Under the status of an approved or paid row: who approved it. */
export function ApprovedBy({ approval }) {
  return approval?.by ? <p className="max-w-44 text-xs whitespace-normal text-secondary">Approved by {approval.by}</p> : null;
}

/**
 * The buttons of a payment's two steps, approve and pay. At the Commission, whoever approved a row sees that someone else
 * must pay it; the API refuses it too. An institution's one account does both. Pass null for a step this person cannot do.
 */
export function PaymentSteps({ status, approval, payLabel = "Pay", busy, onApprove, onPay, onSendBack }) {
  const { user } = useSession();
  if (status === "Awaiting approval")
    return onApprove ? (
      <Button size="sm" disabled={busy} onClick={onApprove}>
        Approve
      </Button>
    ) : null;
  if (status !== "Ready to pay") return null;
  const mine = !isInstitution(user) && approval?.byId != null && approval.byId === user?.id;
  return (
    <span className="flex flex-wrap items-center gap-1.5">
      {onPay && !mine ? (
        <Button size="sm" disabled={busy} onClick={onPay}>
          {payLabel}
        </Button>
      ) : null}
      {mine ? <span className="w-32 text-xs whitespace-normal text-secondary">You approved it; another account pays.</span> : null}
      {onApprove || onPay ? (
        <Button size="sm" variant="ghost" disabled={busy} onClick={onSendBack}>
          Send back
        </Button>
      ) : null}
    </span>
  );
}

/** Takes an approval back with a reason. target: { title }; onSubmit(reason) posts it and throws on failure. */
export function SendBackModal({ target, onClose, onSubmit }) {
  return (
    <Modal open={Boolean(target)} onClose={onClose} title="Send back for approval" description={target?.title}>
      {target ? <SendBackForm key={target.title} onClose={onClose} onSubmit={onSubmit} /> : null}
    </Modal>
  );
}

function SendBackForm({ onClose, onSubmit }) {
  const { run, busy } = useAction();
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const submit = async () => {
    setError("");
    try {
      await run(() => onSubmit(reason.trim()), "Sent back", { silentError: true });
      onClose();
    } catch (err) {
      setError(err.message);
    }
  };
  return (
    <div className="space-y-4">
      <Textarea label="Reason" value={reason} onChange={(e) => setReason(e.target.value)} rows={3} maxLength={500} hint="The person who approved it is told." required />
      {error ? (
        <p role="alert" className="text-sm text-danger">
          {error}
        </p>
      ) : null}
      <div className="flex justify-end gap-2">
        <Button variant="ghost" onClick={onClose}>
          Cancel
        </Button>
        <Button onClick={submit} disabled={busy || !reason.trim()}>
          Send back
        </Button>
      </div>
    </div>
  );
}

/**
 * Step two, for an approved row: records a payment made outside the system. The payer sees the payee's account in full, sends the money, then
 * enters the bKash TrxID or bank reference and, optionally, attaches the receipt.
 * target: { payeeId, payeeName, amount, title, okMessage?, accountPath? }; `accountPath` is where the API gives the account of a payee
 * who is not a person (an institution); onSubmit(formData) posts it, throws on failure and resolves truthy on success.
 */
export function PayModal({ target, onClose, onSubmit }) {
  return (
    <Modal open={Boolean(target)} onClose={onClose} title={target ? `Pay ${target.payeeName}` : ""} description={target?.title} size="lg">
      {/* Keyed by payee, so nothing (account, reference, receipt) carries over from the previous payment. */}
      {target ? <PayForm key={`${target.payeeId}|${target.title}`} target={target} onClose={onClose} onSubmit={onSubmit} /> : null}
    </Modal>
  );
}

function PayForm({ target, onClose, onSubmit }) {
  const account = useApiQuery(target.accountPath || `/payout-accounts/${target.payeeId}`);
  const { run, busy } = useAction();
  const [reference, setReference] = useState("");
  const [proof, setProof] = useState(null);
  const [error, setError] = useState("");

  const submit = async (e) => {
    e.preventDefault();
    setError("");
    if (reference.trim().length < 4) return setError("Enter the bKash TrxID or the bank's reference.");
    if (proof && proof.size > MAX_PROOF_BYTES) return setError("The receipt can be at most 5 MB.");
    const form = new FormData();
    form.append("transactionRef", reference.trim());
    if (proof) form.append("proof", proof);
    try {
      const ok = await run(() => onSubmit(form), target.okMessage || null, { silentError: true });
      if (ok) onClose();
    } catch (err) {
      setError(err.message);
    }
  };

  return (
    <form onSubmit={submit} className="space-y-4 text-sm" noValidate>
      <div className="flex items-center justify-between rounded-xl border border-nexus-600/40 p-3">
        <span className="text-secondary">Amount</span>
        <strong className="text-lg">{formatCurrency(target.amount)}</strong>
      </div>

      {account.loading ? (
        <p className="text-xs text-secondary">Loading the payment account…</p>
      ) : account.error ? (
        <p role="alert" className="flex items-start gap-2 rounded-lg bg-[#f7f1e6] p-3 text-xs text-opportunity-dark">
          <AlertTriangle className="mt-0.5 h-3.5 w-3.5 shrink-0" />
          {account.error.status === 404 && !target.accountPath
            ? `${target.payeeName} has not added a payment account yet. Ask them to add bKash, Nagad, Rocket or bank details on their profile.`
            : account.error.message}
        </p>
      ) : account.data ? (
        <div className="space-y-1">
          <p className="text-xs font-semibold uppercase tracking-wide text-secondary">Send to</p>
          <PayoutAccountCard account={account.data} />
        </div>
      ) : null}

      <Input
        label="Transaction reference"
        hint="The bKash/Nagad/Rocket TrxID, or the bank's transfer reference."
        value={reference}
        onChange={(e) => setReference(e.target.value)}
        maxLength={50}
        required
      />
      <div className="space-y-1">
        <label htmlFor="pay-proof" className="text-sm font-medium">
          Receipt (optional)
        </label>
        <input
          id="pay-proof"
          type="file"
          accept={PROOF_ACCEPT}
          onChange={(e) => setProof(e.target.files?.[0] || null)}
          className="block w-full text-xs file:mr-3 file:rounded-lg file:border-0 file:bg-nexus-50 file:px-3 file:py-1.5 file:text-nexus-700"
        />
        <p className="text-xs text-secondary">PDF, JPG or PNG, up to 5 MB: the transfer screenshot or bank advice.</p>
      </div>

      {error ? (
        <p role="alert" className="rounded-lg bg-red-50 p-2 text-sm text-danger">
          {error}
        </p>
      ) : null}
      <div className="flex justify-end gap-2">
        <Button type="button" variant="ghost" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={busy || account.loading || Boolean(account.error) || !account.data}>
          {busy ? "Saving…" : "Mark paid"}
        </Button>
      </div>
    </form>
  );
}
