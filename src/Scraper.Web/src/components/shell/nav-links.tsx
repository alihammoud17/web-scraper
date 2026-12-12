"use client";

import { FileText, Inbox, LayoutDashboard, MessageSquareText, Search, Workflow, type LucideIcon } from "lucide-react";
import Link from "next/link";
import { usePathname } from "next/navigation";
import type { NavItem } from "@/lib/auth/routes";
import { cn } from "@/lib/utils";

const ICONS: Record<NavItem["href"], LucideIcon> = {
  "/": LayoutDashboard,
  "/search": Search,
  "/ask": MessageSquareText,
  "/documents": FileText,
  "/crawls": Workflow,
  "/dlq": Inbox,
};

const isActive = (href: string, path: string) => (href === "/" ? path === "/" : path === href || path.startsWith(`${href}/`));

/** The console's sections; admin pages sit in their own group, shown only to admins. */
export function NavLinks({ items, onNavigate }: { readonly items: readonly NavItem[]; readonly onNavigate?: () => void }) {
  const path = usePathname();
  const groups = [
    { label: undefined, items: items.filter((i) => !i.adminOnly) },
    { label: "Admin", items: items.filter((i) => i.adminOnly) },
  ].filter((g) => g.items.length > 0);

  return (
    <div className="grid gap-5">
      {groups.map((group) => (
        <div key={group.label ?? "main"} className="grid gap-0.5">
          {group.label && <p className="condensed px-3 pb-1 text-xs font-medium text-chrome-muted">{group.label}</p>}
          <ul className="grid gap-0.5">
            {group.items.map((item) => {
              const Icon = ICONS[item.href];
              const active = isActive(item.href, path);
              return (
                <li key={item.href}>
                  <Link
                    href={item.href}
                    {...(onNavigate ? { onClick: onNavigate } : {})}
                    {...(active ? { "aria-current": "page" as const } : {})}
                    className={cn(
                      "condensed flex min-h-11 items-center gap-2.5 rounded-sm px-3 py-1.5 text-base md:min-h-0 text-chrome-foreground/85 hover:bg-chrome-active/60 hover:text-chrome-foreground",
                      "focus-visible:outline-chrome-foreground",
                      active && "bg-chrome-active font-semibold text-chrome-foreground",
                    )}
                  >
                    <Icon className="size-4 shrink-0" aria-hidden />
                    {item.label}
                  </Link>
                </li>
              );
            })}
          </ul>
        </div>
      ))}
    </div>
  );
}
