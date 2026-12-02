import { NextResponse } from "next/server";
import { bffJson } from "@/lib/server/bff";
import { getCrawl, isUuid } from "@/lib/server/crawls";

/** Polled by /crawls/[id] while the crawl runs. The API refuses viewers anyway; the page itself is admin-only. */
export async function GET(_request: Request, { params }: RouteContext<"/bff/crawls/[id]">) {
  const { id } = await params;
  if (!isUuid(id)) {
    return NextResponse.json({ error: "Not a crawl id." }, { status: 404 });
  }
  return bffJson((session) => getCrawl(session, id));
}
