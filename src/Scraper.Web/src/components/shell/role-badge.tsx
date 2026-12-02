import type { Role } from "@/lib/auth/session-data";
import { cn } from "@/lib/utils";

/** Admin is the role that can change things, so it gets the accent; viewer stays neutral. */
export function RoleBadge({ role }: { readonly role: Role }) {
  return (
    <span
      className={cn(
        "condensed inline-flex items-center rounded-sm border px-1.5 py-px text-xs font-medium",
        role === "admin" ? "border-primary/40 bg-primary/10 text-primary" : "border-border bg-muted text-muted-foreground",
      )}
    >
      {role === "admin" ? "Admin" : "Viewer"}
    </span>
  );
}
