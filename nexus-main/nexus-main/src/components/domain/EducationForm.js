"use client";

import { useState } from "react";
import { Button, Input, Modal, RadioGroup, SearchSelect, Select } from "@/components/ui";
import { ClauseInfo } from "@/components/ui/ClauseInfo";
import { useAction, useApiQuery } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { cn } from "@/lib/cn";

export const LEVELS = [
  { value: "Ssc", label: "SSC or equivalent" },
  { value: "Hsc", label: "HSC or equivalent" },
  { value: "Diploma", label: "Diploma" },
  { value: "Bachelor", label: "Bachelor's degree" },
  { value: "Master", label: "Master's degree" },
  { value: "Doctorate", label: "Doctorate" },
];
export const LEVEL_LABEL = Object.fromEntries(LEVELS.map((l) => [l.value, l.label]));
export const TERTIARY = ["Bachelor", "Master", "Doctorate"];
const STATUSES = [
  { value: "Studying", label: "Still studying" },
  { value: "Completed", label: "Completed (result published)" },
];
const YEARS = [1, 2, 3, 4, 5, 6].map((y) => ({ value: String(y), label: `Year ${y}` }));
const OTHER = "other";
export const EMPTY_EDUCATION = { level: "Bachelor", universityId: "", institution: "", programme: "", status: "Studying", currentYear: "", resultMonth: "", result: "", isMain: false };

/** "2026-05" → "May 2026". */
export function monthLabel(value) {
  if (!value) return null;
  const [y, m] = value.split("-").map(Number);
  return new Date(y, m - 1, 1).toLocaleDateString("en-GB", { month: "short", year: "numeric" });
}

