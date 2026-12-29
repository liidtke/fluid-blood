# Plan: an F# compiler written in Blood

Working name: `fsb`. Code lives in this workspace (`fluid-blood/fluid-compiler/`).
Reference compiler: `../fsharp` (dotnet/fsharp at `7e0f39dd9e`), read-only.
Blood toolchain: `0.0.26`, pinned in `workspace.blood`; skill at `../.kiro/skills/blood/` (v0.0.26).
Target framework: `net10.0` only.

## 1. Goal and the parity contract

`fsb build` replaces `dotnet build -c Release` for F# solutions and projects that target `net10.0`.
It restores, compiles and lays out the build output itself. It must build programs that behave the
same at run time as programs built by `dotnet build` with the reference compiler, and build them
faster by not processing projects and files as one long sequential chain.

**Must match the reference (Release build, `--optimize+`):**

| Area | Requirement |
|---|---|
| Accepted programs | `fsb` accepts exactly the programs `fsc` accepts, and rejects the ones it rejects |
| Program behaviour | same stdout/stderr, exit code, exceptions (type and message), side-effect order, floating-point results |
| Reflection-visible shape | same public and internal type/member names, signatures, attributes, `CompilationMapping` data, union/record/exception representation, so `%A`, `sprintf`, serializers and other reflection users see the same thing |
| Tail calls | no stack overflow where the reference build doesn't (Release emits `.tail` and loops for self-recursion) |
| Interop | output loads in .NET; C#/VB can reference it; `fsc` and `fsb` can each consume libraries built by the other (F# signature and optimization data resources stay format-compatible) |
| Errors | same error numbers and ranges for rejected programs (wording is a target, not a gate) |

**Free to differ:** IL instruction sequences, metadata order, closure and other compiler-generated
names, optimization decisions (when not observable), warnings text, timing.

`fsb` output must be deterministic: identical bytes for identical inputs at any thread count. This
is checked against `fsb` itself, not against the reference.

## 2. Scope

The reference holds about 300k lines of F#; the parts `fsc` needs are about 230k.

**v1 (Release path, `net10.0`):**
- Compiler: the options `dotnet build -c Release` passes to `fsc`, references,
  lexer/`LexFilter`/parser, type checking (including signature files, SRTP, computation expressions,
  `task {}`), post-inference checks, optimizer, IL generation, assembly writing, XML docs,
  `--refout` reference assemblies.
- Build tool (`fsb build`, section 4.5): `.sln`/`.slnx`/`.fsproj` loading, SDK-style project
  evaluation, NuGet restore, solution-wide scheduling, and the `bin/Release/net10.0/` output layout.

Only `net10.0` is supported: one reference pack (`Microsoft.NETCore.App.Ref` 10.x), one
`FSharp.Core` line, no multi-targeting. A project with another or several `TargetFramework(s)` is
refused with an error.

**Later:** Debug builds (`--optimize-`, `--debug:portable|embedded|full`, PDB, sequence points, local
names), then type providers (need a running .NET runtime: host CoreCLR through `hostfxr` or run
providers in a .NET helper process), signing, Win32 resources.

**Not planned:** F# Interactive, `#r "nuget:"` and the dependency manager, the FCS/IDE service,
authenticated NuGet feeds, falling back to `dotnet build` for unsupported projects.
`fsb` rejects scripts, these directives and unsupported projects with a clear error.

## 3. Strategy

Port the reference semantics; design the pipeline new.

- **Port closely** (module by module, keeping reference names snake_cased so behaviour can be traced
  back): `LexFilter`, the grammar in `pars.fsy`, `NameResolution`, `ConstraintSolver`,
  `CheckExpressions` and the rest of `Checking/`, `PostInferenceChecks`, `TypedTreePickle`, import of
  .NET metadata, the parts of `IlxGen`/`EraseUnions`/`EraseClosures` that fix the reflection-visible
  shape, and the observable rules in the optimizer (inlining of `inline` members, SRTP witness
  resolution, `LowerStateMachines` for resumable code, tail calls).
  Type inference and overload resolution are where acceptance parity lives; they get the most
  care.
- **Design freely:** data representation, the scheduler, IL emission details, the metadata writer,
  caching, and the optimizer's heuristics (start with what Release needs to be correct and fast,
  then grow toward the reference's heuristics, measured by benchmarks rather than byte diffs).

