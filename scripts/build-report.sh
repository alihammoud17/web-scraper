#!/usr/bin/env bash
# Builds the report (P13): renders every docs/report/diagrams/*.mmd to docs/report/img/*.png (scale 3) with
# mermaid-cli (settings in docs/report/mermaid-config.json: wider text wrapping, so tall flowcharts fit a page),
# then docs/report/report.md to docs/report/report.pdf with Pandoc + LaTeX (Eisvogel template).
# Both tools run from pinned Docker images; nothing is installed locally. No stack and no .env needed.
# Usage: scripts/build-report.sh
# Expected: every diagram rendered, report.pdf written, no missing image in report.md, then "RESULT: PASS".
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

# Pinned images (checked with docker pull on 2026-12-03). Both have amd64 and arm64 builds. Pandoc's Ubuntu variant is
# used because the Alpine one is amd64 only, and Pandoc is killed under amd64 emulation on Apple silicon.
MERMAID_IMAGE=minlag/mermaid-cli:12.0.1
PANDOC_IMAGE=pandoc/extra:3.14.0-ubuntu

REPORT=docs/report
FAILURES=0
say()  { printf '\n\033[1m== %s\033[0m\n' "$*"; }
info() { printf '   %s\n' "$*"; }
fail() { info "FAIL: $*"; FAILURES=$((FAILURES + 1)); }

say "Rendering diagrams ($MERMAID_IMAGE)"
mkdir -p "$REPORT/img"
shopt -s nullglob
diagrams=("$REPORT"/diagrams/*.mmd)
[ ${#diagrams[@]} -gt 0 ] || fail "no diagrams in $REPORT/diagrams"
for source in "${diagrams[@]}"; do
  name=$(basename "$source" .mmd)
  rm -f "$REPORT/img/$name.png"
  # Runs as the image's own user: Chromium doesn't start under another uid (no home directory).
  if docker run --rm -v "$PWD/$REPORT:/data" "$MERMAID_IMAGE" \
      -i "diagrams/$name.mmd" -o "img/$name.png" -c mermaid-config.json -s 3 -b white -q >/dev/null 2>&1 \
      && [ -s "$REPORT/img/$name.png" ]; then
    info "ok   $name.png"
  else
    fail "$name.mmd did not render"
  fi
done
rm -f "$REPORT/core"   # a Chromium crash leaves a core dump in the mounted folder

say "Checking image links in report.md"
if [ -f "$REPORT/report.md" ]; then
  missing=0
  while IFS= read -r image; do
    if [ ! -f "$REPORT/$image" ]; then fail "missing image: $image"; missing=$((missing + 1)); fi
  done < <(grep -oE '!\[[^]]*\]\([^) ]+' "$REPORT/report.md" | sed -E 's/.*\(//')
  [ "$missing" -eq 0 ] && info "ok   every linked image exists"
else
  fail "$REPORT/report.md not found"
fi

say "Building report.pdf ($PANDOC_IMAGE)"
rm -f "$REPORT/report.pdf"
if [ -f "$REPORT/report.md" ]; then
  # docs/ is mounted (the report also uses docs/benchmark/scaling.png); image paths in report.md are relative to
  # docs/report.
  docker run --rm -u "$(id -u):$(id -g)" -v "$PWD/docs:/data" -w /data/report "$PANDOC_IMAGE" \
    report.md -o report.pdf --from markdown --template eisvogel --toc \
    --resource-path=. --pdf-engine=xelatex || true
fi
if [ -s "$REPORT/report.pdf" ]; then
  info "ok   $REPORT/report.pdf ($(du -k "$REPORT/report.pdf" | cut -f1) KB)"
else
  fail "report.pdf was not written"
fi

echo
if [ "$FAILURES" -eq 0 ]; then echo "RESULT: PASS"; else echo "RESULT: FAIL ($FAILURES problem(s))"; exit 1; fi
