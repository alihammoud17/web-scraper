# 8:45 Responsible AI: the rate limit (phase-2.json waits a minute before, so the window is empty).
Source scripts/video/tapes/setup.tape
# caption: Limits: 5 questions a minute, 500 characters, a daily cost cap
Type `for i in 1 2 3 4 5 6; do echo "-- $i"; ask "What is a good recipe for banana bread?" | grep -E "^STATUS|^HTTP"; done`
Enter
Hide
Wait+Screen@120s /-- 6/
Wait+Screen@60s /HTTP\/1\.1 429/
Show
# caption: The sixth question within a minute gets 429…
Sleep 5
Type "grep -i retry-after /tmp/ask-headers"
Enter
# caption: …with Retry-After: when to ask again
Sleep 4.5
