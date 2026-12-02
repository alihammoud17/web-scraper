import type { Metadata } from "next";
import { Brand } from "@/components/shell/brand";
import { safeNext } from "@/lib/auth/routes";
import { login } from "./actions";
import { LoginForm } from "./login-form";

export const metadata: Metadata = { title: "Sign in" };

/** The console's only public page: the navy frame of the console, and the form. */
export default async function LoginPage({ searchParams }: PageProps<"/login">) {
  const params = await searchParams;
  const one = (value: string | string[] | undefined) => (Array.isArray(value) ? value[0] : value);
  return (
    <div className="grid min-h-dvh md:grid-cols-[minmax(18rem,26rem)_1fr]">
      <aside className="flex flex-col justify-between gap-4 bg-chrome px-6 py-5 text-chrome-foreground md:gap-8 md:px-8 md:py-10">
        <Brand />
        <div className="grid max-w-[34ch] gap-3">
          <p className="text-lg leading-snug">
            Crawls of jenkins.io, Artifact Hub and the Jenkins community forum: their progress, the documents they
            stored, and search across all three.
          </p>
          <p className="text-sm text-chrome-muted">Admins start and stop crawls. Viewers follow them and read.</p>
        </div>
      </aside>
      <main className="flex items-center px-6 py-10 md:px-16">
        <div className="grid w-full max-w-sm gap-6">
          <div className="grid gap-1">
            <h1 className="text-2xl font-semibold tracking-tight">Sign in</h1>
            <p className="text-muted-foreground">Use the admin or viewer account set up for this installation.</p>
          </div>
          <LoginForm action={login} next={safeNext(one(params.next))} expired={one(params.expired) === "1"} />
        </div>
      </main>
    </div>
  );
}
