# Test fixtures: raw HTTP responses

Each `.html` file is the **byte-for-byte body** of one HTTP response, captured once with
`curl -s -A "$CRAWLER_USER_AGENT" -o <file> <url>` (no browser, no JavaScript), at least 3 s apart. Tests read these files;
they never call a live site. The "static check" (`RawResponseTests`) proves that every value the extractors read is in
these raw responses, which is the evidence that Site A and Site C are static.

Files marked *synthetic* are copies of a capture with one deliberate edit, for change-detection tests.

| File | Source URL | Captured |
|---|---|---|
| `jenkins-io/book-jenkinsfile.html` | https://www.jenkins.io/doc/book/pipeline/jenkinsfile/ (code blocks, admonitions, code callouts) | 2026-11-29 |
| `jenkins-io/book-syntax.html` | https://www.jenkins.io/doc/book/pipeline/syntax/ (data tables and option lists) | 2026-11-29 |
| `jenkins-io/steps-workflow-basic-steps.html` | https://www.jenkins.io/doc/pipeline/steps/workflow-basic-steps/ (steps reference: no `h1`) | 2026-11-29 |
| `jenkins-io/blog-post.html` | https://www.jenkins.io/blog/2026/11/27/plugin_month_november/ | 2026-11-29 |
| `jenkins-io/blog-index.html` | https://www.jenkins.io/blog/ (a listing: no document) | 2026-11-29 |
| `jenkins-community/listing-latest.html` | https://community.jenkins.io/latest (a listing: no document) | 2026-11-29 |
| `jenkins-community/topic-replies.html` | https://community.jenkins.io/t/upgrade-jenkins-from-v2-426-3-to-newer-version-plugins-update/37561 (4 posts, tag `question`) | 2026-11-29 |
| `jenkins-community/topic-accepted.html` | https://community.jenkins.io/t/new-maven-version-3-10-2-not-showing-up-for-maven-tooling/37742 (post #2 is the accepted answer) | 2026-11-29 |
| `jenkins-community/topic-accepted-likes-changed.html` | *synthetic:* `topic-accepted.html` with post #3's upvotes 1 → 7 (microdata and JSON-LD) | 2026-11-29 |
| `jenkins-community/topic-accepted-reply-added.html` | *synthetic:* `topic-accepted.html` with a fifth post inserted before the related-topics list | 2026-11-29 |
| `gtaboom/vehicle-adder.html` | https://www.gtaboom.com/vehicles/adder-80bd | 2026-11-29 |
| `gtaboom/vehicle-akula.html` | https://www.gtaboom.com/vehicles/akula-6fa1 (a helicopter: manufacturer "-", other spec rows) | 2026-11-29 |
| `gtaboom/database-page-1.html` | https://www.gtaboom.com/gta-v-vehicles-database-1fbe | 2026-11-29 |
| `gta5mods/listing-page-1.html` | https://www.gta5-mods.com/vehicles | 2026-11-29 |
| `gta5mods/mod-oracle.html` | https://www.gta5-mods.com/vehicles/ubermacht-oracle-ii-xs-add-on-animated-legacy | 2026-11-29 |
| `gta5mods/mod-stanier-remake.html` | https://www.gta5-mods.com/vehicles/vapid-stanier-remake (no "Add-On" tag) | 2026-11-29 |
| `gta5mods/mod-oracle-counts-changed.html` | *synthetic:* `mod-oracle.html` with only the downloads (969 → 1,250) and likes (22 → 30) edited | 2026-11-29 |
| `gta5mods/mod-oracle-description-changed.html` | *synthetic:* `mod-oracle.html` with one description sentence edited (both copies: desktop and mobile) | 2026-11-29 |

GTA BOOM's own content is licensed CC BY-NC-SA 4.0 (© GTA BOOM); GTA5-Mods descriptions are their authors' text. The
fixtures are kept for testing only and are never republished.
