#!/bin/bash
# FORK ONLY: a heap dump whenever the leak lab reports an activity that stays alive (at most four)
mkdir -p artifacts/logs; n=0; adb root; adb wait-for-device
adb logcat -T 1 -s LeakLab | while read -r line; do echo "$line" >> artifacts/logs/lab.txt
  case "$line" in *PINNED*) n=$((n+1)); if [ $n -le 4 ]; then p=$(adb shell pidof com.communitytoolkit.maui.devicetests </dev/null | tr -d '\r'); adb shell am dumpheap $p /data/local/tmp/pin$n.hprof </dev/null; sleep 6; adb pull /data/local/tmp/pin$n.hprof artifacts/logs/ </dev/null; fi;; esac; done >> artifacts/logs/dump.txt 2>&1