function thisMonth() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}`;
}

export function toForm(e) {
  return {
    level: e.level,
    universityId: e.universityId ? String(e.universityId) : TERTIARY.includes(e.level) ? OTHER : "",
    institution: e.institution || "",
    programme: e.programme || "",
    status: e.status,
    currentYear: e.currentYear != null ? String(e.currentYear) : "",
    resultMonth: e.resultMonth || "",
    result: e.result || "",
    isMain: e.isMain,
  };
}

/**
 * Same rules as the API, so most mistakes show next to the field before saving. `institution` is set when an
 * institution fills the form for its student: the main line is then always there, so no university is chosen.
 */
export function validateEducation(f, institution) {
  const e = {};
  const picked = TERTIARY.includes(f.level) && f.universityId && f.universityId !== OTHER;
  if (institution && f.isMain) {
    if (!TERTIARY.includes(f.level)) e.level = "The main education is a bachelor's degree or higher.";
  } else if (!institution && TERTIARY.includes(f.level) && !f.universityId) e.institution = "Choose your university, or “Not on the list”.";
  else if (!picked && !f.institution.trim()) e.institution = "Institution is required.";
  if (f.level !== "Ssc" && f.level !== "Hsc" && !f.programme.trim()) e.programme = "Programme or department is required.";
  const now = thisMonth();
  if (f.status === "Studying") {
    if (f.level === "Bachelor" && !f.currentYear) e.currentYear = "Choose your year of study.";
    if (f.resultMonth && f.resultMonth < now) e.resultMonth = "This month has passed. If the result is out, choose “Completed”.";
  } else {
    if (!f.resultMonth) e.resultMonth = "Enter the month the result was published.";
    else if (f.resultMonth > now) e.resultMonth = "This month is still ahead. If you are still studying, choose “Still studying”.";
  }
  return e;
}

/** The form as the API's education request. */
export function educationBody(form) {
  const tertiary = TERTIARY.includes(form.level);
  const picked = tertiary && form.universityId && form.universityId !== OTHER;
  return {
    level: form.level,
    universityId: picked ? Number(form.universityId) : null,
    institution: picked ? null : form.institution.trim(),
    programme: form.programme.trim() || null,
    status: form.status,
    currentYear: form.status === "Studying" && form.currentYear ? Number(form.currentYear) : null,
    resultMonth: form.resultMonth || null,
    result: form.result.trim() || null,
    isMain: tertiary && form.isMain,
  };
}

/** The inputs of one education line. `institution`: see validateEducation. */
export function EducationFields({ form, errors, set, institution }) {
  const universities = useApiQuery(institution ? null : "/universities");
  const onInput = (key) => (e) => set(key)(e.target.value);
  const school = form.level === "Ssc" || form.level === "Hsc";
  const studying = form.status === "Studying";
  const tertiary = TERTIARY.includes(form.level);
  const atInstitution = Boolean(institution) && form.isMain;
  const picked = tertiary && form.universityId && form.universityId !== OTHER;
  const universityOptions = [
    ...(universities.data || []).map((u) => ({ value: String(u.id), label: u.name, sub: u.shortName, search: u.nameBn || "" })),
    { value: OTHER, label: "Not on the list", sub: "Type the name yourself" },
  ];

  return (
    <div className="space-y-4">
      <div className="grid gap-4 sm:grid-cols-2">
        <Select
          label="Level"
          value={form.level}
          onChange={onInput("level")}
          options={institution && form.isMain ? LEVELS.filter((l) => TERTIARY.includes(l.value)) : LEVELS}
          error={errors.level}
        />
        {atInstitution ? <Input label="University" value={institution} disabled readOnly /> : null}
        {tertiary && !institution ? (
          <div className="space-y-1">
            <p className="text-sm font-medium">University</p>
            <SearchSelect
              value={form.universityId}
              onChange={set("universityId")}
              options={universityOptions}
              placeholder={universities.data ? "Search your university…" : "Loading…"}
            />
            {errors.institution && !picked && form.universityId !== OTHER ? <p className="text-xs text-danger">{errors.institution}</p> : null}
            <p className="text-xs text-secondary">The Soft Skill Training is for public universities on this list. <ClauseInfo scheme="softskill" clause="cl.7" /></p>
          </div>
        ) : null}
        {!atInstitution && (institution || !tertiary || form.universityId === OTHER) ? (
          <Input
            label={school ? "School or college" : "University or institute"}
            value={form.institution}
            onChange={onInput("institution")}
            error={errors.institution}
            disabled={Boolean(picked)}
            maxLength={200}
            required
          />
        ) : null}
        <Input
          label={school ? "Group" : "Programme / department"}
          value={form.programme}
          onChange={onInput("programme")}
          error={errors.programme}
          placeholder={school ? "e.g. Science" : "e.g. BSc in Computer Science and Engineering"}
          maxLength={200}
          required={!school}
        />
        <Input
          label="Result"
          value={form.result}
          onChange={onInput("result")}
          placeholder={school ? "e.g. GPA 5.00" : "e.g. CGPA 3.62 / 4.00"}
          maxLength={50}
        />
      </div>
      <RadioGroup label="Status" name="status" options={STATUSES} value={form.status} onChange={set("status")} />
      <div className="grid gap-4 sm:grid-cols-2">
        {studying && !school ? (
          <Select
            label="Year of study"
            value={form.currentYear}
            onChange={onInput("currentYear")}
            options={YEARS}
            placeholder="Choose a year"
            error={errors.currentYear}
            hint={form.level === "Bachelor" ? "Year 1–2: Soft Skill Training. Year 4: UGC Internship." : undefined}
          />
        ) : null}
        <Input
          label={studying ? "Expected result month" : "Result published (month)"}
          type="month"
          value={form.resultMonth}
          onChange={onInput("resultMonth")}
          error={errors.resultMonth}
          required={!studying}
          hint={studying ? "Optional." : tertiary ? <>The UGC Internship accepts you for 12 months after this. <ClauseInfo scheme="internship" clause="cl.7 খ, গ" /></> : undefined}
        />
      </div>
    </div>
  );
}

/**
 * Adds or edits one education line. `basePath` is whose lines: the signed-in person's by default, or a student's when
 * their institution (`institution`, its name) edits them.
 */
export function EducationModal({ id, initial, canBeMain, onClose, onSaved, basePath = "/me/educations", institution }) {
  const { run, busy } = useAction();
  const [form, setForm] = useState(initial);
  const [errors, setErrors] = useState({});
  const [error, setError] = useState("");
  const tertiary = TERTIARY.includes(form.level);

  const set = (key) => (value) => {
    setForm((f) => ({ ...f, [key]: value }));
    if (errors[key]) setErrors((x) => ({ ...x, [key]: undefined }));
  };

  const save = async (e) => {
    e.preventDefault();
    const found = validateEducation(form, institution);
    setErrors(found);
    setError("");
    if (Object.keys(found).length) return;
    const body = educationBody(form);
    try {
      const saved = await run(
        () => (id ? api.put(`${basePath}/${id}`, body) : api.post(basePath, body)),
        id ? "Education updated" : "Education added",
        {
          silentError: true,
        },
      );
      if (saved) onSaved(saved);
    } catch (err) {
      setError(err.message);
    }
  };

  return (
    <Modal open onClose={onClose} title={id ? "Edit education" : "Add education"} size="lg">
      <form onSubmit={save} className="space-y-4" noValidate>
        <EducationFields form={form} errors={errors} set={set} institution={institution} />
        {tertiary && !initial.isMain ? (
          <label className={cn("flex items-start gap-2 text-sm", !canBeMain && "opacity-60")}>
            <input type="checkbox" className="mt-0.5" checked={form.isMain} disabled={!canBeMain} onChange={(e) => set("isMain")(e.target.checked)} />
            <span>
              Make this my main education
              <span className="block text-xs text-secondary">
                {canBeMain ? "The UGC Internship's eligibility check reads the main line." : "Locked while an application is in progress."}
              </span>
            </span>
          </label>
        ) : null}
        {error ? (
          <p role="alert" className="rounded-lg bg-red-50 p-2 text-sm text-danger">
            {error}
          </p>
        ) : null}
        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={onClose} disabled={busy}>
            Cancel
          </Button>
          <Button type="submit" disabled={busy}>
            {busy ? "Saving…" : "Save"}
          </Button>
        </div>
      </form>
    </Modal>
  );
}
