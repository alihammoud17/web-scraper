# 3:45 Failure 2 of 4: a page that hangs (attempt timeout shortened to 2 s for the demo).
Source scripts/video/tapes/setup.tape
# caption: The attempt timeout is shortened to 2 s for the demo
Type "scripts/demo-timeout.sh"
Enter
Sleep 4s
Hide
Wait+Screen@300s /2\. \/hang/
Show
# caption: A page that hangs twice, then answers: retried inside one attempt
Sleep 6s
Hide
Wait+Screen@300s /RESULT: (PASS|FAIL)/
Show
# caption: SKIPPED: the retries through the delay queue
Sleep 4s
# caption: A page that always hangs goes to the dead-letter queue · PASS
Sleep 6s
