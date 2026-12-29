#!/usr/bin/env python3
"""M4 gate: round-trip FSharp.Core resources with fsb and consume them with reference fsc/FCS."""
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
COMPILER_DIR = HERE.parent.parent
REPO_DIR = COMPILER_DIR.parent
FSHARP_CORE = REPO_DIR / "fsharp/artifacts/bin/FSharp.Core/Release/netstandard2.0/FSharp.Core.dll"
ORACLE = COMPILER_DIR / "tools/oracle/bin/Release/net10.0/oracle"


def run(cmd, **kw):
    return subprocess.run(cmd, check=True, text=True, capture_output=True, **kw)


def normalize(j):
    refs = j.get("options", {}).get("references", [])
    for i, r in enumerate(refs):
        if "fsharp.core" in r.lower() or "FSharp.Core.patched" in r:
            refs[i] = "FSharp.Core.dll"
    return j


def main():
    if not FSHARP_CORE.exists():
        print(f"missing reference FSharp.Core: {FSHARP_CORE}", file=sys.stderr)
        return 2
    if not ORACLE.exists():
        print(f"missing oracle binary: {ORACLE}", file=sys.stderr)
        return 2
    with tempfile.TemporaryDirectory(prefix="fsb-m4-") as td:
        td = Path(td)
        tool = td / "typedroundtrip"
        run(["blood", "build", "typedroundtrip.main", "-o", str(tool)], cwd=COMPILER_DIR)
        patched = td / "FSharp.Core.patched.dll"
        run([str(tool), str(FSHARP_CORE), str(patched)])
        src = td / "Sample.fs"
        src.write_text(
            "module Sample\n"
            "let inline twice x = x + x\n"
            "let xs = [1; 2; 3] |> List.map (fun x -> twice x)\n"
            "let text = sprintf \"%A %d\" xs (List.length xs)\n"
        )
        results = {}
        for label, core in (("ref", None), ("patched", patched)):
            cmd = [str(ORACLE), "typedtree", str(src), "--optimized", "--json"]
            if core is not None:
                cmd += [f"--fsharpcore:{core}"]
            res = run(cmd)
            results[label] = normalize(json.loads(res.stdout))
        if results["ref"] != results["patched"]:
            print("typedtree differs between reference FSharp.Core and fsb round-trip", file=sys.stderr)
            for key in set(results["ref"]) | set(results["patched"]):
                if results["ref"].get(key) != results["patched"].get(key):
                    print(f"  differing key: {key}", file=sys.stderr)
            return 1
        print("M4 gate OK: reference fsc/FCS consumed fsb's round-tripped FSharp.Core (identical optimized typed tree)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
