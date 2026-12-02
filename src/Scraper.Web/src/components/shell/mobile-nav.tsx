"use client";

import { Menu } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Sheet, SheetContent, SheetDescription, SheetTitle, SheetTrigger } from "@/components/ui/sheet";
import type { NavItem } from "@/lib/auth/routes";
import { Brand } from "./brand";
import { NavLinks } from "./nav-links";

/** Below 768 px the sidebar becomes a sheet opened from the top bar; choosing a section closes it. */
export function MobileNav({ items }: { readonly items: readonly NavItem[] }) {
  const [open, setOpen] = useState(false);
  return (
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>
        <Button variant="ghost" size="icon" className="size-11 md:hidden" aria-label="Open navigation">
          <Menu aria-hidden />
        </Button>
      </SheetTrigger>
      <SheetContent side="left" className="w-64 border-none bg-chrome p-3 text-chrome-foreground">
        <SheetTitle className="sr-only">Navigation</SheetTitle>
        <SheetDescription className="sr-only">The console&apos;s sections</SheetDescription>
        <div className="grid gap-6 pt-1">
          <Brand />
          <nav aria-label="Sections">
            <NavLinks items={items} onNavigate={() => setOpen(false)} />
          </nav>
        </div>
      </SheetContent>
    </Sheet>
  );
}
