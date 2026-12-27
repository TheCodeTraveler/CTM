#!/bin/bash
# LAB ONLY. focuslab.sh <absent|confirmed>: ends System UI on request of the FocusLab test and samples the focus and the bars
O=artifacts/device-tests/lab; mkdir -p $O; P=com.communitytoolkit.maui.devicetests
adb root; sleep 3; adb wait-for-device; adb logcat -G 16M
adb install -r "$(find src/CommunityToolkit.Maui.DeviceTests -name '*-Signed.apk' | head -1)"
if [ "$1" = confirmed ]; then adb shell settings put secure immersive_mode_confirmations confirmed; else adb shell settings delete secure immersive_mode_confirmations; fi
adb shell 'logcat -T 1 -s FocusLab:I | while read -r l; do case "$l" in *KILL*) kill -9 $(pidof com.android.systemui);; esac; done' > /dev/null 2>&1 &
adb shell 'while true; do d=$(dumpsys window 2>/dev/null); echo "$(date +%m-%d\ %H:%M:%S) $(echo "$d" | grep -m1 mCurrentFocus | sed "s/.*u0 //;s/.*=null/none/") | $(echo "$d" | grep -E "InsetsSource type=ITYPE_(STATUS|NAVIGATION)_BAR" | grep -oE "ITYPE_(STATUS|NAVIGATION)_BAR.*visible=[a-z]+" | sed -E "s/ITYPE_([A-Z]).*visible=/\1:/" | sort -u | tr "\n" " ")"; sleep 2; done' > $O/samples.txt 2>/dev/null &
adb logcat -v threadtime > $O/adb-logcat-TestInstrumentation.log &
for i in 1 2 3 4 5; do yes > /dev/null & done
for i in 1; do timeout 1200 adb shell "am instrument -w -e TestFilter Category=PipFocusLab $P/$P.TestInstrumentation" | grep -a "summary\|crash\|FAIL" | tee -a $O/instrument.txt; done
grep -a " FocusLab" $O/adb-logcat-TestInstrumentation.log > $O/lab.txt
echo "arm $1: rounds $(grep -c ' => ' $O/lab.txt), STUCK $(grep -c '=> STUCK' $O/lab.txt)"
kill $(jobs -p) 2>/dev/null; exit 0
