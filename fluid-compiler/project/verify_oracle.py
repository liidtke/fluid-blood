#!/usr/bin/env python3
"""Oracle check for M8 project evaluation against the installed .NET SDK.

Evaluates every fixture .fsproj with `projdump eval` and compares selected
properties, items and user metadata with
`dotnet msbuild -getProperty:... -getItem:...`. Also checks `.sln`/`.slnx`
project lists against `dotnet sln ... list`.
"""
from __future__ import annotations

import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
FIXTURE = ROOT / "project" / "fixtures" / "multiproj"

PROPERTIES = [
    "Configuration", "Platform", "AssemblyName", "RootNamespace", "OutputType",
    "TargetFramework", "TargetFrameworkIdentifier", "TargetFrameworkVersion",
    "TargetFrameworkMoniker", "Optimize", "DebugSymbols", "DebugType",
    "Deterministic", "Tailcalls", "CheckForOverflowUnderflow", "DefineConstants",
    "WarningLevel", "TreatWarningsAsErrors", "WarnOn", "NoWarn", "Nullable",
    "LangVersion", "GenerateDocumentationFile", "ProduceReferenceAssembly",
    "GenerateAssemblyInfo", "GenerateTargetFrameworkAttribute",
    "AppendTargetFrameworkToOutputPath", "EnableDefaultItems",
    "EnableDefaultCompileItems", "EnableDefaultEmbeddedResourceItems",
    "EnableDefaultNoneItems", "DefaultLanguageSourceExtension",
    "BaseOutputPath", "BaseIntermediateOutputPath", "OutputPath", "OutDir",
    "IntermediateOutputPath", "TargetDir", "TargetPath", "TargetName", "TargetExt",
    "Version", "VersionPrefix", "VersionSuffix", "Company", "Product", "Authors",
    "Copyright", "Description", "OtherFlags", "ImplicitUsings", "FSCorePackageVersion",
    "RepoRoot", "PropsMarker", "TargetsMarker", "ManagePackageVersionsCentrally",
    "DisableImplicitFSharpCoreReference", "DisableImplicitFrameworkReferences",
    "SeenTargetsOutputPath", "SeenTargetsTfi", "SeenTargetsTargetPath", "SeenTargetsDefines",
]
ITEM_KINDS = [
    "Compile", "Content", "None", "EmbeddedResource", "ProjectReference",
    "PackageReference", "FrameworkReference", "Reference", "PackageVersion",
]


def run(cmd, cwd=ROOT):
    return subprocess.run(cmd, cwd=str(cwd), text=True, capture_output=True)


def parse_projdump(text):
    props, items, errors = {}, [], []
    for line in text.splitlines():
        parts = line.split("\t")
        if not parts:
            continue
        if parts[0] == "P" and len(parts) >= 3:
            props[parts[1].lower()] = parts[2].replace("\\t", "\t").replace("\\n", "\n").replace("\\\\", "\\")
        elif parts[0] == "I" and len(parts) >= 3:
            meta = {}
            if len(parts) >= 4 and parts[3]:
                for pair in parts[3].split(";"):
                    if "=" in pair:
                        k, v = pair.split("=", 1)
                        meta[k] = v
            items.append((parts[1], parts[2], meta))
        elif parts[0] == "E":
            errors.append(parts[1])
    return props, items, errors


def build_projdump(tmp: pathlib.Path):
    binary = tmp / "projdump"
    r = run(["blood", "build", "projdump.main", "-o", str(binary)])
    if r.returncode != 0:
        raise RuntimeError(f"blood build projdump failed:\n{r.stdout}\n{r.stderr}")
    return binary


def build_driver(tmp: pathlib.Path):
    binary = tmp / "fsb"
    r = run(["blood", "build", "driver.main", "-o", str(binary)])
    if r.returncode != 0:
        raise RuntimeError(f"blood build driver failed:\n{r.stdout}\n{r.stderr}")
    return binary


