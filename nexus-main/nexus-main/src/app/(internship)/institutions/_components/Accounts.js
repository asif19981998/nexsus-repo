"use client";

import { useState } from "react";
import { Badge, Button, Input } from "@/components/ui";
import { AccountDecision, ApprovalNote } from "@/components/domain/AccountApproval";
import { useAction } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { formatDate } from "@/lib/formatters";

export const EMPTY_ACCOUNT = { fullName: "", email: "", phone: "", designation: "" };

export function AccountFields({ account, setAccount }) {
  const set = (k) => (e) => setAccount({ ...account, [k]: e.target.value });
  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <Input label="Full name" value={account.fullName} onChange={set("fullName")} placeholder="e.g. Office of the Registrar" required />
      <Input label="Email" type="email" value={account.email} onChange={set("email")} required />
      <Input label="Phone" value={account.phone} onChange={set("phone")} />
      <Input label="Designation" value={account.designation} onChange={set("designation")} placeholder="e.g. Deputy Registrar" />
    </div>
  );
}

/**
 * The institution's one account, with the deactivated ones before it. A new one can be asked for only while none is active
 * or waiting for approval. `onChanged` gets the updated institution; `onDecided` runs after a new account was approved or
 * refused, to load the institution again.
 */
export function InstitutionAccount({ institution, onChanged, onDecided }) {
  const { run, busy } = useAction();
  const [adding, setAdding] = useState(false);
  const [account, setAccount] = useState(EMPTY_ACCOUNT);
  const [error, setError] = useState("");
  const accounts = institution.accounts;
  const missing = !accounts.some((a) => a.isActive || a.awaitingApproval);

  const add = async () => {
    setError("");
    try {
      const updated = await run(() => api.post(`/institutions/${institution.id}/accounts`, account), "Account saved. Another person must approve it now.", {
        silentError: true,
      });
      onChanged(updated);
      setAdding(false);
      setAccount(EMPTY_ACCOUNT);
    } catch (e) {
      setError(e.message);
    }
  };

  return (
    <section className="space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-xs font-semibold tracking-[0.14em] text-nexus-500 uppercase">Account</h3>
        {missing && !adding && institution.isActive ? (
          <Button size="sm" variant="outline" onClick={() => setAdding(true)}>
            Add account
          </Button>
        ) : null}
      </div>
      {missing ? <p className="text-sm text-secondary">No active account. Nobody can work for this institution until it has one.</p> : null}
      {accounts.map((a) => (
        <div key={a.id} className="flex flex-wrap items-center gap-3 rounded-lg border border-[#d5e3df] p-3 dark:border-nexus-800">
          <div className={`min-w-0 flex-1 basis-60 ${a.isActive || a.awaitingApproval ? "" : "opacity-60"}`}>
            <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">
              {a.fullName}
              {a.awaitingApproval ? <Badge tone="amber">Waiting for approval</Badge> : !a.isActive ? <Badge tone="slate">Deactivated</Badge> : null}
            </p>
            <p className="text-xs break-words text-secondary">
              {[
                a.email,
                a.phone,
                a.designation,
                a.awaitingApproval ? `asked by ${a.requestedBy || "—"} on ${formatDate(a.createdAt)}` : `since ${formatDate(a.createdAt)}`,
              ]
                .filter(Boolean)
                .join(" · ")}
            </p>
          </div>
          {a.awaitingApproval ? <AccountDecision account={a} label={institution.name} onDone={onDecided} /> : null}
        </div>
      ))}
      {adding ? (
        <div className="space-y-3 rounded-xl border border-slate-200 p-4 dark:border-slate-700">
          <AccountFields account={account} setAccount={setAccount} />
          <ApprovalNote />
          {error ? (
            <p role="alert" className="text-sm text-danger">
              {error}
            </p>
          ) : null}
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={() => setAdding(false)}>
              Cancel
            </Button>
            <Button onClick={add} disabled={busy}>
              Create account
            </Button>
          </div>
        </div>
      ) : null}
    </section>
  );
}
