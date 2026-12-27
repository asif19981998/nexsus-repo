"use client";

import { Suspense, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { MoreHorizontal } from "lucide-react";
import { toast } from "sonner";
import {
  Badge,
  Button,
  Checkbox,
  DataTable,
  DropdownMenu,
  ErrorState,
  IconButton,
  Input,
  Modal,
  PageHeader,
  SearchSelect,
  Select,
  Tab,
  TabList,
  Tabs,
} from "@/components/ui";
import { ClauseInfo } from "@/components/ui/ClauseInfo";
import { ApprovalNote, PasswordLinkDialog } from "@/components/domain/AccountApproval";
import { NoAccess, useSetup } from "@/components/layout/InternshipShell";
import { useAction, useApiQuery, useSession } from "@/hooks/useApi";
import { api, qs } from "@/lib/api";
import { cn } from "@/lib/cn";
import { P, dutyLabel, needsApproval, roleLabel } from "@/lib/internshipPermissions";
import { formatDate } from "@/lib/formatters";
import { DutySelect } from "@/components/domain/DutySelect";
import { UserDocumentsModal } from "./_components/UserDocumentsModal";
import { ReviewQueue } from "./_components/ReviewQueue";
import { ApprovalQueue } from "./_components/ApprovalQueue";
import { stripClauses } from "@/components/ui/clauseText";

const ROLE_TONE = { Admin: "violet", Mentor: "blue", Student: "teal", Trainer: "cyan", Monitor: "amber", Institution: "green" };

const EMPTY = {
  fullName: "",
  email: "",
  phone: "",
  password: "",
  role: "Student",
  designation: "",
  departmentId: "",
  institutionId: "",
  duty: "",
  university: "",
  programme: "",
  level: "Undergraduate",
  currentYear: "4",
  graduationMonth: "",
  identityVerified: true,
};

function toForm(u) {
  return {
    ...EMPTY,
    fullName: u.fullName,
    email: u.email,
    phone: u.phone || "",
    role: u.role,
    designation: u.designation || "",
    departmentId: u.departmentId ? String(u.departmentId) : "",
    institutionId: u.institutionId ? String(u.institutionId) : "",
    university: u.student?.university || "",
    programme: u.student?.programme || "",
    level: u.student?.level || "Undergraduate",
    currentYear: u.student?.currentYear != null ? String(u.student.currentYear) : "",
    graduationMonth: u.student?.graduationMonth || "",
    identityVerified: Boolean(u.student?.identityVerified),
  };
}

function toBody(f, creating, role) {
  const body = {
    fullName: f.fullName,
    email: f.email,
    phone: f.phone,
    designation: f.designation,
    departmentId: role === "Mentor" && f.departmentId ? Number(f.departmentId) : null,
    institutionId: role === "Institution" && f.institutionId ? Number(f.institutionId) : null,
    student:
      role === "Student"
        ? {
            university: f.university,
            programme: f.programme,
            level: f.level,
            currentYear: f.currentYear === "" ? null : Number(f.currentYear),
            graduationMonth: f.graduationMonth || null,
            identityVerified: f.identityVerified,
          }
        : null,
  };
  if (creating) {
    if (f.role === "Admin") body.duty = f.duty || null;
    if (!needsApproval(f.role)) body.password = f.password;
    body.role = f.role;
  }
  return body;
}

/** A tab's label with how many are waiting in it. */
function CountedLabel({ children, count }) {
  return (
    <span className="inline-flex items-center gap-2">
      {children}
      {count ? <span className="rounded-full bg-opportunity px-1.5 py-0.5 text-[11px] leading-none font-semibold text-white">{count}</span> : null}
    </span>
  );
}

const STATUS = {
  active: { label: "Active", dot: "bg-success", text: "" },
  waiting: { label: "Waiting for approval", dot: "bg-opportunity", text: "text-opportunity-dark" },
  off: { label: "Deactivated", dot: "bg-slate-400", text: "text-secondary" },
};
const statusOf = (u) => STATUS[u.awaitingApproval ? "waiting" : u.isActive ? "active" : "off"];

export default function UsersPage() {
  // useSearchParams needs a Suspense boundary in this Next.js version.
  return (
    <Suspense fallback={null}>
      <Users />
    </Suspense>
  );
}

function Users() {
  const { user: me, can } = useSession();
  const { departments } = useSetup();
  const [role, setRole] = useState("all");
  const [search, setSearch] = useState("");
  const router = useRouter();
  // The open tab lives in the URL, so a notification or the dashboard can open it.
  const wanted = useSearchParams().get("tab");
  const setTab = (value) => router.replace(`/internship/users?tab=${value}`, { scroll: false });
  const list = useApiQuery(can(P.usersView) ? `/users${qs({ role, search: search.trim() })}` : null);
  const review = can(P.documentsReview);
  const queue = useApiQuery(review ? "/users?toReview=true" : null);
  const requests = useApiQuery(can(P.usersManage) ? "/account-requests" : null);
  const roles = useApiQuery(can(P.usersView) ? "/users/roles" : null);
  const institutions = useApiQuery(can(P.usersManage) ? "/universities" : null);
  const { run, busy } = useAction();
  const [modal, setModal] = useState(null); // { mode: "create" | "edit" | "password" | "duty", user }
  const [docsFor, setDocsFor] = useState(null); // user whose documents are open
  const [form, setForm] = useState(EMPTY);
  const [password, setPassword] = useState("");
  const [duty, setDuty] = useState("");
  const [link, setLink] = useState(null); // { account, url } to hand over, when the server sends no email
  const [error, setError] = useState("");
  const manage = can(P.usersManage);
  const tabs = ["all", review && "review", manage && "approval"].filter(Boolean);
  // A document officer comes here for the files that wait.
  const tab = tabs.includes(wanted) ? wanted : review && !manage ? "review" : "all";

  if (!can(P.usersView)) return <NoAccess what="user management" />;

  const set = (k) => (e) => setForm({ ...form, [k]: e.target.value });
  const roleNames = (roles.data || []).map((r) => r.name);

  const open = async (mode, user) => {
    setError("");
    setPassword("");
    setDuty(user?.duty || "");
    if (mode === "create") {
      setForm(EMPTY);
      setModal({ mode });
      return;
    }
    if (mode === "edit") {
      try {
        const full = await api.get(`/users/${user.id}`);
        setForm(toForm(full));
        setModal({ mode, user: full });
      } catch (e) {
        setError(e.message);
      }
      return;
    }
    setModal({ mode, user });
  };

  const save = async () => {
    setError("");
    try {
      if (modal.mode === "create") {
        const created = await run(() => api.post("/users", toBody(form, true, form.role)), null, { silentError: true });
        toast.success(created.awaitingApproval ? "Account saved. Another person must approve it now." : "User created");
        if (created.passwordLink) setLink({ account: created, url: created.passwordLink });
      } else await run(() => api.put(`/users/${modal.user.id}`, toBody(form, false, modal.user.role)), "User updated", { silentError: true });
      setModal(null);
      reloadAll();
    } catch (e) {
      setError(e.message);
    }
  };

  const resetPassword = async () => {
    setError("");
    try {
      await run(() => api.post(`/users/${modal.user.id}/reset-password`, { newPassword: password }), "Password reset", { silentError: true });
      setModal(null);
    } catch (e) {
      setError(e.message);
    }
  };

  const saveDuty = async () => {
    setError("");
    try {
      await run(() => api.put(`/users/${modal.user.id}/duty`, { duty }), `Duty of ${modal.user.fullName} changed`, { silentError: true });
      setModal(null);
      reloadAll();
    } catch (e) {
      setError(e.message);
    }
  };

  const sendLink = async (u) => {
    const sent = await run(() => api.post(`/users/${u.id}/password-link`));
    if (sent?.passwordLink) setLink({ account: u, url: sent.passwordLink });
    else if (sent) toast.success(`Password link sent to ${u.email}`);
  };

  const toggleActive = async (u) => {
    if (await run(() => api.post(`/users/${u.id}/active`, { isActive: !u.isActive }), u.isActive ? "User deactivated" : "User activated")) list.reload();
  };
  const reloadAll = () => {
    list.reload();
    queue.reload();
    requests.reload();
  };
  const roleInfo = Object.fromEntries((roles.data || []).map((r) => [r.name, r.description]));
  const waiting = queue.data?.length || 0;
  // Accounts this person asked for are someone else's to approve.
  const toApprove = (requests.data || []).filter((r) => r.requestedById !== me?.id).length;

  const creating = modal?.mode === "create";
  const effectiveRole = creating ? form.role : modal?.user?.role;
  const guarded = needsApproval(effectiveRole);

  return (
    <div className="space-y-4">
      <PageHeader
        title="Users"
        description={`Everyone who can sign in.${review ? " People who upload documents wait under “Waiting for review” until you check their files." : ""}`}
        actions={manage ? <Button onClick={() => open("create")}>Create user</Button> : null}
      />

      <Tabs value={tab} onChange={setTab}>
        <TabList>
          <Tab value="all">All users</Tab>
          {review ? (
            <Tab value="review">
              <CountedLabel count={waiting}>Waiting for review</CountedLabel>
            </Tab>
          ) : null}
          {manage ? (
            <Tab value="approval">
              <CountedLabel count={toApprove}>Waiting for approval</CountedLabel>
            </Tab>
          ) : null}
        </TabList>
      </Tabs>

      {tab === "review" ? (
        queue.error ? (
          <ErrorState title="Could not load the review list" description={queue.error.message} action={<Button onClick={queue.reload}>Try again</Button>} />
        ) : (
          <ReviewQueue users={queue.data} onReview={setDocsFor} />
        )
      ) : tab === "approval" ? (
        requests.error ? (
          <ErrorState title="Could not load the new accounts" description={requests.error.message} action={<Button onClick={requests.reload}>Try again</Button>} />
        ) : (
          <ApprovalQueue requests={requests.data} onDone={reloadAll} />
        )
      ) : (
        <>
          <div className="flex flex-wrap items-end gap-3">
            <Select
              label="Role"
              value={role}
              onChange={(e) => setRole(e.target.value)}
              options={[{ value: "all", label: "All roles" }, ...roleNames.map((r) => ({ value: r, label: roleLabel(r) }))]}
            />
            <Input label="Search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name or email" />
            {list.data ? (
              <p className="pb-2.5 text-sm text-secondary">
                {list.data.length} {list.data.length === 1 ? "person" : "people"}
              </p>
            ) : null}
          </div>

          {list.error ? (
            <ErrorState title="Could not load users" description={list.error.message} action={<Button onClick={list.reload}>Try again</Button>} />
          ) : (
            <DataTable
              className="lg:overflow-visible"
              emptyMessage={list.data ? "No users match." : "Loading…"}
              rows={list.data || []}
              columns={[
                {
                  key: "name",
                  label: "User",
                  render: (u) => (
                    <div className={u.isActive || u.awaitingApproval ? "" : "opacity-60"}>
                      <p className="font-medium">{u.fullName}</p>
                      <p className="text-xs text-secondary">{u.email}</p>
                    </div>
                  ),
                },
                {
                  key: "role",
                  label: "Role",
                  render: (u) =>
                    u.role ? (
                      <span title={stripClauses(roleInfo[u.role])}>
                        <Badge tone={ROLE_TONE[u.role] || "slate"}>{roleLabel(u.role)}</Badge>
                      </span>
                    ) : (
                      <span className="text-secondary">—</span>
                    ),
                },
                {
                  key: "detail",
                  label: "University / office",
                  render: (u) => (
                    <div className="max-w-56 whitespace-normal">
                      {[dutyLabel(u), u.designation, u.department, u.institution || u.university].filter(Boolean).join(" · ") || (
                        <span className="text-secondary">—</span>
                      )}
                    </div>
                  ),
                },
                {
                  key: "documents",
                  label: "Documents",
                  render: (u) =>
                    u.documents ? (
                      <button type="button" onClick={() => setDocsFor(u)} className="inline-flex items-center gap-2 text-left hover:underline">
                        {u.documents} file{u.documents === 1 ? "" : "s"}
                        {u.documentsToReview ? <Badge tone="amber">{u.documentsToReview} to check</Badge> : null}
                      </button>
                    ) : (
                      <span className="text-secondary">None yet</span>
                    ),
                },
                {
                  key: "status",
                  label: "Status",
                  render: (u) => {
                    const s = statusOf(u);
                    return (
                      <span className={cn("inline-flex items-center gap-1.5 text-xs", s.text)}>
                        <span className={cn("h-1.5 w-1.5 rounded-full", s.dot)} /> {s.label}
                      </span>
                    );
                  },
                },
                { key: "created", label: "Joined", render: (u) => <span className="text-secondary">{formatDate(u.createdAt)}</span> },
                {
                  key: "act",
                  label: <span className="sr-only">Actions</span>,
                  render: (u) =>
                    manage ? (
                      <div className="flex items-center justify-end gap-1">
                        <Button size="sm" variant="outline" onClick={() => open("edit", u)}>
                          Edit
                        </Button>
                        <DropdownMenu
                          trigger={
                            <IconButton label={`More for ${u.fullName}`}>
                              <MoreHorizontal className="h-4 w-4" />
                            </IconButton>
                          }
                          items={
                            u.awaitingApproval
                              ? [{ label: "Go to approval", onClick: () => setTab("approval") }]
                              : [
                                  { label: "Documents", onClick: () => setDocsFor(u) },
                                  needsApproval(u.role)
                                    ? { label: "Send password link", disabled: busy || !u.isActive, onClick: () => sendLink(u) }
                                    : { label: "Reset password", onClick: () => open("password", u) },
                                  ...(u.role === "Admin" && u.id !== me?.id ? [{ label: "Change duty", onClick: () => open("duty", u) }] : []),
                                  { divider: true },
                                  u.isActive
                                    ? { label: "Deactivate account", danger: true, disabled: busy, onClick: () => toggleActive(u) }
                                    : { label: "Activate account", disabled: busy, onClick: () => toggleActive(u) },
                                ]
                          }
                        />
                      </div>
                    ) : (
                      <Button size="sm" variant="ghost" onClick={() => setDocsFor(u)}>
                        Documents
                      </Button>
                    ),
                },
              ]}
            />
          )}
        </>
      )}

      {docsFor ? <UserDocumentsModal user={docsFor} onClose={() => setDocsFor(null)} onChanged={reloadAll} /> : null}

      <Modal
        open={modal?.mode === "create" || modal?.mode === "edit"}
        onClose={() => setModal(null)}
        title={creating ? "Create user" : `Edit ${modal?.user?.fullName || ""}`}
        description={creating ? "The role is fixed once the user is created." : `Role: ${modal?.user?.role ? roleLabel(modal.user.role) : "—"}`}
        size="lg"
      >
        <div className="space-y-4">
          <div className="grid gap-4 sm:grid-cols-2">
            <Input label="Full name" value={form.fullName} onChange={set("fullName")} required />
            <Input
              label="Email"
              type="email"
              value={form.email}
              onChange={set("email")}
              disabled={!creating && guarded}
              className={!creating && guarded ? "cursor-not-allowed opacity-60" : ""}
              hint={!creating && guarded ? "Password links go here, so it cannot change. For another address, create a new account and deactivate this one." : null}
              required
            />
            <Input label="Phone" value={form.phone} onChange={set("phone")} />
            {creating ? (
              <>
                {guarded ? null : (
                  <Input
                    label="Initial password"
                    type="password"
                    value={form.password}
                    onChange={set("password")}
                    hint="At least 6 characters with a digit."
                    required
                  />
                )}
                <Select
                  label="Role"
                  value={form.role}
                  onChange={(e) => setForm({ ...form, role: e.target.value, duty: "" })}
                  options={roleNames.map((r) => ({ value: r, label: roleLabel(r) }))}
                />
              </>
            ) : null}
            {effectiveRole !== "Student" ? (
              <Input label="Designation" value={form.designation} onChange={set("designation")} placeholder="e.g. Deputy Director" />
            ) : null}
            {effectiveRole === "Institution" ? (
              <SearchSelect
                label="Institution"
                value={form.institutionId}
                onChange={(v) => setForm({ ...form, institutionId: v })}
                options={(institutions.data || []).map((u) => ({ value: String(u.id), label: u.name, sub: u.shortName, search: u.nameBn || "" }))}
                placeholder={institutions.data ? "Search institution…" : "Loading…"}
              />
            ) : null}
            {creating && effectiveRole === "Admin" ? (
              <DutySelect
                value={form.duty}
                onChange={set("duty")}
                hint="Change it later from the menu of the account."
              />
            ) : null}
            {effectiveRole === "Mentor" ? (
              <Select
                label="Department"
                value={form.departmentId}
                onChange={set("departmentId")}
                options={departments.map((d) => ({ value: String(d.id), label: d.name }))}
                placeholder="Choose department"
              />
            ) : null}
          </div>

          {creating && guarded ? <ApprovalNote /> : null}

          {effectiveRole === "Student" ? (
            <fieldset className="space-y-3 rounded-xl border border-slate-200 p-4 dark:border-slate-700">
              <legend className="px-1 text-sm font-medium">Academic details (used for the eligibility check) <ClauseInfo scheme="internship" clause="cl.7" /></legend>
              <div className="grid gap-4 sm:grid-cols-2">
                <Input label="University" value={form.university} onChange={set("university")} />
                <Input label="Programme" value={form.programme} onChange={set("programme")} placeholder="e.g. BSc in CSE" />
                <Select
                  label="Level"
                  value={form.level}
                  onChange={set("level")}
                  options={[
                    { value: "Undergraduate", label: "Undergraduate" },
                    { value: "Postgraduate", label: "Postgraduate" },
                  ]}
                />
                <Input label="Year of study" type="number" value={form.currentYear} onChange={set("currentYear")} hint={<>4th year qualifies <ClauseInfo scheme="internship" clause="cl.7 ক" /></>} />
                <Input
                  label="Graduation month"
                  type="month"
                  value={form.graduationMonth}
                  onChange={set("graduationMonth")}
                  hint={<>Within 12 months qualifies <ClauseInfo scheme="internship" clause="cl.7 খ" /></>}
                />
              </div>
              <Checkbox label="Identity verified" checked={form.identityVerified} onChange={(e) => setForm({ ...form, identityVerified: e.target.checked })} />
            </fieldset>
          ) : null}

          {error ? (
            <p role="alert" className="text-sm text-danger">
              {error}
            </p>
          ) : null}
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={() => setModal(null)}>
              Cancel
            </Button>
            <Button onClick={save} disabled={busy}>
              {creating ? "Create user" : "Save changes"}
            </Button>
          </div>
        </div>
      </Modal>

      <Modal open={modal?.mode === "password"} onClose={() => setModal(null)} title={`Reset password for ${modal?.user?.fullName || ""}`} size="sm">
        <div className="space-y-4">
          <Input
            label="New password"
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            hint="At least 6 characters with a digit."
          />
          {error ? (
            <p role="alert" className="text-sm text-danger">
              {error}
            </p>
          ) : null}
          <Button onClick={resetPassword} disabled={busy}>
            Reset password
          </Button>
        </div>
      </Modal>

      <Modal
        open={modal?.mode === "duty"}
        onClose={() => setModal(null)}
        title={`Change the duty of ${modal?.user?.fullName || ""}`}
        description="Applies at once, also where this person is signed in now."
        size="sm"
      >
        <div className="space-y-4">
          <DutySelect value={duty} onChange={(e) => setDuty(e.target.value)} />
          {error ? (
            <p role="alert" className="text-sm text-danger">
              {error}
            </p>
          ) : null}
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={() => setModal(null)}>
              Cancel
            </Button>
            <Button onClick={saveDuty} disabled={busy || !duty || duty === modal?.user?.duty}>
              Change duty
            </Button>
          </div>
        </div>
      </Modal>

      {link ? <PasswordLinkDialog account={link.account} url={link.url} onClose={() => setLink(null)} /> : null}
    </div>
  );
}