def check_driver_prepare(driver, failure_list):
    with tempfile.TemporaryDirectory(prefix="m8-fsb-") as td:
        dest = pathlib.Path(td) / "sln"
        shutil.copytree(FIXTURE, dest, ignore=shutil.ignore_patterns("bin", "obj"))
        r = run([str(driver), "build", str(dest / "App.sln"), "--test:prepare"], cwd=dest)
        if r.returncode != 0 or "prepared" not in r.stdout:
            failure_list.append(f"fsb build --test:prepare failed ({r.returncode}): {r.stdout} {r.stderr}")
            return
        for rel in [
            "src/App/obj/Release/net10.0/App.AssemblyInfo.fs",
            "src/App/bin/Release/net10.0/Fixture.App.runtimeconfig.json",
            "src/App/bin/Release/net10.0/Fixture.App.deps.json",
            "src/App/bin/Release/net10.0/assets/site.css",
            "src/Lib/bin/Release/net10.0/data.txt",
        ]:
            if not (dest / rel).exists():
                failure_list.append(f"fsb build --test:prepare did not create {rel}")


def check_project(binary, project_path, failures):
    r = run([str(binary), "eval", str(project_path)])
    if r.returncode != 0:
        failures.append(f"{project_path}: projdump exit {r.returncode}: {r.stderr.strip() or r.stdout.strip()}")
        return
    props, items, _errors = parse_projdump(r.stdout)

    cmd = ["dotnet", "msbuild", str(project_path), "-p:Configuration=Release"]
    for p in PROPERTIES:
        cmd.append(f"-getProperty:{p}")
    for k in ITEM_KINDS:
        cmd.append(f"-getItem:{k}")
    r2 = run(cmd)
    if r2.returncode != 0:
        failures.append(f"{project_path}: dotnet msbuild failed: {r2.stderr.strip()}")
        return
    oracle = json.loads(r2.stdout)

    for p in PROPERTIES:
        want = oracle.get("Properties", {}).get(p, "")
        got = props.get(p.lower(), "")
        if got != want:
            failures.append(f"{project_path}: property {p}: got {got!r}, want {want!r}")

    oracle_items = oracle.get("Items", {})
    for kind in ITEM_KINDS:
        want_list = oracle_items.get(kind, [])
        got_list = [(kind_, ident, meta) for (kind_, ident, meta) in items if kind_.lower() == kind.lower()]
        if len(got_list) != len(want_list):
            failures.append(f"{project_path}: item {kind}: count got {len(got_list)}, want {len(want_list)}")
            continue
        for (_, ident, meta), w in zip(got_list, want_list):
            if ident != w.get("Identity"):
                failures.append(f"{project_path}: item {kind}: identity got {ident!r}, want {w.get('Identity')!r}")
            for mk, mv in meta.items():
                if mk not in w:
                    failures.append(f"{project_path}: item {kind} {ident}: unexpected metadata {mk}={mv!r}")
                elif w[mk] != mv:
                    failures.append(f"{project_path}: item {kind} {ident}: metadata {mk} got {mv!r}, want {w[mk]!r}")


def check_solution(binary, sln_path, failures):
    r = run([str(binary), "solution", str(sln_path)])
    if r.returncode != 0:
        failures.append(f"{sln_path}: projdump solution exit {r.returncode}: {r.stdout.strip()} {r.stderr.strip()}")
        return
    got = []
    for line in r.stdout.splitlines():
        parts = line.split("\t")
        if parts and parts[0] == "SP":
            got.append(parts[2])
    r2 = run(["dotnet", "sln", str(sln_path), "list"])
    if r2.returncode != 0:
        failures.append(f"{sln_path}: dotnet sln list failed: {r2.stderr.strip()}")
        return
    want = []
    for line in r2.stdout.splitlines():
        line = line.strip()
        if line.endswith(".fsproj"):
            want.append(str((sln_path.parent / line).resolve()))
    if sorted(got) != sorted(want):
        failures.append(f"{sln_path}: solution projects got {got}, want {want}")




def find_packs_root():
    env_root = os.environ.get("DOTNET_ROOT")
    if env_root:
        p = pathlib.Path(env_root) / "packs"
        if p.is_dir():
            return p
    dotnet = shutil.which("dotnet")
    if dotnet:
        real = pathlib.Path(dotnet).resolve()
        for base in [real.parent, real.parent.parent]:
            p = base / "packs"
            if p.is_dir():
                return p
    p = pathlib.Path("/usr/share/dotnet/packs")
    return p if p.is_dir() else None


