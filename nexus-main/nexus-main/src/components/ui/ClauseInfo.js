"use client";

import { useEffect, useId, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { usePathname } from "next/navigation";
import { Info } from "lucide-react";
import { cn } from "@/lib/cn";
import { POLICIES } from "./policies";

const WIDTH = 256;
const GAP = 6;

function schemeOf(pathname) {
  if (pathname?.startsWith("/softskill")) return "softskill";
  if (pathname?.startsWith("/internship")) return "internship";
  return undefined;
}

/**
 * A small info icon beside a title that names the policy clause the feature meets.
 * Hover or keyboard focus shows it; a click pins it open (for touch screens), and a click elsewhere or Escape closes it.
 * The bubble is rendered into document.body, so a card's transform or overflow cannot clip it or paint over it.
 *
 * @param clause  The reference as the policy writes it: "cl.10", "cl.11 ছ", "cl.6–15".
 * @param note    One short line on what the clause asks for here.
 * @param policy  Which policy the clause belongs to, shown above the note.
 * @param scheme  "internship" or "softskill": shorthand for that scheme's policy when `policy` is not given.
 *                Left out, it follows the page: /softskill/... or /internship/...
 */
export function ClauseInfo({ clause, note, policy, scheme, className }) {
  const pathname = usePathname();
  const policyName = policy || POLICIES[scheme || schemeOf(pathname)];
  const ref = useRef(null);
  const id = useId();
  const [hover, setHover] = useState(false);
  const [pinned, setPinned] = useState(false);
  const [pos, setPos] = useState(null);
  const open = hover || pinned;

  useEffect(() => {
    if (!open) return undefined;
    const place = () => {
      const r = ref.current?.getBoundingClientRect();
      if (!r) return;
      const left = Math.min(Math.max(8, r.left + r.width / 2 - WIDTH / 2), window.innerWidth - WIDTH - 8);
      const below = r.bottom + 140 < window.innerHeight;
      setPos(below ? { top: r.bottom + GAP, left } : { bottom: window.innerHeight - r.top + GAP, left });
    };
    place();
    window.addEventListener("scroll", place, true);
    window.addEventListener("resize", place);
    return () => {
      window.removeEventListener("scroll", place, true);
      window.removeEventListener("resize", place);
    };
  }, [open]);

  useEffect(() => {
    if (!pinned) return undefined;
    const onDown = (e) => {
      if (!ref.current?.contains(e.target)) setPinned(false);
    };
    const onKey = (e) => {
      if (e.key === "Escape") setPinned(false);
    };
    document.addEventListener("mousedown", onDown);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("mousedown", onDown);
      document.removeEventListener("keydown", onKey);
    };
  }, [pinned]);

  if (!clause) return null;

  return (
    <>
      <button
        ref={ref}
        type="button"
        aria-label={`Policy clause ${clause}`}
        aria-describedby={open ? id : undefined}
        aria-expanded={pinned}
        onClick={(e) => {
          e.preventDefault();
          e.stopPropagation();
          setPinned((p) => !p);
        }}
        onMouseEnter={() => setHover(true)}
        onMouseLeave={() => setHover(false)}
        onFocus={() => setHover(true)}
        onBlur={() => setHover(false)}
        className={cn(
          "inline-flex h-4 w-4 shrink-0 items-center justify-center rounded-full align-middle text-slate-400 transition hover:text-nexus-600 focus-visible:text-nexus-600 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-nexus-400 dark:text-slate-500 dark:hover:text-nexus-300",
          pinned && "text-nexus-600 dark:text-nexus-300",
          className,
        )}
      >
        <Info className="h-3.5 w-3.5" />
      </button>
      {open && pos && typeof document !== "undefined"
        ? createPortal(
            <span
              id={id}
              role="tooltip"
              style={{ position: "fixed", width: WIDTH, ...pos }}
              className="pointer-events-none z-[100] rounded-lg bg-slate-900 px-3 py-2 text-left text-xs leading-relaxed font-normal tracking-normal normal-case text-white shadow-lg dark:bg-slate-700"
            >
              <span className="block font-semibold text-nexus-200">
                {clause}
                {policyName ? <span className="font-normal text-slate-300"> · {policyName}</span> : null}
              </span>
              {note ? <span className="mt-0.5 block text-slate-100">{note}</span> : null}
            </span>,
            document.body,
          )
        : null}
    </>
  );
}

/**
 * The info icon for one eligibility rule from the API. A rule's `clause` is either a policy reference ("cl.7 (ক)")
 * or "Nexus rule", a check the platform adds on top of the policy.
 */
export function RuleClause({ clause, label, policy, className }) {
  if (!clause) return null;
  const own = /nexus rule/i.test(clause);
  return (
    <ClauseInfo
      clause={own ? "Nexus rule" : clause}
      policy={own ? undefined : policy}
      note={own ? "A check Nexus adds on top of the policy." : `This condition comes from ${clause}: ${label}.`}
      className={className}
    />
  );
}
