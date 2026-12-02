import type { NavItem } from "@/lib/auth/routes";
import { Brand } from "./brand";
import { NavLinks } from "./nav-links";

/** The console's frame: Jenkins's butler navy, fixed on wide screens (a sheet on narrow ones, see MobileNav). */
export function Sidebar({ items }: { readonly items: readonly NavItem[] }) {
  return (
    <aside className="sticky top-0 hidden h-dvh w-54 shrink-0 flex-col gap-6 bg-chrome px-2 py-3 md:flex">
      <Brand />
      <nav aria-label="Sections">
        <NavLinks items={items} />
      </nav>
    </aside>
  );
}
