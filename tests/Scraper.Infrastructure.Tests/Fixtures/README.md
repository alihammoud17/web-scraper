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

### Artifact Hub (`artifacthub/`): rendered pages, not raw responses

Artifact Hub is a JavaScript app: its raw HTTP response is an empty shell. Its fixtures are therefore the **rendered DOM**,
captured on 2026-11-30 with the worker's own `PlaywrightFetcher` (headless Chromium, our User-Agent, images/fonts/media
blocked, `DOMContentLoaded` then the seeded render-ready selector, one navigation every 5 s) from a throwaway console that
isn't committed. Its static check (`Every_extracted_value_is_in_the_rendered_page`) proves the extractor reads only what
the browser rendered, and `The_empty_app_shell_without_rendering_fails` that plain HTTP isn't enough.

| File | Source URL | Captured |
|---|---|---|
| `artifacthub/search-page-1.html` | https://artifacthub.io/packages/search?kind=7&kind=11&kind=18&sort=relevance&page=1 (20 package cards: no document) | 2026-11-30 |
| `artifacthub/task-buildah.html` | https://artifacthub.io/packages/tekton-task/redhat-tekton-tasks/buildah (3 README tables, incl. parameters) | 2026-11-30 |
| `artifacthub/task-git-clone.html` | https://artifacthub.io/packages/tekton-task/tekton-catalog-tasks/git-clone (parameters as a list, in-page link buttons) | 2026-11-30 |
| `artifacthub/pipeline-windows-efi-installer.html` | https://artifacthub.io/packages/tekton-pipeline/redhat-pipelines/windows-efi-installer | 2026-11-30 |
| `artifacthub/argo-buildkit.html` | https://artifacthub.io/packages/argo-template/sample-templates-catalog/buildkit (has a licence: Apache-2.0) | 2026-11-30 |
| `artifacthub/task-no-readme.html` | https://artifacthub.io/packages/tekton-task/tekton-catalog-tasks/gogit ("does not provide a README file"; captured after the live run, with the fixed ready selector) | 2026-11-30 |
| `artifacthub/not-found.html` | https://artifacthub.io/packages/tekton-task/no-such-repo/no-such-package-p9 (the app's not-found view) | 2026-11-30 |
| `artifacthub/task-buildah-stars-changed.html` | *synthetic:* `task-buildah.html` with the star count 1 → 42 | 2026-11-30 |
| `artifacthub/task-buildah-readme-changed.html` | *synthetic:* `task-buildah.html` with one README sentence reworded | 2026-11-30 |

jenkins.io content is licensed CC BY-SA 4.0 (© Jenkins project); forum posts are their authors' (CC BY 3.0 under the
Linux Foundation Terms of Use); Artifact Hub package READMEs belong to their publishers. The fixtures are kept for
testing only and are never republished.
