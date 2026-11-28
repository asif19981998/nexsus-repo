"use client";

import { useState } from "react";
import { Badge, Button, Checkbox, DataTable, ErrorState, Input, Modal, PageHeader } from "@/components/ui";
import { NoAccess } from "@/components/layout/InternshipShell";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { useDebounce } from "@/hooks/useApp";
import { api, qs } from "@/lib/api";
import { P } from "@/lib/internshipPermissions";
import { formatDate } from "@/lib/formatters";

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
const EMPTY_ACCOUNT = { fullName: "", email: "", phone: "", designation: "", password: "" };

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
 * The Commission's institutions. Each is created here with its primary account, and only these appear in the
 * university list students, trainers and Soft Skill batches pick from. Its accounts verify its own students' university
 * documents (transcript, studentship, degree, student ID).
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
        description="Each institution is created with its own account, and only these institutions appear in the university list students pick from. The institution verifies its students' transcripts, studentship and degree certificates and student IDs."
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
              label: "Verifies documents",
              render: (r) =>
                r.activeAccounts > 0 ? (
                  <div>
                    <p className="text-sm">
                      {r.activeAccounts} account{r.activeAccounts === 1 ? "" : "s"}
                    </p>
                    <p className="text-xs text-secondary">{r.primaryAccountEmail}</p>
                  </div>
                ) : (
                  <span className="text-xs text-danger">No active account · students cannot pick it</span>
                ),
            },
            {
              key: "waiting",
              label: "Waiting",
              render: (r) => (r.waiting ? <Badge tone="amber">{r.waiting} to verify</Badge> : <span className="text-secondary">—</span>),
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

function AccountFields({ account, setAccount }) {
  const set = (k) => (e) => setAccount({ ...account, [k]: e.target.value });
  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <Input label="Full name" value={account.fullName} onChange={set("fullName")} placeholder="e.g. Office of the Registrar" required />
      <Input label="Email" type="email" value={account.email} onChange={set("email")} required />
      <Input label="Phone" value={account.phone} onChange={set("phone")} />
      <Input label="Designation" value={account.designation} onChange={set("designation")} placeholder="e.g. Deputy Registrar" />
      <Input
        label="Initial password"
        type="password"
        value={account.password}
        onChange={set("password")}
        hint="At least 6 characters with a digit. It is emailed with the sign-in details."
        required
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
      const created = await run(() => api.post("/institutions", { ...form, account }), "Institution registered", { silentError: true });
      onCreated(created);
    } catch (e) {
      setError(e.message);
    }
  };

  return (
    <Modal open onClose={onClose} title="Register institution" description="The institution and its primary account are created together." size="lg">
      <div className="space-y-5">
        <InstitutionFields form={form} setForm={setForm} />
        <fieldset className="space-y-3 rounded-xl border border-slate-200 p-4 dark:border-slate-700">
          <legend className="px-1 text-sm font-medium">Primary account</legend>
          <p className="text-xs text-secondary">
            The person at the institution who verifies its students&apos; documents. They get the Institution role and their sign-in
            details by email.
          </p>
          <AccountFields account={account} setAccount={setAccount} />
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
  const [adding, setAdding] = useState(false);
  const [account, setAccount] = useState(EMPTY_ACCOUNT);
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

  const addAccount = async () => {
    setError("");
    try {
      after(await run(() => api.post(`/institutions/${id}/accounts`, account), "Account created", { silentError: true }));
      setAdding(false);
      setAccount(EMPTY_ACCOUNT);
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

          <section className="space-y-3">
            <div className="flex items-center justify-between gap-2">
              <h3 className="text-xs font-semibold tracking-[0.14em] text-nexus-500 uppercase">Accounts</h3>
              {!adding && d.isActive ? (
                <Button size="sm" variant="outline" onClick={() => setAdding(true)}>
                  Add account
                </Button>
              ) : null}
            </div>
            {d.accounts.length ? (
              <div className="space-y-2">
                {d.accounts.map((a) => (
                  <div key={a.id} className="flex flex-wrap items-center gap-3 rounded-lg border border-[#d5e3df] p-3 dark:border-nexus-800">
                    <div className={`min-w-0 flex-1 ${a.isActive ? "" : "opacity-60"}`}>
                      <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">
                        {a.fullName}
                        {a.isPrimary ? <Badge tone="green">Primary</Badge> : null}
                        {!a.isActive ? <Badge tone="slate">Deactivated</Badge> : null}
                      </p>
                      <p className="text-xs text-secondary">
                        {[a.email, a.phone, a.designation].filter(Boolean).join(" · ")} · since {formatDate(a.createdAt)}
                      </p>
                    </div>
                  </div>
                ))}
                <p className="text-xs text-secondary">Reset passwords or deactivate accounts on the Users page.</p>
              </div>
            ) : (
              <p className="text-sm text-secondary">No account.</p>
            )}
            {adding ? (
              <div className="space-y-3 rounded-xl border border-slate-200 p-4 dark:border-slate-700">
                <AccountFields account={account} setAccount={setAccount} />
                <div className="flex justify-end gap-2">
                  <Button variant="ghost" onClick={() => setAdding(false)}>
                    Cancel
                  </Button>
                  <Button onClick={addAccount} disabled={busy}>
                    Create account
                  </Button>
                </div>
              </div>
            ) : null}
          </section>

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
