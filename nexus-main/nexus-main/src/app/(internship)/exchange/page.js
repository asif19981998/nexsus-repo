"use client";

import { Suspense, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { Badge, Button, DataTable, ErrorState, PageHeader } from "@/components/ui";
import { NoAccess } from "@/components/layout/InternshipShell";
import { useApiQuery, useSession } from "@/hooks/useApi";
import { EP, EXCHANGE_NAME, PROPOSAL_STATUS } from "@/lib/exchangePermissions";
import { formatCurrency } from "@/lib/formatters";
import { BankAccount } from "./_components/BankAccount";
import { CourseDetails } from "./_components/CourseDetails";
import { CourseForm } from "./_components/CourseForm";
import { PATH } from "./_components/shared";

export default function ExchangePage() {
  // useSearchParams needs a Suspense boundary in this Next.js version.
  return (
    <Suspense fallback={null}>
      <Exchange />
    </Suspense>
  );
}

/**
 * An institution sends UGC a course by an outside lecturer; UGC accepts it, which locks it, and
 * pays the institution. One page for both sides:
 * the API gives an institution only its own courses. `?proposal=` opens one (notifications link to it).
 */
function Exchange() {
  const { can } = useSession();
  const router = useRouter();
  const openId = useSearchParams().get("proposal");
  const allowed = can(EP.view);
  const manage = can(EP.manage);
  const [editing, setEditing] = useState(null); // {} for a new course, or the one being changed
  const list = useApiQuery(allowed ? PATH : null);

  if (!allowed) return <NoAccess what="the exchange program" />;

  const show = (id) => router.replace(id ? `/exchange?proposal=${id}` : "/exchange", { scroll: false });
  const rows = list.data || [];
  const opened = rows.find((p) => String(p.id) === openId);
  const done = () => {
    setEditing(null);
    show(null);
    list.reload();
  };

  return (
    <div className="space-y-4">
      <PageHeader
        title={EXCHANGE_NAME}
        description={
          manage
            ? "Agree a course and its charge with an outside lecturer, then send it to UGC. Once UGC accepts it, it is locked and UGC sends the money to your bank account."
            : "Courses institutions want an outside lecturer to take. Once one is accepted, it is locked, and you send the money to the institution."
        }
        actions={manage ? <Button onClick={() => setEditing({})}>New course</Button> : null}
      />

      {can([EP.manage, EP.bankAccount]) ? <BankAccount /> : null}

      {list.error ? (
        <ErrorState title="Could not load the courses" description={list.error.message} action={<Button onClick={list.reload}>Try again</Button>} />
      ) : (
        <DataTable
          emptyMessage={list.data ? "No courses yet." : "Loading…"}
          rows={rows}
          columns={[
            {
              key: "topic",
              label: "Topic",
              render: (p) => (
                <div className="max-w-64 min-w-40 [overflow-wrap:anywhere] whitespace-normal">
                  <p className="font-medium">{p.topic}</p>
                  {manage ? null : <p className="text-xs text-secondary">{p.institution}</p>}
                </div>
              ),
            },
            {
              key: "lecturer",
              label: "Lecturer",
              render: (p) => (
                <div className="max-w-56 min-w-40 [overflow-wrap:anywhere] whitespace-normal">
                  <p className="font-medium">{p.lecturerName}</p>
                  <p className="text-xs text-secondary">
                    {p.lecturerExpertise}, {p.lecturerCountry}
                  </p>
                  {p.isDiaspora ? (
                    <Badge tone="blue" className="mt-1 h-5">
                      Diaspora
                    </Badge>
                  ) : null}
                </div>
              ),
            },
            {
              key: "classes",
              label: "Classes",
              render: (p) => (
                <div>
                  <p>
                    {p.classCount} × {p.hoursPerClass} h
                  </p>
                  <p className="text-xs text-secondary">{p.totalHours} hours</p>
                </div>
              ),
            },
            { key: "amount", label: "Amount", render: (p) => formatCurrency(p.amount) },
            { key: "status", label: "Status", render: (p) => <Badge tone={PROPOSAL_STATUS[p.status].tone}>{PROPOSAL_STATUS[p.status].label}</Badge> },
            {
              key: "act",
              label: <span className="sr-only">Actions</span>,
              render: (p) => (
                <div className="flex justify-end">
                  <Button size="sm" variant="outline" onClick={() => show(p.id)}>
                    Open
                  </Button>
                </div>
              ),
            },
          ]}
        />
      )}

      {editing ? (
        <CourseForm course={editing.id ? editing : null} onClose={() => setEditing(null)} onSaved={done} />
      ) : opened ? (
        // Keyed by revision, so a reason typed for an earlier version is not kept.
        <CourseDetails key={`${opened.id}-${opened.revision}`} p={opened} onClose={() => show(null)} onDone={done} onEdit={() => setEditing(opened)} />
      ) : null}
    </div>
  );
}