Runtime parity removes the need to reproduce global stamp order, .NET sort ties, dictionary order
and deflate output byte-for-byte. That makes parallel stages simpler than in the reference.

A port ledger (`PORTING.md`, one row per reference file: Blood file, status, tests) tracks progress.

## 4. Architecture

### 4.1 Build model: one graph for the whole solution

The reference works in two levels: MSBuild orders projects by their references, then `fsc`
processes a project's files in declaration order (graph type checking is opt-in and limited to one
project). A downstream project waits for the upstream `.dll` to be fully written.

`fsb` keeps the language semantics (a file sees only earlier files and referenced projects) but
schedules one DAG of `(project, file, phase)` nodes in a single process:

```
solution ─► project graph (from .fsproj / MSBuild evaluation)
         ─► [read .NET references ‖]  [lex+parse every file of every project ‖]
         ─► file dependency graph per project (from ASTs) + project edges
         ─► [type check ‖ by graph]  a downstream file starts when the upstream files it uses are checked
         ─► [post-inference checks ‖ per file] ─► [optimize ‖ by graph] ─► [IL gen ‖ per file]
         ─► [assemble + write each project's .dll ‖ per project]
```

- Upstream typed trees are shared in memory with downstream projects (frozen, read-only); no
  pickle/unpickle round trip between projects of one build. The pickled resources are still written
  into every `.dll` for outside consumers.
- File dependency graph: port `Driver/GraphChecking` (`FileContentMapping`, `TrieMapping`,
  `DependencyResolution`) and extend it across project edges. When independence can't be proven
  (`[<AutoOpen>]`, files without a namespace, module abbreviations), add the edge. A missing edge is
  a correctness bug; an extra edge only costs speed.
- A node's input state is its dependencies' results folded in declaration order, so the result
  equals sequential checking.
- `.fs` files with a matching `.fsi` depend only on signatures, so their bodies check in parallel
  with everything after them.
- Parallelism uses `std.tasks` (`PoolTasks`, `par_map_dynamic`, `scope`/`fork`). Deep-recursion
  stages (checker, codegen) run on large-stack workers.
- `fsb build <sln|slnx|fsproj>` is the main entry. `fsb fsc <args>` (an `fsc`-compatible command
  line) also exists, for differential testing against the reference with identical arguments.
  Both use the same scheduler. A content-addressed cache of per-file results (Blood store) is a
  later step.

### 4.2 Determinism

- Stamps are `(project, file, per-file counter)`; generated names are per file. No global counters.
- Diagnostics buffer per node and print in `(project order, file order, phase)` order, matching how
  the reference reports them; `--maxerrors` and warnings-as-errors follow the reference rules.
- Metadata tables are sorted by a stable key (as ECMA-335 requires) before writing.
- CI runs the corpus at `BLOOD_THREADS=1`, `2` and `24` and compares output bytes.

### 4.3 F# → Blood porting rules

