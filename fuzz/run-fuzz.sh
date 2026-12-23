#!/bin/sh
# Fuzzes one target of Tidhold.Fuzz with AFL++. Mounted by scripts/Test-Fuzz.ps1:
#   /harness  the published harness, read-only
#   /corpus   the seeds of the target, read-only
#   /out      the AFL++ output folder of the target
# Arguments: <target> <seconds> <timeout-milliseconds>
set -eu
target="$1"
seconds="$2"
timeout="$3"

# SharpFuzz instruments the assemblies in place, so the read-only harness is copied first, into the home of the
# unprivileged account the image runs as.
work="$HOME/work"
rm -rf "$work" && cp -r /harness "$work"
for assembly in Tidhold.Server.dll tidholdctl.dll; do
    sharpfuzz "$work/$assembly"
done

exec afl-fuzz -i /corpus -o /out -V "$seconds" -t "$timeout" -m none -- dotnet "$work/Tidhold.Fuzz.dll" "$target"
