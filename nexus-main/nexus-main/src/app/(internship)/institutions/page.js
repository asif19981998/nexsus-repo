"use client";

import { useState } from "react";
import { Badge, Button, Checkbox, DataTable, ErrorState, Input, Modal, PageHeader } from "@/components/ui";
import { NoAccess } from "@/components/layout/InternshipShell";
import { ApprovalNote } from "@/components/domain/AccountApproval";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { useDebounce } from "@/hooks/useApp";
import { api, qs } from "@/lib/api";
import { P } from "@/lib/internshipPermissions";
import { AccountFields, EMPTY_ACCOUNT, InstitutionAccount } from "./_components/Accounts";

const EMPTY_INSTITUTION = {
  name: "",
  nameBn: "",
  shortName: "",
  isPublic: false,
  address: "",
  contactEmail: "",
  contactPhone: "",
  website: "",
};

function institutionForm(d) {
  return {
    name: d.name || "",
    nameBn: d.nameBn || "",
    shortName: d.shortName || "",
    isPublic: Boolean(d.isPublic),
    address: d.address || "",
    contactEmail: d.contactEmail || "",
    contactPhone: d.contactPhone || "",
    website: d.website || "",
  };
}

/**
 * The Commission's institutions. Each is created here with its one account, and only these appear in the
 * university list students, trainers and Soft Skill batches pick from. Its account verifies its own students' documents
 * and can add students itself.
 */
export default function InstitutionsPage() {
  const { can } = useSession();
  const [search, setSearch] = useState("");
  const q = useDebounce(search.trim(), 300);
  const allowed = can(P.institutionsManage);
  const list = useApiQuery(allowed ? `/institutions${qs({ search: q })}` : null);
  const [creating, setCreating] = useState(false);
  const [openId, setOpenId] = useState(null);

  if (!allowed) return <NoAccess what="institutions" />;

  const rows = list.data || [];

  return (
    <div className="space-y-4">
      <PageHeader
        title="Institutions"
        description="Each institution is created with its own account, and only these institutions appear in the university list students pick from. The institution verifies all its students' documents and can add students itself."
        actions={<Button onClick={() => setCreating(true)}>Register institution</Button>}
      />

      <div className="flex flex-wrap items-end gap-3">
        <Input label="Search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name or short name" />
        {list.data ? (
          <p className="pb-2.5 text-sm text-secondary">
            {rows.length} institution{rows.length === 1 ? "" : "s"}
          </p>
        ) : null}
      </div>

      {list.error ? (
        <ErrorState title="Could not load institutions" description={list.error.message} action={<Button onClick={list.reload}>Try again</Button>} />
      ) : (
        <DataTable
          emptyMessage={!list.data ? "Loading…" : q ? "No institution matches." : "No institutions yet. Register the first one."}
          rows={rows}
          columns={[
            {
              key: "name",
              label: "Institution",
              render: (r) => (
                <div className={r.isActive ? "" : "opacity-60"}>
                  <p className="font-medium">
                    {r.name} {r.shortName ? <span className="text-secondary">({r.shortName})</span> : null}
                  </p>
                  {r.nameBn ? <p className="text-xs text-secondary">{r.nameBn}</p> : null}
                </div>
              ),
            },
            { key: "type", label: "Type", render: (r) => <Badge tone={r.isPublic ? "blue" : "violet"}>{r.isPublic ? "Public" : "Private"}</Badge> },
            {
              key: "verifier",
              label: "Account",
              render: (r) =>
                r.hasActiveAccount ? (
                  <p className="text-sm">{r.accountEmail}</p>
                ) : (
                  <div>
                    <p className={`text-sm ${r.accountToApprove ? "text-opportunity-dark" : "text-danger"}`}>
                      {r.accountToApprove ? "Account not approved yet" : "No active account"}
                    </p>
                    <p className="text-xs text-secondary">Students cannot pick it</p>
                  </div>
                ),
            },
            {
              key: "waiting",
              label: "Waiting",
              render: (r) =>
                r.waiting || r.accountToApprove ? (
                  <div className="flex flex-wrap gap-1">
                    {r.waiting ? <Badge tone="amber">{r.waiting} to verify</Badge> : null}
                    {r.accountToApprove ? <Badge tone="blue">Account to approve</Badge> : null}
                  </div>
                ) : (
                  <span className="text-secondary">—</span>
                ),
            },
            {
              key: "status",
              label: "Status",
              render: (r) =>
                r.isActive ? (
                  <span className="inline-flex items-center gap-1.5 text-xs">
                    <span className="h-1.5 w-1.5 rounded-full bg-success" /> Active
                  </span>
                ) : (
                  <span className="inline-flex items-center gap-1.5 text-xs text-secondary">
                    <span className="h-1.5 w-1.5 rounded-full bg-slate-400" /> Inactive
                  </span>
                ),
            },
            {
              key: "act",
              label: <span className="sr-only">Actions</span>,
              render: (r) => (
                <div className="flex justify-end">
                  <Button size="sm" variant="outline" onClick={() => setOpenId(r.id)}>
                    Manage
                  </Button>
                </div>
              ),
            },
          ]}
        />
      )}

      {creating ? (
        <CreateInstitutionModal
          onClose={() => setCreating(false)}
          onCreated={(created) => {
            setCreating(false);
            list.reload();
            setOpenId(created.id);
          }}
        />
      ) : null}
      {openId ? <InstitutionModal id={openId} onClose={() => setOpenId(null)} onChanged={list.reload} /> : null}
    </div>
  );
}

