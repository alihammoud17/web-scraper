# Test fixtures: raw HTTP responses

Each `.html` file is the **byte-for-byte body** of one HTTP response, captured once with
`curl -s -A "$CRAWLER_USER_AGENT" -o <file> <url>` (no browser, no JavaScript), at least 3 s apart. Tests read these files;
they never call a live site. The "static check" (`Every_extracted_value_is_in_the_raw_response` in each extractor's tests) proves that every value the extractors read is in
these raw responses, which is the evidence that Site A (jenkins.io) and Site C (the forum) are static.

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

jenkins.io content is licensed CC BY-SA 4.0 (© Jenkins project); forum posts are their authors' (CC BY 3.0 under the
Linux Foundation Terms of Use). The fixtures are kept for testing only and are never republished.
