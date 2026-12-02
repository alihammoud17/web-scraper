/** "pluginIds" → "Plugin ids": keys as plain words. */
export const fieldLabel = (key: string) => {
  const words = key.replace(/([a-z0-9])([A-Z])/g, "$1 $2").toLowerCase();
  return words.charAt(0).toUpperCase() + words.slice(1);
};

function value(v: unknown): string {
  if (v === null || v === undefined || v === "") return "–";
  if (Array.isArray(v)) return v.length === 0 ? "–" : v.map(value).join(", ");
  if (typeof v === "object") return JSON.stringify(v);
  return String(v);
}

/** The site-specific fields the extractor stored (section, plugin ids, repository, …); "site" is the shape's name. */
export function SiteFields({ fields }: { readonly fields: unknown }) {
  const entries = fields && typeof fields === "object" ? Object.entries(fields as Record<string, unknown>).filter(([k]) => k !== "site") : [];
  if (entries.length === 0) return <p className="text-sm text-muted-foreground">No site-specific fields.</p>;
  return (
    <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1.5 text-sm">
      {entries.map(([k, v]) => (
        <div key={k} className="contents">
          <dt className="condensed text-muted-foreground">{fieldLabel(k)}</dt>
          <dd className="min-w-0 break-words">{value(v)}</dd>
        </div>
      ))}
    </dl>
  );
}
