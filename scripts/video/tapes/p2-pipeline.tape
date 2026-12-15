# 0:30 The pipeline: chunks, the cost ledger, hybrid search (after the report's two diagrams).
Source scripts/video/tapes/setup.tape
# caption: Each new version is cut into chunks, by two chunkers
Type `psql_ -c "select chunker, count(*) from current_chunks group by 1;"`
Enter
Sleep 4.5
# caption: That happens in the crawl's own transaction
Sleep 4
Type `psql_ -c "select kind, model, count(*), round(sum(cost_usd), 4) as usd from model_calls group by 1, 2 order by 1, 2;"`
Enter
# caption: An index job then embeds the chunks on Ollama, cached by hash
Sleep 5.5
# caption: Every model call is one row in the cost ledger, model_calls
Sleep 5
Type `curl -s "localhost:8080/search/hybrid?q=withCredentials%20in%20a%20pipeline&site=jenkins-io&top=3" -H "Authorization: Bearer $V" | python3 -m json.tool | head -22`
Enter
Hide
Wait@60s /^\$ ?$/
Show
# caption: The API never calls a model: a worker embeds the query by request-reply
Sleep 5.5
# caption: Hybrid search fuses a keyword ranking and a vector ranking
Sleep 5.5
