"use client";

import { useActionState } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import type { LoginState } from "./actions";

interface LoginFormProps {
  readonly action: (previous: LoginState, form: FormData) => Promise<LoginState>;
  readonly next: string;
  readonly expired: boolean;
}

export function LoginForm({ action, next, expired }: LoginFormProps) {
  const [state, formAction, pending] = useActionState(action, {});
  const usernameError = state.fieldErrors?.username;
  const passwordError = state.fieldErrors?.password;

  return (
    <form action={formAction} className="grid gap-4" noValidate>
      {expired && !state.error && (
        <p role="status" className="rounded-sm border border-status-running/40 bg-status-running/10 px-3 py-2 text-sm">
          Your session expired. Sign in again.
        </p>
      )}
      {state.error && (
        <p role="alert" className="rounded-sm border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm">
          {state.error}
        </p>
      )}
      <input type="hidden" name="next" value={next} />
      <div className="grid gap-1.5">
        <Label htmlFor="username">Username</Label>
        <Input
          id="username"
          name="username"
          autoComplete="username"
          autoCapitalize="none"
          spellCheck={false}
          required
          defaultValue={state.username ?? ""}
          {...(usernameError ? { "aria-invalid": true, "aria-describedby": "username-error" } : {})}
        />
        {usernameError && <p id="username-error" className="text-sm text-destructive">{usernameError}</p>}
      </div>
      <div className="grid gap-1.5">
        <Label htmlFor="password">Password</Label>
        <Input
          id="password"
          name="password"
          type="password"
          autoComplete="current-password"
          required
          {...(passwordError ? { "aria-invalid": true, "aria-describedby": "password-error" } : {})}
        />
        {passwordError && <p id="password-error" className="text-sm text-destructive">{passwordError}</p>}
      </div>
      <Button type="submit" disabled={pending} aria-busy={pending} className="mt-1">
        {pending ? "Signing in…" : "Sign in"}
      </Button>
    </form>
  );
}
