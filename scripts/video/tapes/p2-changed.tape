# 5:15 A changed page changes the answer (helpers: scripts/video/changed-page.sh).
Source scripts/video/tapes/setup.tape
Hide
Type "source scripts/video/changed-page.sh && clear"
Enter
Sleep 1s
Show
# caption: A fact is planted on a test page: 15 minutes. The page is crawled
Type "plant 15 && crawl Full && indexed 1"
Enter
Sleep 3s
Hide
Wait+Screen@300s /version 1 is current/
Show
# caption: SKIPPED: the crawl and indexing waits
Sleep 4
Type `ask "$q" testsite-versions`
Enter
Hide
Wait+Screen@90s /HTTP\//
Show
# caption: The answer: 15 minutes, citing the page
Sleep 6
# caption: The fact is edited to 45 minutes, and the page is crawled again
Type "clear && plant 45 && crawl Incremental && indexed 2"
Enter
Sleep 3.5s
Hide
Wait+Screen@300s /version 2 is current/
Show
# caption: A new version: its chunks are cut and embedded
Sleep 4.5
Type `ask "$q" testsite-versions`
Enter
Hide
Wait+Screen@90s /HTTP\//
Show
# caption: Only the current version's chunks are retrieved: 45 minutes
Sleep 6
# caption: The old version is kept, not deleted
Sleep 4
Hide
Type "forget && clear"
Enter
Sleep 2s
