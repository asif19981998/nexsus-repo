"use client";

import { useState } from "react";
import { toast } from "sonner";
import { Button, ConfirmDialog, Input, Modal, Textarea } from "@/components/ui";
import { useAction, useSession } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { P } from "@/lib/internshipPermissions";

const MAX_REASON = 300;

/** Shown where an administrator's or institution's account is asked for. */
export function ApprovalNote() {
  return (
    <p className="rounded-lg bg-[#f7f1e6] p-3 text-sm text-opportunity-dark">
      Administrator and institution accounts can handle payments, so each one works only after a second person approves it: another
      head of office at the Commission. Its owner then gets a link by email to choose a password.
    </p>
  );
}

/**
 * The link that sets an account's first password, for the person who must hand it over because the server sends no email.
 * `account`: { fullName, email }.
 */
export function PasswordLinkDialog({ account, url, onClose }) {
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(url);
      toast.success("Link copied");
    } catch {
      toast.error("Could not copy. Select the link and copy it by hand.");
    }
  };

  return (
    <Modal open onClose={onClose} title={`Password link for ${account.fullName}`} size="md">
      <div className="space-y-4">
        <p className="rounded-lg bg-[#f7f1e6] p-3 text-sm text-opportunity-dark">
          This server sends no email, so give this link to {account.fullName} ({account.email}) yourself, and to nobody else. Whoever opens it
          chooses the password of the account.
        </p>
        <Input label="Link" value={url} readOnly onFocus={(e) => e.target.select()} hint="Works once, within 7 days." />
        <p className="text-xs text-secondary">
          If it gets lost, a head of office who did not ask for this account can show it again: Users, then “Send password link”.
        </p>
        <div className="flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose}>
            Done
          </Button>
          <Button onClick={copy}>Copy link</Button>
        </div>
      </div>
    </Modal>
  );
}

/**
 * What the signed-in person can do about an account that waits for approval: approve or reject it, or withdraw it when
 * they asked for it themselves. `account`: { id, fullName, email, requestedById, requestedBy }; `label` says what the
 * account is for. `onDone` runs once the decision is made, for the caller to reload.
 */
export function AccountDecision({ account, label, onDone }) {
  const { user, can } = useSession();
  const { run, busy } = useAction();
  const [dialog, setDialog] = useState(null); // "approve" | "reject" | "withdraw"
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [link, setLink] = useState("");

  if (!can(P.usersManage)) return null;
  const close = () => setDialog(null);

  // A refusal means someone else decided first, so the caller reloads then too.
  const approve = async () => {
    const approved = await run(() => api.post(`/account-requests/${account.id}/approve`));
    close();
    if (approved?.passwordLink) return setLink(approved.passwordLink);
    if (approved) toast.success("Account approved", { description: `${account.email} gets a link by email to choose a password.` });
    onDone();
  };

  const withdraw = async () => {
    await run(() => api.post(`/account-requests/${account.id}/reject`, {}), "Request withdrawn");
    close();
    onDone();
  };

  const reject = async () => {
    setError("");
    try {
      await run(() => api.post(`/account-requests/${account.id}/reject`, { reason }), "Account rejected", { silentError: true });
      close();
      onDone();
    } catch (e) {
      setError(e.message);
    }
  };

  return (
    <>
      {account.requestedById === user?.id ? (
        <div className="text-xs">
          <p className="text-secondary">Another person must approve it</p>
          <button type="button" onClick={() => setDialog("withdraw")} className="font-medium text-danger hover:underline">
            Withdraw request
          </button>
        </div>
      ) : (
        <div className="flex items-center gap-2">
          <Button size="sm" onClick={() => setDialog("approve")}>
            Approve
          </Button>
          <Button
            size="sm"
            variant="ghost"
            onClick={() => {
              setReason("");
              setError("");
              setDialog("reject");
            }}
          >
            Reject
          </Button>
        </div>
      )}

      <ConfirmDialog
        open={dialog === "approve"}
        onClose={close}
        onConfirm={approve}
        title={`Approve the account of ${account.fullName}?`}
        description={`${label}. Approve only if you know this person and ${account.email} is their own address: whoever reads it can choose the password.`}
        confirmLabel="Approve account"
        loading={busy}
      />
      <ConfirmDialog
        open={dialog === "withdraw"}
        onClose={close}
        onConfirm={withdraw}
        title={`Withdraw the account of ${account.fullName}?`}
        description="The account is removed before anyone used it. You can ask for it again."
        confirmLabel="Withdraw request"
        cancelLabel="Keep"
        danger
        loading={busy}
      />
      <Modal
        open={dialog === "reject"}
        onClose={close}
        title={`Reject the account of ${account.fullName}?`}
        description={`The account is removed, and ${account.requestedBy || "the person who asked for it"} is told why.`}
        size="sm"
      >
        <div className="space-y-4">
          <Textarea
            label="Reason"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            maxLength={MAX_REASON}
            placeholder="e.g. This person no longer works here"
            error={error}
            required
          />
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={close}>
              Cancel
            </Button>
            <Button variant="danger" onClick={reject} disabled={busy || !reason.trim()}>
              Reject account
            </Button>
          </div>
        </div>
      </Modal>
      {link ? (
        <PasswordLinkDialog
          account={account}
          url={link}
          onClose={() => {
            setLink("");
            onDone();
          }}
        />
      ) : null}
    </>
  );
}
