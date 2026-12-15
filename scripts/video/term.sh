# Sourced, hidden, at the start of every tape (and by hand before recording a terminal by hand): a plain prompt in the
# repository, the API tokens and the helpers the video commands use. Prints nothing secret; never `echo $T` on camera.
cd "$(dirname "${BASH_SOURCE[0]}")/../.." || return
export PS1='\[\e[1;34m\]$\[\e[0m\] '
T=$(bash -c 'source scripts/lib.sh; api_token admin')       # admin token (60 minutes)
V=$(bash -c 'source scripts/lib.sh; api_token viewer')      # viewer token
psql_() { docker compose exec -T postgres psql -U scraper -d scraper "$@"; }
# ask "question" [site]: POST /ask as the viewer, printed as status, answer and numbered citations.
ask() {
  python3 -c 'import json,sys; print(json.dumps({"question": sys.argv[1], "site": (sys.argv[2] or None)}))' "$1" "${2:-}" \
  | curl -s -X POST localhost:8080/ask -H "Authorization: Bearer $V" -H 'content-type: application/json' --data-binary @- -D /tmp/ask-headers \
  | python3 -c 'import json,sys
a = json.load(sys.stdin)
if "answer" not in a: print(json.dumps(a, indent=2)); sys.exit()
print("STATUS:", a["status"], "|", a.get("reason") or ""); print(); print(a["answer"] or "(no answer)"); print()
for c in a["citations"]: print("[%s] %s  (%s)" % (c["number"], c["url"], c["licence"]))'
  head -1 /tmp/ask-headers
}
