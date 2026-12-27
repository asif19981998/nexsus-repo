"use client";

import { useRef, useState } from "react";
import { BookOpen, CalendarDays, FileCheck2, Upload, UserRound, Wallet } from "lucide-react";
import { Button, Input, Modal, Textarea } from "@/components/ui";
import { useAction } from "@/hooks/useApi";
import { api } from "@/lib/api";
import { cn } from "@/lib/cn";
import { COURSE_MODE } from "@/lib/exchangePermissions";
import { formatCurrency } from "@/lib/formatters";
import { CvLink, DialogFooter, ErrorLine, Part, PATH, rates, Wide } from "./shared";

const FIELDS = [
  "lecturerName",
  "lecturerCountry",
  "lecturerExpertise",
  "isDiaspora",
  "topic",
  "classCount",
  "hoursPerClass",
  "purpose",
  "outline",
  "audience",
  "studentCount",
  "startDate",
  "endDate",
  "mode",
  "amount",
  "note",
];
const YES_NO = [
  { value: "true", label: "Yes" },
  { value: "false", label: "No" },
];
const MODES = Object.entries(COURSE_MODE).map(([value, label]) => ({ value, label }));
const MAX_CV_BYTES = 5 * 1024 * 1024;

/** The form an institution sends to UGC. `course` is the one being changed, or null for a new one. */
export function CourseForm({ course, onClose, onSaved }) {
  const { run, busy } = useAction();
  const [form, setForm] = useState(() => Object.fromEntries(FIELDS.map((k) => [k, course?.[k] == null ? "" : String(course[k])])));
  const [cv, setCv] = useState(null);
  const [error, setError] = useState("");
  const set = (k, value) => setForm((f) => ({ ...f, [k]: value }));
  const bind = (k) => ({ value: form[k], onChange: (e) => set(k, e.target.value) });
  const pick = (k) => ({ value: form[k], onChange: (value) => set(k, value) });
  const classes = Number(form.classCount);
  const amount = Number(form.amount);
  const hours = Number((classes * Number(form.hoursPerClass)).toFixed(2));

  const save = async (e) => {
    e.preventDefault();
    setError("");
    if (form.amount.trim() && !Number.isInteger(amount)) return setError("Enter the amount in whole taka.");
    if (form.classCount.trim() && !Number.isInteger(classes)) return setError("Enter a whole number of classes.");
    if (form.studentCount.trim() && !Number.isInteger(Number(form.studentCount))) return setError("Enter a whole number of students.");
    // Empty fields are left out, so the API names the missing one.
    const body = new FormData();
    FIELDS.forEach((k) => form[k].trim() && body.append(k, form[k].trim()));
    if (cv) body.append("cv", cv);
    const resend = !course || course.status === "Rejected";
    try {
      await run(() => (course ? api.put(`${PATH}/${course.id}`, body) : api.post(PATH, body)), resend ? "Sent to UGC" : "Changes saved", { silentError: true });
      onSaved();
    } catch (err) {
      setError(err.message);
    }
  };

  return (
    <Modal
      open
      onClose={onClose}
      title={course ? "Change course" : "New course"}
      description="Fields marked * are required. The rest are optional, but help UGC decide."
      size="lg"
      className="max-w-3xl"
    >
      <form onSubmit={save} className="space-y-4" noValidate>
        <Part icon={UserRound} title="Lecturer" description="A teacher, or an expert in a practical field.">
          <Input label="Lecturer's name" {...bind("lecturerName")} maxLength={150} required />
          <Input label="Country" {...bind("lecturerCountry")} placeholder="e.g. United Kingdom" maxLength={150} required />
          <Wide>
            <Input
              label="Profession or expertise"
              {...bind("lecturerExpertise")}
              placeholder="e.g. Professor of Physics, University of Oxford, or Solar power engineer"
              maxLength={150}
              required
            />
          </Wide>
          <Wide>
            <CvPicker course={course} file={cv} onPick={setCv} onError={setError} />
          </Wide>
          <Wide>
            <Choice label="Is the lecturer a Bangladeshi living abroad (diaspora)?" options={YES_NO} {...pick("isDiaspora")} />
          </Wide>
        </Part>

        <Part icon={BookOpen} title="Course" description="What will be taught, and to whom.">
          <Wide>
            <Input label="Topic" {...bind("topic")} placeholder="e.g. Machine Learning" maxLength={150} required />
          </Wide>
          <Input label="Number of classes" type="number" min={1} {...bind("classCount")} required />
          <Input label="Hours per class" type="number" min={0.25} step={0.25} {...bind("hoursPerClass")} required />
          <Input label="Who it is for" {...bind("audience")} placeholder="e.g. CSE 4th year students" maxLength={150} />
          <Input label="Number of students" type="number" min={1} {...bind("studentCount")} />
          <Wide>
            <Textarea label="Course outline" {...bind("outline")} placeholder={"Class 1: …\nClass 2: …"} rows={4} maxLength={4000} />
          </Wide>
          <Wide>
            <Textarea
              label="Why it is needed"
              {...bind("purpose")}
              placeholder="What the students will gain, and why your own teachers cannot take it."
              rows={3}
              maxLength={1000}
            />
          </Wide>
        </Part>

        <Part icon={CalendarDays} title="Schedule" description="When and how the classes are held.">
          <Input label="Start date" type="date" {...bind("startDate")} max={form.endDate} />
          <Input label="End date" type="date" {...bind("endDate")} min={form.startDate} />
          <Wide>
            <Choice label="How the classes are held" options={MODES} {...pick("mode")} />
          </Wide>
        </Part>

        <Part icon={Wallet} title="Cost" description="UGC sends this to your institution's bank account; you pay the lecturer.">
          <Wide>
            <Input
              label="Lecturer's charge for the whole course (BDT)"
              type="number"
              min={1}
              {...bind("amount")}
              hint={hours > 0 && amount > 0 ? rates(amount, classes, hours) : null}
              required
            />
          </Wide>
          <Wide>
            <Textarea label="Note" {...bind("note")} placeholder="Anything else UGC should know." rows={2} maxLength={1000} />
          </Wide>
        </Part>

        <DialogFooter>
          <ErrorLine>{error}</ErrorLine>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="text-sm">
              {amount > 0 ? <strong>{formatCurrency(amount)}</strong> : null}
              {amount > 0 && hours > 0 ? " · " : null}
              {hours > 0 ? <span className="text-secondary">{`${hours} hours in ${classes} ${classes === 1 ? "class" : "classes"}`}</span> : null}
            </p>
            {/* On the left on a phone, where the assistant button floats over the right corner. */}
            <div className="flex gap-2 max-sm:w-full sm:ml-auto">
              <Button type="button" variant="ghost" onClick={onClose}>
                Cancel
              </Button>
              <Button type="submit" disabled={busy}>
                {course && course.status !== "Rejected" ? "Save changes" : "Send to UGC"}
              </Button>
            </div>
          </div>
        </DialogFooter>
      </form>
    </Modal>
  );
}

