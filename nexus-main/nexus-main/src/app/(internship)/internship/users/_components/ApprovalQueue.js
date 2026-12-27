"use client";

import { EmptyState } from "@/components/ui";
import { AccountDecision } from "@/components/domain/AccountApproval";
import { accountLabel } from "@/lib/internshipPermissions";
import { formatDate } from "@/lib/formatters";

/**
 * New administrator and institution accounts that nobody has approved yet, the longest-waiting first. They can approve or
 * pay money, so the person who asked for one cannot also let it in.
 */
export function ApprovalQueue({ requests, onDone }) {
  if (!requests) return <p className="py-8 text-center text-sm text-secondary">Loading…</p>;
  if (!requests.length)
    return <EmptyState title="Nothing waiting" description="New administrator and institution accounts wait here until a second person approves them." />;

  return (
    <ul className="divide-y divide-[#d5e3df] overflow-hidden rounded-xl border border-[#d5e3df] bg-cream dark:divide-nexus-700 dark:border-nexus-700 dark:bg-nexus-900">
      {requests.map((r) => (
        <li key={r.id} className="flex flex-wrap items-center gap-x-6 gap-y-3 px-4 py-4">
          <div className="min-w-[220px] flex-1">
            <p className="font-medium">{r.fullName}</p>
            <p className="text-xs break-words text-secondary">{[r.email, r.phone].filter(Boolean).join(" · ")}</p>
          </div>
          <div className="w-60 text-sm">
            <p className="font-medium">{accountLabel(r)}</p>
            <p className="text-xs text-secondary">{[r.designation, r.institution].filter(Boolean).join(" · ")}</p>
          </div>
          <div className="w-44 text-xs text-secondary">
            <p>Asked by {r.requestedBy || "—"}</p>
            <p>{formatDate(r.requestedAt, "dd MMM yyyy, h:mm a")}</p>
          </div>
          <AccountDecision account={r} label={[accountLabel(r), r.institution].filter(Boolean).join(", ")} onDone={onDone} />
        </li>
      ))}
    </ul>
  );
}
