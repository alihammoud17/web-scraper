import type { Metadata } from "next";
import { safeNext } from "@/lib/auth/routes";
import { login } from "./actions";
import { LoginForm } from "./login-form";

export const metadata: Metadata = { title: "Sign in · Scraper console" };

/** The console's only public page. Styling arrives with the design system (P11 step 6). */
export default async function LoginPage({ searchParams }: PageProps<"/login">) {
  const params = await searchParams;
  const one = (value: string | string[] | undefined) => (Array.isArray(value) ? value[0] : value);
  return (
    <main className="mx-auto grid min-h-dvh max-w-sm content-center gap-6 p-6">
      <h1 className="text-2xl font-semibold">Sign in to the scraper console</h1>
      <LoginForm action={login} next={safeNext(one(params.next))} expired={one(params.expired) === "1"} />
    </main>
  );
}
