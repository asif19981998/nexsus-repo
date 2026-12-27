import { Select } from "@/components/ui";
import { DUTIES } from "@/lib/internshipPermissions";

/** Chooses what an Admin account does, and says what the chosen duty covers. `hint` shows until one is chosen. */
export function DutySelect({ value, onChange, hint }) {
  return (
    <Select
      label="Duty"
      value={value}
      onChange={onChange}
      options={DUTIES.map((d) => ({ value: d.value, label: d.label }))}
      placeholder="Choose what they do"
      hint={DUTIES.find((d) => d.value === value)?.hint || hint}
      required
    />
  );
}
