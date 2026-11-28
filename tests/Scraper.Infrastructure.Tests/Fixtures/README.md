# Test fixtures: raw HTTP responses

Each `.html` file is the **byte-for-byte body** of one HTTP response, captured once with
`curl -s -A "$CRAWLER_USER_AGENT" -o <file> <url>` (no browser, no JavaScript), at least 3 s apart. Tests read these files;
they never call a live site. The "static check" (`RawResponseTests`) proves that every value the extractors read is in
these raw responses, which is the evidence that Site A and Site C are static.

Files marked *synthetic* are copies of a capture with one deliberate edit, for change-detection tests.

| File | Source URL | Captured |
|---|---|---|
| `gtaboom/vehicle-adder.html` | https://www.gtaboom.com/vehicles/adder-80bd | 2026-11-29 |
| `gtaboom/vehicle-akula.html` | https://www.gtaboom.com/vehicles/akula-6fa1 (a helicopter: manufacturer "-", other spec rows) | 2026-11-29 |
| `gtaboom/database-page-1.html` | https://www.gtaboom.com/gta-v-vehicles-database-1fbe | 2026-11-29 |

GTA BOOM's own content is licensed CC BY-NC-SA 4.0 (© GTA BOOM); the fixtures are kept for testing only.
