# 0:30 One-command start, in a fresh clone (~/ws-video). phase-1.json stops the main stack before (ports) and removes
# this clone's own project (-p ws-video, its volumes only) after, then starts the main stack again.
Source scripts/video/tapes/setup.tape
# caption: A fresh clone of the public repository
Type "cd ~ && git clone -q https://github.com/alihammoud17/web-scraper ws-video && cd ws-video"
Enter
Hide
Wait@120s /ws-video|\$ $/
Show
Sleep 1s
# caption: .env.example copied to .env, filled in off camera (passwords, keys)
Type "cp .env.example .env"
Enter
Sleep 3s
Hide
Type "cp ~/web-scraper/.env .env && clear"
Enter
Sleep 1s
Show
# caption: One command: docker compose up
Type "docker compose up --build -d"
Enter
Sleep 4s
# caption: It starts PostgreSQL, Redis, RabbitMQ and the migrator…
Sleep 4s
# caption: …then the API, the workers, the web UI and a local test site
Sleep 4s
Hide
Wait@2400s /\$ $/
Type "until [ $(docker compose ps -q worker | wc -l) -ge 2 ] && curl -sf localhost:8080/health >/dev/null; do sleep 2; done; clear"
Enter
Wait@600s /\$ $/
Show
# caption: SKIPPED: the wait for the images and the first start
Sleep 3s
Type "docker compose ps -a --format 'table {{.Service}}\t{{.Status}}'"
Enter
# caption: The migrator exited 0: migrations applied, users seeded
Sleep 5s
# caption: The autoscaler has brought the workers to two
Sleep 4.5s
Type "curl -s localhost:8080/health | python3 -m json.tool"
Enter
# caption: /health is the only anonymous endpoint
Sleep 4s
# caption: It reports each dependency, the active workers and the queue length
Sleep 5s
# caption: Now back to the main stack, which holds the crawled data
Sleep 4s
