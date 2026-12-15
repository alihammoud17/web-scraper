# 9:00 Autoscaling (bonus): recorded with the p1-autoscale-panel browser shot, played after it.
Source scripts/video/tapes/setup.tape
# caption: The autoscaler's demo: a 585-page crawl, with short delays
Type "scripts/demo-autoscale.sh"
Enter
Sleep 4s
Hide
Wait+Screen@900s /RESULT: (PASS|FAIL)/
Show
# caption: SKIPPED: the crawls. Every scaling step is a docker compose --scale
Sleep 5s
# caption: Removing a worker sends SIGTERM: it finishes and acks its task · PASS
Sleep 6s
