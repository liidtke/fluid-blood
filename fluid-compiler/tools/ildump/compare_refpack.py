#!/usr/bin/env python3
"""Differential check: ildump vs reference oracle IL metadata dumps.

Usage (from fluid-compiler/):
  python3 tools/ildump/compare_refpack.py [ref-pack-dir]
Default ref-pack-dir is the installed .NET 10 reference pack net10.0 directory.
Requires `blood build ildump.main -o /tmp/opencode/ildump` and the built oracle.
"""
import glob, json, os, subprocess, sys

DEFAULT_PACK = "/usr/share/dotnet/packs/Microsoft.NETCore.App.Ref/10.0.16/ref/net10.0"
ILDUMP = os.environ.get("ILDUMP", "/tmp/opencode/ildump")
ORACLE = os.environ.get("ORACLE", "tools/oracle/bin/Release/net10.0/oracle")

def main() -> int:
    d = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_PACK
    paths = sorted(glob.glob(os.path.join(d, "*.dll")))
    ok = 0
    fails = []
    for p in paths:
        m = subprocess.run([ILDUMP, p], capture_output=True, text=True, timeout=180)
        o = subprocess.run([ORACLE, "il", "--json", p], capture_output=True, text=True, timeout=180)
        if m.returncode != 0 or o.returncode != 0:
            fails.append((os.path.basename(p), f"exit {m.returncode}/{o.returncode}", (m.stderr or o.stderr)[:300]))
            continue
        if json.loads(m.stdout) == json.loads(o.stdout):
            ok += 1
        else:
            fails.append((os.path.basename(p), "json mismatch", ""))
    print(f"IL metadata parity: {ok}/{len(paths)} assemblies matched")
    for f in fails:
        print("FAIL", f)
    return 0 if not fails else 1

if __name__ == "__main__":
    raise SystemExit(main())
