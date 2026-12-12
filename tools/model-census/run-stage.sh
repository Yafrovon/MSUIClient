#!/bin/bash
# run-stage.sh <stage dir name> [<marker to wait for>]: render one stage in a background client, then build its sheets.
cd "$(dirname "$0")/../.." || exit 1
stage=$1
if [ -n "$2" ]; then
  while [ ! -f "scratch/model-tags/$2.done" ]; do sleep 10; done
  sleep 10
fi
while tasklist | grep -qi msuiclient; do sleep 10; done
log=scratch/model-tags/logs/tag-$stage.log
rm -f "$log"
powershell -NoProfile -File tools/worldpack/launch-wb.ps1 -Script scratch/model-tags/$stage/render.txt -Name tag-$stage -LogDir scratch/model-tags/logs
sleep 30
for i in $(seq 1 3000); do
  sleep 6
  if grep -q '\[wbscript\] quit' "$log" 2>/dev/null; then break; fi
  if ! tasklist | grep -qi msuiclient; then echo "CLIENT_GONE $stage"; break; fi
done
sleep 6
python tools/model-census/sheets.py scratch/model-tags/$stage/shots scratch/model-tags/$stage/sheets --delete-shots
echo "failed: $(grep -c 'FAILED' "$log")  snaps: $(grep -c 'gdump\] wrote' "$log")  skipped: $(grep -c 'skipped' "$log")"
touch scratch/model-tags/$stage.done
