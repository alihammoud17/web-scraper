# 4:30 Failure 3 of 4: the site answers 429 Too Many Requests.
Source scripts/video/tapes/setup.tape
# caption: The test site answers 429 twice, with Retry-After: 3
Type "scripts/demo-429.sh"
Enter
Sleep 4s
Hide
Wait+Screen@180s /RESULT: (PASS|FAIL)/
Show
# caption: The worker honours Retry-After: requests at 0.0, 3.0 and 6.0 s
Sleep 5s
# caption: Every retry still takes a rate-limit token · PASS
Sleep 5s
