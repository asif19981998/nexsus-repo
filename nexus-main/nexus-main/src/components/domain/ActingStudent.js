"use client";

import Link from "next/link";
import { createContext, useContext } from "react";
import { useSession } from "@/hooks/useApi";

const ActingContext = createContext(null);

/** Wraps the student's own programme screens when an institution account uses them for one of its students. */
export function ActingStudent({ id, onDocuments, children }) {
  return <ActingContext.Provider value={{ id, onDocuments }}>{children}</ActingContext.Provider>;
}

const always = () => true;
const same = (p) => p;

/**
 * Whose programme screens these are. For the student: their own permissions and the `…/me` API paths. Inside
 * <ActingStudent>: the same calls under `/institution/students/{id}`; the API checks the institution's right to act.
 * `say(own, acting)` picks the wording.
 */
export function useSelf() {
  const { can } = useSession();
  const acting = useContext(ActingContext);
  if (!acting) return { acting: false, can, path: same, say: (own) => own };
  const base = `/institution/students/${acting.id}`;
  return {
    acting: true,
    can: always,
    path: (p) => p.replace(/^\/(internship|softskill)\/me(?=\/|$)/, `${base}/$1`).replace(/^\/me\//, `${base}/`),
    say: (_, other) => other,
  };
}

/** The student's documents or profile page; when acting, the window with that student's education and documents. */
export function DocumentsLink({ href = "/account/documents", className = "font-medium text-nexus-700 hover:underline dark:text-nexus-300", children }) {
  const acting = useContext(ActingContext);
  if (!acting)
    return (
      <Link href={href} className={className}>
        {children}
      </Link>
    );
  return (
    <button type="button" onClick={acting.onDocuments} className={className}>
      Education &amp; documents
    </button>
  );
}
