# 3:00 Failure 1 of 4: a worker killed in the middle of a task.
Source scripts/video/tapes/setup.tape
# caption: 13 test-site pages that take 2 s each, 3 workers; one is killed mid-task
Type "scripts/demo-worker-kill.sh"
Enter
Sleep 5s
Hide
Wait+Screen@300s /Part 2/
Show
# caption: SKIPPED: the wait for the crawl
Sleep 3s
# caption: A message is acked only after its database transaction commits
Sleep 5s
# caption: So the killed worker's task went back to the queue: redelivered=True
Sleep 5.5s
# caption: Another worker redid it. Writes are upserts on natural keys, so a redo is harmless
Sleep 6s
# caption: 13 of 13 pages, one fetch each, 0 duplicates
Sleep 4.5s
Hide
Wait+Screen@300s /RESULT: (PASS|FAIL)/
Show
# caption: Part 2: a worker stopped with SIGTERM finishes and acks its task first · PASS
Sleep 6s
