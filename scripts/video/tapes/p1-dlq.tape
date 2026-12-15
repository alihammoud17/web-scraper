# 5:15 Failure 4 of 4: a page that always fails (retry tiers shortened to 2, 4 and 8 s for the demo).
Source scripts/video/tapes/setup.tape
# caption: A page that always answers 500
Type "scripts/demo-dlq.sh"
Enter
Sleep 4s
Hide
Wait+Screen@300s /Fix the page/
Show
# caption: SKIPPED: the retries. They wait in delay queues: 2, 4, then 8 seconds
Sleep 6s
# caption: After 4 attempts the task lands in the dead-letter queue, crawl.dead
Sleep 5.5s
Hide
Wait+Screen@300s /RESULT: (PASS|FAIL)/
Show
# caption: Once the page is fixed, an admin retries it: POST /dlq/{id}/retry
Sleep 5.5s
# caption: The task succeeds and the crawl completes · PASS
Sleep 5s