| F# reference | Blood port |
|---|---|
| shared mutable `Entity`, `Val`, `Typar`; lazily bound `EntityRef`/`ValRef` | typed ids into per-file arenas; nonlocal refs through a frozen import table |
| `Typar` solutions by mutation | per-file inference store owned by the check task; solved and defaulted before the file is published |
| cross-file mutation after checking (repr info, inline info) | an explicit result attached to the owning file, applied in declaration order |
| `TType`, `Expr` trees | Blood enums (recursive cells are uniquely owned; remapping builds new trees, as the reference does) |
| exceptions (`Error`, `ReportedError`, `errorRecovery`) | `fails { CompileError, Stop }`; `catch` at the reference's recovery sites so the same errors come out |
| thread-static `DiagnosticsLogger` | a Blood service (`needs { Diag }`) provided per task |
| stored closures in records (`cenv` callbacks) | enums or traits (Blood stored closures can't capture) |
| `Lazy<T>` | eager where unobservable, otherwise a once-cell in frozen file state |
| .NET `string` (UTF-16) | UTF-8 `str` for identifiers; a UTF-16 literal type for string literals (lone surrogates) and the `#US` heap; lexer columns count UTF-16 units so error ranges match |
| literal parsing (`Double.Parse`, `Decimal`, `BigInteger`) | ported .NET algorithms, tested against .NET (constant folding must give the same values) |
| `fslex`/`fsyacc` (`lex.fsl`, `pars.fsy`) | an LALR generator in Blood that reads `pars.fsy` unchanged; the lexer ported by hand or generated |
| `FSComp.txt` | generator that emits Blood message functions with the same numbers and text |
| `DeflateStream` (signature/optimization resources) | `std.compress` deflate; output need not match the reference bytes |

### 4.4 `fsb build`: replacing `dotnet build`

`fsb build` does the work of MSBuild + NuGet + the .NET SDK targets for F# `net10.0` projects,
in one process, feeding the scheduler in 4.1. It doesn't run MSBuild.

**Project loading and evaluation**
- Reads `.sln` (text), `.slnx` and `.fsproj` (XML), `Directory.Build.props/.targets`,
  `Directory.Packages.props` (central package management), `global.json`, `NuGet.config`.
- Evaluates a declared subset of MSBuild: properties, `$(...)` expansion, the condition language,
  property functions used in practice, and the items `Compile`, `ProjectReference`,
  `PackageReference`, `PackageVersion`, `FrameworkReference`, `Reference` (file path),
  `EmbeddedResource`, `Content`/`None` (with `CopyToOutputDirectory`), `InternalsVisibleTo`.
- The SDK's own props/targets aren't evaluated. `fsb` builds in the defaults that
  `Microsoft.NET.Sdk` + `Microsoft.FSharp.Targets` give for `net10.0`, as a table with a test per
  property (`AssemblyName`, `RootNamespace`, `OutputType`, `Optimize`, `Deterministic`, `LangVersion`,
  `WarningLevel`, `TreatWarningsAsErrors`, `WarnOn`, `NoWarn`, `Nullable`,
  `GenerateDocumentationFile`, `ProduceReferenceAssembly`, version properties, `OtherFlags`, ...).
- Projects with `<Target>`, `<UsingTask>`, `Exec`, imports that add targets, or another
  `TargetFramework` are refused: `fsb build` prints an error that names the element, file and line,
  and exits non-zero. There is no fallback to `dotnet build`. Errors for all unsupported projects in
  a solution are reported together before anything is built.
- The generated `AssemblyInfo` attributes (`TargetFramework`, `AssemblyCompany`, versions, ...) are
  produced the way the SDK does, since reflection can see them.

**Restore**
- NuGet v3 client for unauthenticated feeds: service index, flat container, `NuGet.config`
  sources, parallel downloads with `pkg/http`, extraction with `pkg/zip`, SHA-512 checks. A source
  with `packageSourceCredentials` is refused with an error (authenticated feeds are not planned).
- Dependency resolution follows NuGet rules (lowest applicable version, nearest wins, cousin
  conflicts, floating versions, central package management, `packages.lock.json`), with NuGet's
  version parsing and comparison, which differ from SemVer.
- Shares the global packages folder (`~/.nuget/packages`, same layout and `.nupkg.metadata`) with
  `dotnet`, and writes `obj/project.assets.json` so IDEs and `dotnet test --no-build` keep working.
- Asset selection: `ref/` and `lib/` by `net10.0` compatibility (`net10.0`, `net9.0`, ...,
  `netstandard2.1`, `netstandard2.0`), `runtimes/<rid>/` native and runtime assets.
- The framework reference pack (`Microsoft.NETCore.App.Ref` 10.x) and apphost pack come from the
  installed SDK's `packs/` folder.

**Outputs** (same layout as `dotnet build -c Release`)
- `bin/Release/net10.0/`: the `.dll`, the XML docs, `<name>.deps.json`, `<name>.runtimeconfig.json`,
  the apphost for `Exe` projects (copied from the apphost pack with the app name patched in, as the
  SDK does), referenced project outputs, NuGet runtime assets, and copied `Content`/`None` files.
- `obj/Release/net10.0/`: the reference assembly and the restore files.
- Up-to-date checks use content hashes of all inputs (Blood store), not timestamps, so a project
  whose inputs are unchanged is skipped.

### 4.5 Layout

```
fluid-compiler/
  workspace.blood    toolchain 0.0.26; members below
  PLAN.md  PORTING.md
  util/              ranges, diagnostics, options, UTF-16, .NET literal semantics
  il/                ECMA-335 model, metadata reader, writer
  syntax/            lexer, LexFilter, parser, AST
  typed/             TypedTree, TcGlobals, TypedTreeOps, pickling, import
  check/             NameResolution, ConstraintSolver, CheckExpressions, PostInferenceChecks, ...
  opt/               optimizer, LowerStateMachines, LowerComputedCollections, ...
  codegen/           IlxGen, union and closure erasure
  driver/            `fsc`-compatible options, scheduler, `fsb` main
  project/           .sln/.slnx/.fsproj loading, MSBuild-subset evaluation, SDK defaults, output layout
  restore/           NuGet client, version resolution, asset selection, project.assets.json
  tools/
    yaccgen/  srgen/ LALR generator, FSComp.txt generator
    fsdiff/          differential harness
    oracle/          small .NET tool on the reference FCS: token/AST/typed-tree dumps, reflection-shape dumps
```

`oracle/` is test-only .NET code. Because IL may differ, failures are localised by comparing
intermediate dumps (tokens, AST, typed tree, reflection shape) instead of output bytes. `fsb` has the
same dumps behind hidden `--test:` flags.

## 5. Oracle and testing

- Build the reference once: `cd ../fsharp && ./build.sh -c Release`; pin the .NET SDK (10.0.405) and
  `FSharp.Core` package. Use the reference `FSharp.Core.dll` as a normal reference (compiling
  FSharp.Core itself is a late milestone).
- Capture real Release command lines from MSBuild binlogs so both compilers get identical arguments
  (`fsb fsc`). Until `fsb build` exists, corpus projects are restored with `dotnet restore`.
- `fsdiff` per case:
  1. compile with both; compare accept/reject and error numbers/ranges;
  2. run both programs; compare stdout, stderr, exit code;
  3. compare the reflection shape (dump of types, members, attributes, `%A` of sample values);
  4. run `ILVerify` on `fsb` output;
  5. cross-consume: `fsc` compiles a consumer against the `fsb` library and the reverse.
- Build-tool checks against `dotnet build -c Release` on the same tree:
  1. evaluated properties and items match `dotnet msbuild -getProperty:... -getItem:...`;
  2. `project.assets.json` resolves the same package versions and assets as `dotnet restore`;
  3. the `bin/` file list matches; `deps.json` and `runtimeconfig.json` are equal as JSON;
  4. `dotnet bin/.../app.dll`, the apphost, and `dotnet test --no-build` work on `fsb` output.
- Corpus, in order of use: `../fsharp/tests/fsharp/core` and `conformance` (programs with expected
  output); snippets extracted from `tests/FSharp.Compiler.ComponentTests` (pass/fail and error
  baselines); open source projects without type providers (Fantomas, Argu, FsCheck, Paket) with their
  test suites; finally `FSharp.Compiler.Service` itself (446 files, ~230k lines) as the main benchmark,
  validated by running the reference test suite against the `fsb`-built compiler.

## 6. Milestones

| # | Milestone | Ref. size | Exit gate |
|---|---|---|---|
| M0 | Reference build, `oracle/`, `fsdiff`, corpus capture | tooling | expected results recorded for the corpus |
| M0.5 | **Spike:** TypedTree core types + a slice of `ConstraintSolver` in Blood | ~3k | go / no-go on the arena/id model, `fails` recovery, task stack depth, Blood build times |
| M1 | Foundations: ranges, diagnostics, `srgen`, option parsing, UTF-16, literal semantics | ~20k | option errors match; literal values match .NET |
| M2 | Lexer, `LexFilter`, `yaccgen`, parser, AST; parallel parsing | ~25k | token and AST dumps match on the whole corpus; same parse errors |
| M3 | ECMA-335 metadata reader; import of .NET assemblies | ~15k | every assembly in the reference pack imports; import dumps match |
| M4 | TypedTree, TcGlobals, unpickling `FSharp.Core` signature and optimization data | ~40k | `FSharp.Core` data round-trips through `fsb`'s reader and writer and `fsc` reads `fsb`'s output |
| M5 | Type checker, graph-scheduled within a project | ~70k | accept/reject and error numbers match on the corpus; typed-tree dumps match; same results at 1..24 threads |
| M6 | Release codegen: IlxGen, erasure, metadata writer, with the optimizer's required parts (inlining, SRTP witnesses, tail calls, state machines) | ~35k | corpus programs run identically; reflection shapes match; ILVerify clean |
| M7 | Optimizer to Release quality | ~13k | corpus benchmarks within 5% of reference-built runtime speed |
| M8 | `fsb build` without packages: project loading, MSBuild-subset evaluation, SDK defaults, output layout, whole-solution scheduler | new | multi-project corpus solutions build and run; evaluation and `bin/` checks pass (section 5) |
| M9 | Restore: NuGet client, resolution, asset selection, `project.assets.json` | new | open source corpus projects restore, build and pass their own tests with `fsb build` alone; solution build faster than `dotnet build -c Release` (section 7) |
| M10 | Debug builds: `-c Debug`, `--optimize-`, PDB, sequence points, local names | ~5k | debugger steps through corpus programs like a reference Debug build |
| M11 | `FSharp.Compiler.Service` and `FSharp.Core` built by `fsb build`; per-file result cache | — | reference test suites pass against the `fsb`-built compiler |

M8 and M9 depend only on M0/M1, so they can be built in parallel with M2–M7 by a separate person
or agent. Within a milestone, reference files port in parallel because each has its own tests.

## 7. Performance targets

Measure before optimising (`blood profile`, `--self-profile`). Baselines on this machine (24 cores,
60 GB): `dotnet build -c Release` with the reference compiler, sequential and with
`--parallelcompilation+`, on `FSharp.Compiler.Service` and on a multi-project solution.

- Measured end to end, including restore and output copying: `fsb build` against
  `dotnet build -c Release` from a clean tree and from a no-change rebuild.
- Respecting project dependencies and declaration order adds edges and may limit parallelism. That
  is accepted as long as total wall-clock time beats the reference.
- Targets, confirmed after M5: total Release build at least 2× faster than the sequential reference;
  faster than the reference's parallel mode; no stage that runs as a file-by-file chain; a no-change
  rebuild well under a second for `FSharp.Compiler.Service`.

## 8. Risks

| Risk | Mitigation |
|---|---|
| ~230k lines of dense F# semantics to port | port in compile order with per-file tests; spike first; agent-assisted translation with review of data-model changes |
| Acceptance drift in inference, overload resolution, SRTP | port these modules closely; typed-tree dumps compared with the oracle; ComponentTests error baselines |
| Hidden runtime differences (reflection shape, tail calls, float folding, init order of top-level values) | `fsdiff` reflection and run comparisons on every case; dedicated tests for file-level static initialization order |
| Parallel results differ from sequential | per-file stamps and diagnostics, conservative graph edges, thread-count matrix in CI |
| Blood is pre-alpha (no back-compat before 1.0) | toolchain pinned to 0.0.26; upgrade deliberately with `blood rewrite --to`; file Blood `pain` issues for gaps |
| MSBuild evaluation drift (real projects use more MSBuild than the subset) | refuse unsupported elements with a clear error; property/item oracle tests against `dotnet msbuild`; grow the subset from real corpus failures |
| NuGet resolution drift | compare `project.assets.json` with `dotnet restore` on every corpus project |
| Blood limits (no capturing stored closures, graph-shaped data, deep recursion) | arena/id model settled in M0.5 before bulk porting |
| Reference moves on | pin `7e0f39dd9e`; rebase deliberately by diffing reference commits against the port ledger |

## 9. Decisions

| Question | Decision |
|---|---|
| Parity bar | identical runtime behaviour (section 1), not identical bytes |
| Code location | `fluid-compiler/`; `fsharp/` is the read-only reference |
| Build order | one graph over projects and files; dependency and declaration order kept as semantics |
| Build configuration | Release first; Debug in M10 |
| F# Interactive, `#r "nuget:"` | not planned |
| Target framework | `net10.0` only |
| `dotnet build` | replaced by `fsb build` |
| MSBuild features outside the subset | print an error and stop; no fallback |
| Authenticated NuGet feeds | not planned |
| Blood toolchain | `0.0.26` |
