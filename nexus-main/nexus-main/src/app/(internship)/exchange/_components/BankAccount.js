"use client";

import { useState } from "react";
import { AlertTriangle, Landmark } from "lucide-react";
import { Button, Input, Modal } from "@/components/ui";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { EP } from "@/lib/exchangePermissions";

const FIELDS = ["accountName", "accountNumber", "bankName", "branchName", "routingNumber"];

/** The bank account UGC pays the institution into. Only an account with the permission may change it. */
export function BankAccount() {
  const { can } = useSession();
  const mine = useApiQuery("/exchange/bank-account");
  const [editing, setEditing] = useState(false);
  const account = mine.data?.account;
  const manage = can(EP.bankAccount);

  if (mine.error) return <p className="text-sm text-danger">{mine.error.message}</p>;
  if (!mine.data) return null;

  return (
    <section className="card-surface flex flex-wrap items-center justify-between gap-3 p-4 text-sm">
      <div className="flex items-start gap-3">
        {account ? <Landmark className="mt-0.5 h-4 w-4 shrink-0 text-nexus-600" /> : <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0 text-opportunity" />}
        <div>
          <p className="font-medium">{account ? `UGC pays into ${account.masked}` : "No bank account yet"}</p>
          <p className="text-xs text-secondary">
            {account ? account.accountName : manage ? "UGC cannot send money until you add it." : "UGC cannot send money until it is added."}
          </p>
        </div>
      </div>
      {manage ? (
        <Button size="sm" variant={account ? "outline" : "primary"} onClick={() => setEditing(true)}>
          {account ? "Change" : "Add bank account"}
        </Button>
      ) : null}
      {editing ? (
        <BankAccountForm
          account={account}
          onClose={() => setEditing(false)}
          onSaved={(saved) => {
            mine.setData(saved);
            setEditing(false);
          }}
        />
      ) : null}
    </section>
  );
}

function BankAccountForm({ account, onClose, onSaved }) {
  const { run, busy } = useAction();
  const [form, setForm] = useState(() => Object.fromEntries(FIELDS.map((k) => [k, account?.[k] || ""])));
  const [error, setError] = useState("");
  const bind = (k) => ({ value: form[k], onChange: (e) => setForm((f) => ({ ...f, [k]: e.target.value })) });

  const save = async (e) => {
    e.preventDefault();
    setError("");
    try {
      onSaved(await run(() => api.put("/exchange/bank-account", form), "Bank account saved", { silentError: true }));
    } catch (err) {
      setError(err.message);
    }
  };

  return (
    <Modal open onClose={onClose} title="Institution's bank account" description="UGC sends the money for accepted courses here.">
      <form onSubmit={save} className="space-y-4" noValidate>
        <Input label="Account name" {...bind("accountName")} maxLength={80} required />
        <Input label="Account number" {...bind("accountNumber")} inputMode="numeric" maxLength={30} required />
        <Input label="Bank" {...bind("bankName")} placeholder="e.g. Sonali Bank PLC" maxLength={80} required />
        <Input label="Branch" {...bind("branchName")} maxLength={80} required />
        <Input label="Routing number" {...bind("routingNumber")} inputMode="numeric" placeholder="9 digits" maxLength={11} required />
        {error ? (
          <p role="alert" className="rounded-lg bg-red-50 p-2 text-sm text-danger">
            {error}
          </p>
        ) : null}
        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" disabled={busy}>
            Save account
          </Button>
        </div>
      </form>
    </Modal>
  );
}
