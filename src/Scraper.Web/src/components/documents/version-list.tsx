import { Ago } from "@/components/common/ago";
import { Button } from "@/components/ui/button";
import type { DocumentVersionSummary } from "@/lib/api/types";
import { nativeControl } from "@/lib/native-control";

/** One version per distinct content hash, newest first; pick two to compare. */
export function VersionList({ documentId, versions, now }: {
  readonly documentId: string;
  readonly versions: readonly DocumentVersionSummary[];
  readonly now: string;
}) {
  const current = versions.find((v) => v.isCurrent) ?? versions[0];
  const previous = versions.find((v) => current && v.versionNumber < current.versionNumber);
  return (
    <div className="grid gap-3">
      <ol className="grid gap-1 text-sm">
        {versions.map((v) => (
          <li key={v.id} className="flex items-baseline justify-between gap-3">
            <span>
              <span className="font-medium">Version {v.versionNumber}</span>
              {v.isCurrent && <span className="ml-1.5 text-xs text-muted-foreground">(current)</span>}
            </span>
            <span className="text-muted-foreground"><Ago iso={v.capturedAt} now={now} /></span>
          </li>
        ))}
      </ol>
      {versions.length > 1 && current && previous && (
        <form action={`/documents/${documentId}/compare`} className="grid gap-2 rounded-md border p-3 text-sm">
          <p className="font-medium">Compare two versions</p>
          <div className="flex flex-wrap items-end gap-2">
            {(["from", "to"] as const).map((name) => (
              <label key={name} className="grid gap-1">
                <span className="text-muted-foreground">{name === "from" ? "Older" : "Newer"}</span>
                <select name={name} defaultValue={(name === "from" ? previous : current).versionNumber} className={`h-8 ${nativeControl}`}>
                  {versions.map((v) => <option key={v.id} value={v.versionNumber}>Version {v.versionNumber}</option>)}
                </select>
              </label>
            ))}
            <Button type="submit" variant="outline" size="sm" className="h-8">Compare</Button>
          </div>
        </form>
      )}
    </div>
  );
}
