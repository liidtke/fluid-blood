# Differential corpus (M0)

`cases.txt` is a tab-separated manifest:

```
id <TAB> run(0|1) <TAB> extra_flags <TAB> sources (comma-separated, relative to fluid-compiler/)
```

- `id` is also the expected-output directory name after replacing `/` with `_`.
- `run=1` means: if compilation succeeds, run the output with `dotnet` using a generated
  `runtimeconfig.json` and a copied `FSharp.Core.dll`.
- Paths are relative to the `fluid-compiler/` working directory (the reference checkout is
  expected at `../fsharp`).

Expected results live in `corpus/expected/<safe-id>/`:

- `compile.exit` (`0`, `1`, `signal:N`, `io-error`)
- `compile.stdout`, `compile.stderr`
- `summary.txt` (`accepted`, error FS codes in order, error count, `ran`, `run_exit`)
- `run.exit`, `run.stdout`, `run.stderr` when the case was run

Work directories are created under `corpus/work/` (git-ignored) and left there for inspection.

## Current coverage (M0 seed)

- 43 `tests/fsharp/core` programs containing `test.fsx` (excluding FSI/script tests, tests
  needing C#/library setup, WPF/PInvoke, generated large suites and special-baseline tests).
- 15 `tests/fsharp/conformance` `.fsx` negative/typing tests.
- 40 accepted / 18 rejected; 36 runnable executions.

Rejected core entries are captured with their reference errors; several need companion C#
projects or special source ordering (for example `core/members/*`), and a few conformance
sources are accepted under current default language version. They are still useful regression
baselines because expected results come from the reference compiler with the captured Release
flags.

## Expansion

1. **Core special cases:** script/FSI tests belong with the later script milestone; C# helper
   projects can be built in fixtures first and added as `-r:` extra flags per case.
2. **ComponentTests snippets:** extract `FSharp.Compiler.ComponentTests` compile/run/error
   snippets with their per-snippet options into generated manifest rows (keeping the original
   file/line reference in the id). This is the next corpus growth step before M2/M5.
3. **Reflection shape:** `fsdiff diff --oracle tools/oracle/bin/Release/net10.0/oracle.dll`
   compares `oracle shape` output on reference and candidate assemblies. A capture mode for
   storing shape baselines can be enabled once candidate dumps exist.
4. **ILVerify / cross-consume:** run ILVerify on candidate output and compile a consumer with
   the other compiler once `fsb fsc` exists (M6/M8).

## Running

From `fluid-compiler/`:

```sh
blood build fsdiff.main -o /tmp/fsdiff
/tmp/fsdiff capture                      # re-record all expected results
/tmp/fsdiff verify --filter core/array   # self-check a subset
```

The reference compiler is invoked through `../fsharp/.dotnet/dotnet` with
`../fsharp/artifacts/bin/fsc/Release/net11.0/fsc.dll`. Paths/flags come from
`Config.default()` in `tools/fsdiff/runner.blood`; `reference-fsc-flags.txt` is the captured
Release command line documented in `../M0.md`.
