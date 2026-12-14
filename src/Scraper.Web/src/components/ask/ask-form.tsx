"use client";

import { startTransition, useActionState, type FormEvent } from "react";
import type { AskResult } from "@/app/(console)/actions";
import { Button } from "@/components/ui/button";
import type { AskResponse, SiteSummary } from "@/lib/api/types";
import { nativeControl } from "@/lib/native-control";
import { TONE_BG } from "@/lib/status";
import { cn } from "@/lib/utils";
import { AnswerText } from "./answer-text";
import { Sources } from "./sources";

interface AskFormProps {
  readonly sites: readonly SiteSummary[];
  readonly action: (previous: AskResult | null, form: FormData) => Promise<AskResult>;
}

/** A question about Jenkins or CI/CD, optionally limited to one site, and the cited answer below it. */
export function AskForm({ sites, action }: AskFormProps) {
  const [result, formAction, pending] = useActionState(action, null);
  // React resets a form after its action runs; submitting this way keeps the question and the site for a follow-up.
  // Without JavaScript the action attribute still posts the form.
  const submit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const data = new FormData(e.currentTarget);
    startTransition(() => formAction(data));
  };
  const questionError = result && !result.ok ? result.fieldErrors?.question : undefined;
  const siteName = (id: string) => sites.find((s) => s.id === id)?.name ?? id;

  return (
    <div className="grid gap-6">
      <form action={formAction} onSubmit={submit} aria-label="Ask a question" data-guide="ask-form" className="grid max-w-3xl gap-3">
        <label className="grid gap-1.5 text-sm">
          <span className="font-medium">Question</span>
          <textarea
            name="question"
            rows={3}
            placeholder="How do I bind credentials in a declarative pipeline…"
            autoComplete="off"
            className={cn("min-h-20 resize-y py-2 text-base md:text-sm", nativeControl)}
            {...(questionError ? { "aria-invalid": true, "aria-describedby": "question-error" } : {})}
          />
        </label>
        {questionError && <p id="question-error" className="text-sm text-destructive">{questionError}</p>}
        <div className="flex flex-wrap items-end gap-3">
          <label className="grid w-full gap-1.5 text-sm sm:w-64">
            <span className="font-medium">Site</span>
            <select name="site" defaultValue="" className={`h-9 w-full min-w-0 ${nativeControl}`}>
              <option value="">All sites</option>
              {sites.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
            </select>
          </label>
          <Button type="submit" disabled={pending} aria-busy={pending}>{pending ? "Asking…" : "Ask"}</Button>
        </div>
        <p className="text-sm text-muted-foreground">Answers are AI-generated and may be wrong: check the cited sources.</p>
      </form>

      <div aria-live="polite" className="grid gap-6">
        {pending && <p role="status" className="text-sm text-muted-foreground">Finding sources and writing the answer…</p>}
        {!pending && result && !result.ok && !questionError && (
          <p role="alert" className="max-w-[68ch] rounded-md border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm">{result.message}</p>
        )}
        {!pending && result?.ok && <Answer answer={result.answer} siteName={siteName} />}
      </div>
    </div>
  );
}

function Answer({ answer, siteName }: { readonly answer: AskResponse; readonly siteName: (id: string) => string }) {
  if (answer.status === "refused") {
    return (
      <section aria-label="Answer" className="grid max-w-[68ch] gap-2 rounded-md border bg-card px-4 py-4">
        <h2 className="text-lg font-semibold">Not covered by the sources</h2>
        <p>{answer.answer || "The sources don’t cover this question."}</p>
        <p className="text-sm text-muted-foreground">{answer.reason}</p>
        <p className="text-sm text-muted-foreground">Try other words, or ask across all sites.</p>
      </section>
    );
  }
  const grounded = answer.status === "grounded";
  return (
    <>
      <section aria-label="Answer" className="grid gap-3 rounded-md border bg-card px-4 py-4">
        <div className="grid gap-0.5">
          <p className="condensed inline-flex items-center gap-1.5 font-medium">
            <span aria-hidden className={cn("size-2 rounded-full", TONE_BG[grounded ? "succeeded" : "running"])} />
            {grounded ? "Grounded" : "Not verified"}
          </p>
          <p className="text-sm text-muted-foreground">{answer.reason}</p>
        </div>
        <AnswerText answer={answer.answer} citations={answer.citations} />
        {answer.model && <p className="border-t pt-2 text-xs text-muted-foreground">Written by {answer.model} from the sources below.</p>}
      </section>
      {answer.citations.length > 0 && <Sources citations={answer.citations} siteName={siteName} />}
    </>
  );
}
