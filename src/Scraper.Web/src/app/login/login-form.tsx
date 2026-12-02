"use client";

import { useActionState } from "react";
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
        <p role="status" className="rounded border border-amber-500/40 bg-amber-500/10 px-3 py-2 text-sm">
          Your session expired. Sign in again.
        </p>
      )}
      {state.error && (
        <p role="alert" className="rounded border border-red-500/40 bg-red-500/10 px-3 py-2 text-sm">
          {state.error}
        </p>
      )}
      <input type="hidden" name="next" value={next} />
      <div className="grid gap-1">
        <label htmlFor="username" className="text-sm font-medium">Username</label>
        <input
          id="username"
          name="username"
          autoComplete="username"
          required
          defaultValue={state.username ?? ""}
          aria-invalid={usernameError ? true : undefined}
          aria-describedby={usernameError ? "username-error" : undefined}
          className="rounded border px-3 py-2"
        />
        {usernameError && <p id="username-error" className="text-sm text-red-600">{usernameError}</p>}
      </div>
      <div className="grid gap-1">
        <label htmlFor="password" className="text-sm font-medium">Password</label>
        <input
          id="password"
          name="password"
          type="password"
          autoComplete="current-password"
          required
          aria-invalid={passwordError ? true : undefined}
          aria-describedby={passwordError ? "password-error" : undefined}
          className="rounded border px-3 py-2"
        />
        {passwordError && <p id="password-error" className="text-sm text-red-600">{passwordError}</p>}
      </div>
      <button type="submit" disabled={pending} aria-busy={pending} className="rounded border px-3 py-2 font-medium disabled:opacity-60">
        {pending ? "Signing in…" : "Sign in"}
      </button>
    </form>
  );
}