/** An optional choice among a few: all in view, and a second click on the chosen one clears it. */
function Choice({ label, options, value, onChange }) {
  return (
    <div role="group" aria-label={label} className="space-y-1.5">
      <p className="text-sm font-medium text-slate-800 dark:text-slate-200">{label}</p>
      <div className="flex flex-wrap gap-2">
        {options.map((o) => {
          const chosen = o.value === value;
          return (
            <button
              key={o.value}
              type="button"
              aria-pressed={chosen}
              onClick={() => onChange(chosen ? "" : o.value)}
              className={cn(
                "h-9 rounded-lg border px-4 text-sm font-medium transition-colors focus:ring-2 focus:ring-nexus-600/30 focus:outline-none",
                chosen
                  ? "border-nexus-600 bg-nexus-600 text-white"
                  : "border-[#d5e3df] bg-cream text-nexus-800 hover:border-nexus-600 dark:border-nexus-700 dark:bg-nexus-900 dark:text-nexus-200 dark:hover:border-nexus-400",
              )}
            >
              {o.label}
            </button>
          );
        })}
      </div>
    </div>
  );
}

/** Chooses or drops the lecturer's CV. When a course already has one, a new file replaces it. */
function CvPicker({ course, file, onPick, onError }) {
  const input = useRef(null);
  const [over, setOver] = useState(false);
  const saved = Boolean(course?.cvUrl);

  const take = (f) => {
    if (!f) return;
    const wrong = !f.name.toLowerCase().endsWith(".pdf") ? "The CV must be a PDF file." : f.size > MAX_CV_BYTES ? "The CV can be at most 5 MB." : "";
    onError(wrong);
    if (!wrong) onPick(f);
  };

  return (
    <div className="space-y-1.5">
      <p className="text-sm font-medium text-slate-800 dark:text-slate-200">
        Lecturer&apos;s CV
        {saved ? null : <span className="ml-0.5 text-danger">*</span>}
      </p>
      <div
        onDragOver={(e) => {
          e.preventDefault();
          setOver(true);
        }}
        onDragLeave={() => setOver(false)}
        onDrop={(e) => {
          e.preventDefault();
          setOver(false);
          take(e.dataTransfer.files?.[0]);
        }}
        className={cn(
          "flex flex-wrap items-center gap-3 rounded-xl border border-dashed bg-cream p-3 transition-colors dark:bg-nexus-900",
          over ? "border-nexus-600 ring-2 ring-nexus-600/20" : "border-nexus-400/60 dark:border-nexus-500/60",
        )}
      >
        <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-lg bg-nexus-100/60 text-nexus-700 dark:bg-nexus-800 dark:text-nexus-200">
          {file || saved ? <FileCheck2 className="h-5 w-5" aria-hidden /> : <Upload className="h-5 w-5" aria-hidden />}
        </span>
        <div className="min-w-0 flex-1 basis-40">
          {file ? (
            <p className="text-sm font-medium [overflow-wrap:anywhere]">{file.name}</p>
          ) : saved ? (
            <CvLink course={course} />
          ) : (
            <p className="text-sm font-medium">Drop the CV here, or choose a file</p>
          )}
          <p className="text-xs text-secondary">
            {file ? `${Math.max(1, Math.round(file.size / 1024))} KB${saved ? ", replaces the current CV" : ""}` : "PDF, up to 5 MB"}
          </p>
        </div>
        <div className="flex gap-2">
          {file ? (
            <Button type="button" size="sm" variant="ghost" onClick={() => onPick(null)}>
              Remove
            </Button>
          ) : null}
          <Button type="button" size="sm" variant="outline" onClick={() => input.current?.click()}>
            {file || saved ? "Replace" : "Choose file"}
          </Button>
        </div>
        <input
          ref={input}
          id="lecturer-cv"
          type="file"
          accept=".pdf"
          className="hidden"
          aria-label="Lecturer's CV"
          onChange={(e) => {
            take(e.target.files?.[0]);
            e.target.value = ""; // so the same file can be chosen again
          }}
        />
      </div>
    </div>
  );
}
