"use client";

import { useState, useTransition } from "react";
import { toast } from "sonner";
import type { ActionResult } from "@/app/(console)/actions";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";

/**
 * A button that asks before doing something an admin can't undo from here (stop a crawl, requeue a dead letter), runs
 * the Server Action, reports the result as a toast, and lets the caller refresh its data.
 */
export function ConfirmAction({ label, title, description, confirmLabel, run, onDone, variant = "outline" }: {
  readonly label: string;
  readonly title: string;
  readonly description: string;
  readonly confirmLabel: string;
  readonly run: () => Promise<ActionResult>;
  readonly onDone?: (result: ActionResult) => void;
  readonly variant?: "outline" | "destructive";
}) {
  const [open, setOpen] = useState(false);
  const [pending, startTransition] = useTransition();
  const confirm = () =>
    startTransition(async () => {
      const result = await run();
      setOpen(false);
      if (result.ok) toast.success(result.message);
      else toast.error(result.message);
      onDone?.(result);
    });
  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button variant="outline" size="sm" className="h-7 px-2.5">{label}</Button>
      </DialogTrigger>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{description}</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <DialogClose asChild>
            <Button variant="ghost" disabled={pending}>Keep it</Button>
          </DialogClose>
          <Button variant={variant === "destructive" ? "destructive" : "default"} onClick={confirm} disabled={pending} aria-busy={pending}>
            {pending ? "Working…" : confirmLabel}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
