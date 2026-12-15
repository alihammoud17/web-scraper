# 4:30 Refusal 2 of 2: an off-topic question is refused by the distance gate, before any paid call.
Source scripts/video/tapes/setup.tape
# caption: Off-topic: the distance gate refuses before any paid call
Type `psql_ -tAc "select count(*) as chat_calls from model_calls where kind = 'Chat';"`
Enter
Sleep 3
Type `ask "What is a good recipe for banana bread?"`
Enter
Hide
Wait+Screen@90s /HTTP\//
Show
# caption: Its closest chunk is farther than the 0.33 gate: refused
Sleep 5.5
Type `psql_ -tAc "select count(*) as chat_calls from model_calls where kind = 'Chat';"`
Enter
Sleep 2
# caption: The cost ledger shows no new chat call
Sleep 4.5
