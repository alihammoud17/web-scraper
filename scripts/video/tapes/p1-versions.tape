# 6:00 Version history: the forum topics with a new version, then the versioning demo on the test site.
Source scripts/video/tapes/setup.tape
# caption: Forum topics that now have more than one version
Type@20ms `psql_ -c "select p.url, count(*) as versions from documents d join pages p on p.id = d.page_id join document_versions v on v.document_id = d.id where p.site_id = 'jenkins-community' group by p.url having count(*) > 1;"`
Enter
Sleep 6s
Type "clear && scripts/demo-versioning.sh"
Enter
# caption: On the test site: a page is crawled, edited, crawled again…
Sleep 5s
Hide
Wait+Screen@300s /RESULT: (PASS|FAIL)/
Show
# caption: SKIPPED: the crawls. A 304 adds no version
Sleep 5s
# caption: A 410 marks the page removed. Nothing is deleted
Sleep 5s
# caption: The page comes back as version 3 · PASS
Sleep 4.5s
