import { LogOut } from "lucide-react";
import { logout } from "@/app/session-actions";
import { Button } from "@/components/ui/button";
import type { NavItem } from "@/lib/auth/routes";
import type { SessionData } from "@/lib/auth/session-data";
import { MobileNav } from "./mobile-nav";
import { RoleBadge } from "./role-badge";
import { ThemeToggle } from "./theme-toggle";

/** Who is signed in, with which role, the theme menu and sign-out. */
export function Topbar({ session, items }: { readonly session: SessionData; readonly items: readonly NavItem[] }) {
  return (
    <header className="sticky top-0 z-10 flex h-12 items-center gap-2 border-b bg-card/95 px-3 backdrop-blur supports-[backdrop-filter]:bg-card/80 md:px-6">
      <MobileNav items={items} />
      <span className="condensed hidden font-semibold whitespace-nowrap min-[420px]:inline md:hidden">Scraper console</span>
      <div className="ml-auto flex items-center gap-1.5">
        <span className="flex items-center gap-2 pr-1 text-sm">
          <span className="hidden text-muted-foreground sm:inline">{session.username}</span>
          <RoleBadge role={session.role} />
        </span>
        <ThemeToggle />
        <form action={logout}>
          <Button type="submit" variant="ghost" size="sm" aria-label="Sign out" className="max-sm:size-11 max-sm:px-0">
            <LogOut aria-hidden /> <span className="hidden sm:inline">Sign out</span>
          </Button>
        </form>
      </div>
    </header>
  );
}
