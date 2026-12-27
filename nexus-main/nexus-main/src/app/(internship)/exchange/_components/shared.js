"use client";

import { FileText } from "lucide-react";
import { useOpenFile } from "@/hooks/useOpenDocument";
import { formatCurrency } from "@/lib/formatters";

export const PATH = "/exchange/proposals";

/** "BDT 25,000 per class, BDT 16,667 per hour", so the charge can be judged against the time. */
export const rates = (amount, classes, hours) =>
  `${formatCurrency(Math.round(amount / classes))} per class, ${formatCurrency(Math.round(amount / hours))} per hour`;

export function ErrorLine({ children }) {
  return children ? (
    <p role="alert" className="rounded-lg bg-red-50 p-2 text-sm text-danger">
      {children}
    </p>
  ) : null;
}

/** Opens the lecturer's CV in a new tab. */
export function CvLink({ course }) {
  const viewer = useOpenFile();
  return (
    <button
      type="button"
      disabled={viewer.busy}
      className="inline-flex items-center gap-1.5 text-left text-sm font-medium [overflow-wrap:anywhere] text-nexus-700 hover:underline dark:text-nexus-300"
      onClick={() => viewer.open(course.cvUrl)}
    >
      <FileText className="h-4 w-4 shrink-0" /> {course.cvFileName}
    </button>
  );
}

/** One titled card of a dialog. */
export function Part({ icon: Icon, title, description, children }) {
  return (
    <section aria-label={title} className="rounded-2xl border border-[#d5e3df] bg-nexus-50/70 p-4 dark:border-nexus-700 dark:bg-nexus-800/40">
      <div className="mb-4 flex items-center gap-3">
        <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-nexus-600 text-white">
          <Icon className="h-4 w-4" aria-hidden />
        </span>
        <div>
          <h3 className="text-sm font-semibold">{title}</h3>
          {description ? <p className="text-xs text-secondary">{description}</p> : null}
        </div>
      </div>
      <div className="grid gap-4 sm:grid-cols-2">{children}</div>
    </section>
  );
}

/** A field over both columns of a Part. */
export function Wide({ children }) {
  return <div className="sm:col-span-2">{children}</div>;
}

/** Stays in view while the dialog scrolls. The negative margins cancel the dialog's padding. */
export function DialogFooter({ children }) {
  return (
    <div className="sticky -bottom-4 z-10 -mx-5 -mb-4 space-y-3 rounded-b-2xl border-t border-[#d5e3df] bg-cream px-5 py-3 dark:border-nexus-700 dark:bg-nexus-900">
      {children}
    </div>
  );
}
