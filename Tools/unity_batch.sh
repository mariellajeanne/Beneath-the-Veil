#!/usr/bin/env bash
# Runs a Unity editor static method in batch mode for this project.
# Usage: Tools/unity_batch.sh <Namespace.Class.Method> [logfile]
# The Unity editor must NOT have this project open at the same time.
set -u
UNITY="/c/Program Files/Unity/Hub/Editor/6000.3.9f1/Editor/Unity.exe"
PROJECT="$(cd "$(dirname "$0")/.." && pwd -W 2>/dev/null || pwd)"
METHOD="$1"
LOG="${2:-$PROJECT/Logs/batch_$(echo "$METHOD" | sed 's/.*\.//').log}"
"$UNITY" -batchmode -projectPath "$PROJECT" -executeMethod "$METHOD" -logFile "$LOG" "${@:3}"
CODE=$?
echo "exit=$CODE  log=$LOG"
grep -E "error CS|warning CS|\[Validate\]|\[Batch\]|\[Build\]|\[Capture\]|\[Test\]|Exception|Shader error|Assertion" "$LOG" | grep -v -E "^(UnityEngine|UnityEditor|System)\." | head -80
exit $CODE