function InstitutionFields({ form, setForm }) {
  const set = (k) => (e) => setForm({ ...form, [k]: e.target.value });
  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <Input label="Name" value={form.name} onChange={set("name")} placeholder="e.g. Daffodil International University" required />
      <Input label="Short name" value={form.shortName} onChange={set("shortName")} placeholder="e.g. DIU" />
      <Input label="Name in Bangla" value={form.nameBn} onChange={set("nameBn")} />
      <Input label="Website" value={form.website} onChange={set("website")} placeholder="https://" />
      <Input label="Contact email" type="email" value={form.contactEmail} onChange={set("contactEmail")} />
      <Input label="Contact phone" value={form.contactPhone} onChange={set("contactPhone")} />
      <div className="sm:col-span-2">
        <Input label="Address" value={form.address} onChange={set("address")} />
      </div>
      <Checkbox
        label="Public university under the Commission"
        checked={form.isPublic}
        onChange={(e) => setForm({ ...form, isPublic: e.target.checked })}
      />
    </div>
  );
}

function CreateInstitutionModal({ onClose, onCreated }) {
  const { run, busy } = useAction();
  const [form, setForm] = useState(EMPTY_INSTITUTION);
  const [account, setAccount] = useState(EMPTY_ACCOUNT);
  const [error, setError] = useState("");

  const save = async () => {
    setError("");
    try {
      const created = await run(() => api.post("/institutions", { ...form, account }), "Institution saved. Another person must approve its account now.", {
        silentError: true,
      });
      onCreated(created);
    } catch (e) {
      setError(e.message);
    }
  };

  return (
    <Modal open onClose={onClose} title="Register institution" description="The institution and its account are created together." size="lg">
      <div className="space-y-5">
        <InstitutionFields form={form} setForm={setForm} />
        <fieldset className="space-y-3 rounded-xl border border-slate-200 p-4 dark:border-slate-700">
          <legend className="px-1 text-sm font-medium">Account</legend>
          <p className="text-xs text-secondary">
            An institution has one account. It does all the work there: students, documents, batches and payments.
          </p>
          <AccountFields account={account} setAccount={setAccount} />
          <ApprovalNote />
        </fieldset>
        {error ? (
          <p role="alert" className="text-sm text-danger">
            {error}
          </p>
        ) : null}
        <div className="flex justify-end gap-2">
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={save} disabled={busy}>
            Register institution
          </Button>
        </div>
      </div>
    </Modal>
  );
}

function InstitutionModal({ id, onClose, onChanged }) {
  const detail = useApiQuery(`/institutions/${id}`);
  const { run, busy } = useAction();
  const [form, setForm] = useState(null);
  const [error, setError] = useState("");

  const d = detail.data;
  const current = form || (d ? institutionForm(d) : null);

  const after = (updated) => {
    detail.setData(updated);
    setForm(null);
    onChanged();
  };

  const save = async () => {
    setError("");
    try {
      after(await run(() => api.put(`/institutions/${id}`, current), "Institution saved", { silentError: true }));
    } catch (e) {
      setError(e.message);
    }
  };

  const toggleActive = async () => {
    const updated = await run(
      () => api.post(`/institutions/${id}/active`, { isActive: !d.isActive }),
      d.isActive ? "Institution deactivated" : "Institution activated"
    );
    if (updated) after(updated);
  };

  return (
    <Modal open onClose={onClose} title={d?.name || "Institution"} description={d ? (d.isPublic ? "Public university" : "Private university") : ""} size="xl">
      {detail.error ? (
        <ErrorState title="Could not load the institution" description={detail.error.message} action={<Button onClick={detail.reload}>Try again</Button>} />
      ) : !d ? (
        <p className="text-sm text-secondary">Loading…</p>
      ) : (
        <div className="space-y-6">
          {d.waiting ? (
            <p className="rounded-lg bg-[#f7f1e6] p-3 text-sm text-opportunity-dark">
              {d.waiting} document{d.waiting === 1 ? "" : "s"} waiting for this institution to verify.
            </p>
          ) : null}

          <section className="space-y-3">
            <h3 className="text-xs font-semibold tracking-[0.14em] text-nexus-500 uppercase">Details</h3>
            <InstitutionFields form={current} setForm={setForm} />
            <div className="flex flex-wrap justify-between gap-2">
              <Button variant={d.isActive ? "ghost" : "outline"} disabled={busy} onClick={toggleActive}>
                {d.isActive ? "Deactivate institution" : "Activate institution"}
              </Button>
              <Button onClick={save} disabled={busy || !form}>
                Save details
              </Button>
            </div>
            {!d.isActive ? (
              <p className="text-xs text-secondary">
                Inactive: students cannot pick it, and the documents that were waiting for it go to the Commission.
              </p>
            ) : null}
          </section>

          <div className="space-y-3">
            <InstitutionAccount
              institution={d}
              onChanged={after}
              onDecided={() => {
                detail.reload();
                onChanged();
              }}
            />
            <p className="text-xs text-secondary">Send a password link or deactivate the account on the Users page. Once it is deactivated, a new one can be added here.</p>
          </div>

          {error ? (
            <p role="alert" className="text-sm text-danger">
              {error}
            </p>
          ) : null}
        </div>
      )}
    </Modal>
  );
}