def check_artifacts(binary, failures):
    packs = find_packs_root()
    with tempfile.TemporaryDirectory(prefix="m8-build-") as td:
        td = pathlib.Path(td)
        ignore = shutil.ignore_patterns("bin", "obj")
        oracle_copy = td / "oracle"
        ours_copy = td / "ours"
        shutil.copytree(FIXTURE, oracle_copy, ignore=ignore)
        shutil.copytree(FIXTURE, ours_copy, ignore=ignore)
        r = run(["dotnet", "build", str(oracle_copy / "src" / "App" / "App.fsproj"),
                 "-c", "Release", "--nologo", "-v:quiet"], cwd=oracle_copy)
        if r.returncode != 0:
            failures.append(f"oracle dotnet build failed: {r.stdout}\n{r.stderr}")
            return
        for proj in ["src/App/App.fsproj", "src/Lib/Lib.fsproj"]:
            cmd = [str(binary), "artifacts", str(ours_copy / proj)]
            if packs is not None:
                cmd.append(str(packs))
            r = run(cmd, cwd=ours_copy)
            if r.returncode != 0:
                failures.append(f"projdump artifacts {proj} failed: {r.stdout}\n{r.stderr}")
                return
        pairs = [
            ("src/App/obj/Release/net10.0/App.AssemblyInfo.fs", "text"),
            ("src/Lib/obj/Release/net10.0/Lib.AssemblyInfo.fs", "text"),
            ("src/App/obj/Release/net10.0/.NETCoreApp,Version=v10.0.AssemblyAttributes.fs", "text"),
            ("src/Lib/obj/Release/net10.0/.NETCoreApp,Version=v10.0.AssemblyAttributes.fs", "text"),
            ("src/App/bin/Release/net10.0/Fixture.App.runtimeconfig.json", "text"),
            ("src/App/bin/Release/net10.0/Fixture.App.deps.json", "text"),
            ("src/Lib/bin/Release/net10.0/Fixture.Lib.deps.json", "text"),
            ("src/App/bin/Release/net10.0/Fixture.App", "binary"),
        ]

        # Copied content and project-reference outputs must exist in the oracle bin dir.
        r = run([str(binary), "copies", str(ours_copy / "App.sln")])
        if r.returncode != 0:
            failures.append(f"projdump copies failed: {r.stdout}\n{r.stderr}")
        else:
            for line in r.stdout.splitlines():
                parts = line.split("\t")
                if len(parts) == 3 and parts[0] == "COPY":
                    proj = pathlib.Path(parts[1])
                    try:
                        rel_proj = proj.resolve().relative_to(ours_copy.resolve())
                    except ValueError:
                        rel_proj = proj.relative_to(ours_copy)
                    target = oracle_copy / rel_proj.parent / "bin" / "Release" / "net10.0" / parts[2]
                    if not target.exists():
                        failures.append(f"artifacts: copied file missing in oracle output: {target}")

        for rel, kind in pairs:
            want = oracle_copy / rel
            got = ours_copy / rel
            if not want.exists():
                failures.append(f"artifacts: oracle did not produce {rel}")
                continue
            if not got.exists():
                failures.append(f"artifacts: fsb output missing {rel}")
                continue
            wb = want.read_bytes()
            gb = got.read_bytes()
            if wb != gb:
                failures.append(f"artifacts: {rel} differs (oracle {len(wb)} bytes, fsb {len(gb)} bytes)")
            if rel.endswith("Fixture.App") and kind == "binary":
                mode = got.stat().st_mode
                if (mode & 0o111) == 0:
                    failures.append(f"artifacts: {rel} is not executable")


def main() -> int:
    failures: list[str] = []
    with tempfile.TemporaryDirectory(prefix="m8-oracle-") as td:
        binary = build_projdump(pathlib.Path(td))
        driver = build_driver(pathlib.Path(td))
        projects = [
            FIXTURE / "src" / "Lib" / "Lib.fsproj",
            FIXTURE / "src" / "App" / "App.fsproj",
            ROOT / "project" / "fixtures" / "cpm" / "App.fsproj",
        ]
        for p in projects:
            check_project(binary, p, failures)
        for s in [FIXTURE / "App.sln", FIXTURE / "App.slnx"]:
            check_solution(binary, s, failures)
        check_artifacts(binary, failures)
        check_driver_prepare(driver, failures)
    if failures:
        print("ORACLE MISMATCHES:")
        for f in failures:
            print("  " + f)
        return 1
    print("OK: project evaluation, solution lists and generated build artifacts match dotnet on fixture")
    return 0


if __name__ == "__main__":
    sys.exit(main())
