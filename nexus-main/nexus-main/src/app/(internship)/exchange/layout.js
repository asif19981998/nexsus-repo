import { InternshipShell } from "@/components/layout/InternshipShell";

/** National and Diaspora Exchange Program: the same portal frame; what shows follows the user's permissions. */
export default function ExchangeLayout({ children }) {
  return <InternshipShell>{children}</InternshipShell>;
}
