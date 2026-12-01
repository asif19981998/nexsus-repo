import { Fragment } from "react";
import { ClauseInfo } from "./ClauseInfo";

export { POLICIES } from "./policies";

// Pure text helpers with no "use client": server components (Badge, EmptyState) call renderClauses too.

// A clause reference as the API and older copy write it: "cl.7", "cl.11 ঞ", "cl.7 (খ, গ)", "cl.9–15".
const LETTER = "[\\u0980-\\u09FF]";
const LETTERS = `${LETTER}(?:\\s*,\\s*${LETTER})*`;
const ONE = `cl\\.\\s?\\d+(?:\\s?[–-]\\s?\\d+)?(?:\\s*\\(${LETTERS}\\)|\\s+${LETTERS}(?!${LETTER}))?`;
// Optionally wrapped in brackets, several joined by commas, or leading a sentence with a colon.
const PATTERN = `(\\s?\\(\\s*)?(${ONE}(?:\\s*,\\s*${ONE})*)(\\s*\\))?(:\\s*)?`;

/**
 * Splits text into plain strings and { clause } pieces. Brackets around a clause go with it; a lone bracket stays.
 */
export function splitClauses(text) {
  const parts = [];
  const re = new RegExp(PATTERN, "g");
  let last = 0;
  let m;
  while ((m = re.exec(text))) {
    const [all, open, clause, close, colon] = m;
    let before = text.slice(last, m.index);
    if (open && !close) before += open;
    else if (open && /^\s/.test(open)) before += " ";
    if (before) parts.push(before);
    parts.push({ clause: clause.trim() });
    if (close && !open) parts.push(close);
    if (colon) parts.push(" ");
    last = m.index + all.length;
  }
  if (last < text.length) parts.push(text.slice(last));
  return parts;
}

/** The text with its clause references taken out, for places that cannot hold an icon (a title attribute). */
export function stripClauses(text) {
  if (typeof text !== "string") return text;
  return splitClauses(text)
    .map((p) => (typeof p === "string" ? p : ""))
    .join("")
    .replace(/\s+([.,;:])/g, "$1")
    .replace(/\s{2,}/g, " ")
    .trim();
}

/**
 * Renders text with every clause reference ("… below 80% (cl.11 ঞ).") turned into a ClauseInfo icon.
 * Takes a string, an array of children, or any node; only the strings in it are touched.
 */
export function ClauseText({ children, scheme }) {
  return renderClauses(children, scheme);
}

export function renderClauses(node, scheme) {
  if (typeof node === "string") {
    if (!/cl\.\s?\d/.test(node)) return node;
    return splitClauses(node).map((p, i) =>
      typeof p === "string" ? <Fragment key={i}>{p}</Fragment> : <ClauseInfo key={i} clause={p.clause} scheme={scheme} />,
    );
  }
  if (Array.isArray(node)) return node.map((n, i) => <Fragment key={i}>{renderClauses(n, scheme)}</Fragment>);
  return node;
}
