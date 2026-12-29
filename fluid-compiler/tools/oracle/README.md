# Oracle (test-only)

A standalone .NET 10 tool that wraps the reference `FSharp.Compiler.Service`
(from `../fsharp`, commit `7e0f39dd9e`) for differential testing and parity
inspections during milestone M0. It is test-only and is not referenced by
`workspace.blood`.

It is an F# project that references the **built** `FSharp.Compiler.Service.dll`
and `FSharp.Core.dll` from `../fsharp/artifacts/` (never NuGet FCS).

## Build

Requirements:

- .NET 10 SDK (`dotnet --version` >= 10.0.4xx)
- `../fsharp` built in `Release`, producing:
  - `../fsharp/artifacts/bin/FSharp.Compiler.Service/Release/netstandard2.0/FSharp.Compiler.Service.dll`
  - `../fsharp/artifacts/bin/FSharp.Core/Release/netstandard2.0/FSharp.Core.dll`

```sh
cd tools/oracle
dotnet build oracle.fsproj -c Release
```

The path to the reference repository is computed as
`$(MSBuildThisFileDirectory)../../../fsharp` and can be overridden with MSBuild
properties, so the project is not tied to one checkout location:

```sh
dotnet build oracle.fsproj -c Release \
  -p:ReferenceFSharpRoot=/path/to/fsharp \
  -p:FcsConfiguration=Release \
  -p:FSharpCompilerServiceDll=/path/to/FSharp.Compiler.Service.dll \
  -p:FSharpCoreDll=/path/to/FSharp.Core.dll
```

`NuGet.config` clears package sources for offline-friendly restores. The only
NuGet dependency is `System.Reflection.MetadataLoadContext` 10.0.0 (already in
the local global packages cache on this machine); `FSharp.Compiler.Service`,
`FSharp.Core` and `FSharp.DependencyManager.Nuget` are copied from the
reference artifacts (the last one is copied after build when present).

Run with either the built binary or `dotnet run`:

```sh
./bin/Release/net10.0/oracle --help
dotnet run --project oracle.fsproj -c Release -- tokens sample.fs
```

## Fixture corpus

`sample.fs`, `sample2.fs` and `sample.fsproj` form a small F# fixture with:

- attributes on types and union cases (`MarkAttribute`)
- records (`Point`, generic `Box<'T>`)
- a discriminated union (`Shape` with `Circle`, `Rect`, `Empty`)
- an enum (`Color`), classes (`Counter`, `MarkAttribute`), exception type and `exception` declaration
- a module of functions (pattern matching, recursion, literals, tuples/lists)
- a second file using declarations from the first

Compile it to an assembly with the reference `fsc` for `shape` checks (the
reference `fsc` is built for `net11.0` and lives beside the private SDK under
`../fsharp/.dotnet`):

```sh
REFPACK=$(ls -d ../fsharp/.dotnet/packs/Microsoft.NETCore.App.Ref/*/ref/net11.0 | sort -V | tail -1)
FSCORE=../fsharp/artifacts/bin/FSharp.Core/Release/net10.0/FSharp.Core.dll
../fsharp/.dotnet/dotnet ../fsharp/artifacts/bin/fsc/Release/net11.0/fsc.dll \
  --nologo --target:library --targetprofile:netcore --noframework --optimize+ \
  --nocopyfsharpcore -o:sample.dll -r:"$FSCORE" \
  $(for f in "$REFPACK"/*.dll; do printf -- '-r:%s ' "$f"; done) \
  sample.fs sample2.fs
```

## Commands

General conventions:

- Output is deterministic. `--json` emits compact JSON; without it each
  command uses its documented human-readable format (or pretty JSON for `ast`
  and `typedtree`).
- Positions are **1-based line and 1-based column**, and end positions are
  exclusive. FCS ranges (whose columns are 0-based) are converted on output.
- Paths are resolved to absolute paths.
- Options accept both `--name:value` and `--name=value` (and `--name value` for
  value options). `--help`/`-h` is available on every command.
- Diagnostics are written to stderr as human-readable lines and are also
  embedded in JSON output for `ast` and `typedtree`. Exit code is `1` when any
  diagnostic has error severity (useful for error parity tests); lexer errors
  are not emitted by `FSharpLexer.Tokenize` in this version. CLI/usage errors
  exit `2`; success exits `0`.

### `tokens <file.fs>`

Tokenizes with the FCS lexer (`FSharpLexer.Tokenize`) using the reference
build's `FSharpTokenKind`.

Options:

| Option | Meaning |
|---|---|
| `--json` | JSON object: `{ file, options, tokens: [{kind, text, startLine, startColumn, endLine, endColumn}] }` |
| `--define:SYMBOL` | Conditional compilation symbol (repeatable) |
| `--langversion:X` | F# language version (e.g. `preview`, `latestmajor`, `9.0`) |
| `--lexfilter` | Add `FSharpLexerFlags.UseLexFilter` (adds offside/block tokens) |
| `--skip-trivia` | Add `FSharpLexerFlags.SkipTrivia` (drop whitespace/comments) |

Default flags are `FSharpLexerFlags.Compiling`: raw tokens including trivia,
without the lex filter. Default text output is one token per line:

```
startLine:startCol-endLine:endCol<TAB>Kind<TAB>escaped-text
```

`\t`, `\r`, `\n`, `\\` and control characters in the text are escaped.

Example:

```sh
./bin/Release/net10.0/oracle tokens sample.fs | head
./bin/Release/net10.0/oracle tokens sample.fs --json > /tmp/tokens.json
```

### `ast <file.fs>`

Parses with `FSharpChecker.ParseFile` and dumps the untyped `ParsedInput` syntax
tree.

Options:

| Option | Meaning |
|---|---|
| `--json` | Compact JSON (default is pretty JSON) |
| `--define:SYMBOL` | Conditional compilation symbol (repeatable) |
| `--langversion:X` | F# language version |

Output JSON:

```json
{
  "file": "/abs/file.fs",
  "options": { "langVersion": "...", "defines": ["COMPILED"], "isExe": false },
  "diagnostics": [ /* {severity,number,numberText,subcategory,message,range} */ ],
  "ast": { /* normalized ParsedInput */ }
}
```

The AST is normalized via F# reflection over the public
`FSharp.Compiler.Syntax` tree:

- unions: `{ "case": "CaseName", "fields": { "fieldName": value, ... } }`
  (duplicate/unnamed compiled field names are disambiguated with `#2`, ...)
- records: `{ "record": "TypeName", "fields": { ... } }`
- tuples/arrays/sets/lists: JSON arrays (F# `option.None` is `null`)
- ranges: `{ "file", "startLine", "startColumn", "endLine", "endColumn" }`
- `Ident`: `{ "ident": text, "range": ... }`
- `PreXmlDoc`: `{ "xmlDoc": [lines], "range": ... }`
- primitives as JSON values; decimals as invariant strings; unknown classes as
  strings via `ToString()`

Example:

```sh
./bin/Release/net10.0/oracle ast sample.fs > /tmp/ast.json
./bin/Release/net10.0/oracle ast sample.fs --define:DEBUG --langversion:preview --json
```

### `typedtree <project.fsproj | file1.fs file2.fs ...>`

Typechecks a simple `.fsproj` or an ordered list of source files using
`FSharpChecker.Create(keepAssemblyContents = true)` and
`ParseAndCheckProject`, then dumps the assembly signature plus implementation
declarations and expressions from the public `FSharp.Compiler.Symbols` APIs.

Options:

| Option | Meaning |
|---|---|
| `--json` | Compact JSON (default is pretty JSON) |
| `--ref:PATH` / `--reference:PATH` | Additional reference assembly or directory of DLLs (repeatable) |
| `--define:SYMBOL` | Conditional compilation symbol (repeatable) |
| `--langversion:X` | F# language version |
| `--target:KIND` | `library` (default), `exe`, or `winexe` |
| `--optimize+` / `--optimize-` | Set the fsc optimize flag (default: project `Optimize`, else `--optimize+`) |
| `--optimized` | Dump `GetOptimizedAssemblyContents()` instead of checked `AssemblyContents` |
| `--noframework` | Do not add .NET framework reference assemblies |
| `--framework-ref-dir:DIR` | Use `DIR` (a ref-pack `ref/netX.Y` directory) instead of auto-discovery |
| `--fsharpcore:PATH` | Override `FSharp.Core.dll` (default: next to the oracle binary) |
| `--fsc-arg:ARG` | Append a raw fsc command-line argument (repeatable) |

Output JSON:

```json
{
  "projectFile": "/abs/sample.fsproj",
  "sourceFiles": ["/abs/sample.fs", "/abs/sample2.fs"],
  "options": {
    "target": "library", "optimize": true, "langVersion": null,
    "defines": ["NET", "..."], "references": ["/abs/..."],
    "contents": "checked" // or "optimized"
  },
  "diagnostics": [ /* same shape as ast */ ],
  "signature": { "attributes": [ /* ... */ ], "entities": [ /* ... */ ] },
  "implementationFiles": [
    {
      "fileName": "/abs/sample.fs",
      "qualifiedName": "Sample",
      "isScript": false,
      "hasExplicitEntryPoint": false,
      "declarations": [
        {
          "kind": "Entity",
          "entity": { /* entity header */ },
          "declarations": [
            {
              "kind": "MemberOrFunctionOrValue",
              "value": { /* value/member symbol */ },
              "curriedArgs": [[ /* value refs */ ]],
              "body": { /* normalized FSharpExpr */ }
            },
            { "kind": "InitAction", "body": { /* FSharpExpr */ } }
          ]
        }
      ]
    }
  ]
}
```

Symbol objects contain names, accessibility, attributes, flags, declaration
location, generic parameters and structured types. Types are an object with
`display`, `typeDefinition`, `genericArguments` (recursively normalized), and
kind flags (`isFunctionType`, `isTupleType`, `isArrayType`,
`isGenericParameter`, etc.). Expressions are objects with `kind`, `range`,
`type` plus kind-specific fields (`Lambda`, `Let`, `LetRec`, `IfThenElse`,
`Call` (with `witnessArgs` and `args`), `Const`, `Value`, `DecisionTree`,
`DecisionTreeSuccess`, `NewUnionCase`, `UnionCaseGet`, `UnionCaseTest`,
`FSharpFieldGet`, `FastIntegerForLoop`, `TryWith`, `TryFinally`, `ObjectExpr`,
`TraitCall`, `WitnessArg`, ...), using the `FSharpExprPatterns` active patterns.
Field/union-case references inside expressions are compact (formatted
attribute strings + field info); full field/case metadata is in the entity and
signature sections.

Determinism note: symbol collections that FCS may expose in hash-dependent
order (entity members, nested entities, fields, union cases, attributes,
declared interfaces, signature entities) are sorted by stable keys/ranges
before emission. Declaration order inside an implementation file is preserved.

Options construction:

- For source file inputs, argv is built with `--simpleresolution
  --noframework --targetprofile:netcore --target:... --optimize...`, user
  defines/langversion/extra args, `-r:` for references, then the source files.
- Default references: all `*.dll` from the SDK's
  `Microsoft.NETCore.App.Ref/<runtime major>.x/ref/net<major>.0` ref pack
  (discovered from the runtime location, or `--framework-ref-dir`), plus
  `FSharp.Core.dll` next to the oracle, plus explicit/project references.
  Duplicate simple assembly names are resolved in priority order: project
  references, explicit `--ref`, FSharp.Core, framework refs.
- `.fsproj` support is intentionally small and meant for the fixture/test
  projects: it evaluates `PropertyGroup`s with simple `==`/`!=`/`Exists`
  conditions, ordered `Compile` items (including simple `*`/`**` globs and
  `Remove`), `Reference` (`HintPath` or resolvable include), prebuilt
  `ProjectReference` outputs under `bin/` (Release/Debug), `DefineConstants`,
  `LangVersion`, `Optimize`, `OutputType`, `OtherFlags`, `NoWarn`,
  `TreatWarningsAsErrors`, and adds minimal net10 SDK-style defines (`NET`,
  `NETCOREAPP`, `NET10_0`, `NET10_0_OR_GREATER`, `TRACE`, `RELEASE`/`DEBUG`).
  It does not evaluate imports, `Directory.Build.props`, NuGet packages,
  multi-targeting, generated files, or targets; `.sln`/`.slnx` are rejected.

Limitations (public FCS API): the expression tree is FCS's checked and reduced
`FSharpExpr`/`FSharpExprPatterns` view, not the compiler-internal raw TAST.
Pattern matching is lowered to decision trees, computation expressions and
other sugar are expanded, and compiler-generated augmentation members (e.g.
`CompareTo`, `Equals`, `GetHashCode`) are included as declarations. `--optimized`
switches to `GetOptimizedAssemblyContents()`. There is no reflection into
internal typed-tree types.

### `shape <assembly.dll>`

Metadata-only reflection dump using `System.Reflection.MetadataLoadContext`
(no code is loaded or executed). Works on F#-compiled assemblies and plain .NET
assemblies.

Options:

| Option | Meaning |
|---|---|
| `--json` | Emit compact JSON instead of deterministic text |
| `--ref:PATH` / `--reference:PATH` | Extra probe assembly or directory of assemblies (repeatable) |
| `--core:NAME` | Core assembly name for `MetadataLoadContext` (default `System.Private.CoreLib`) |

Probing adds the target directory, extra paths, the oracle output directory,
the running shared runtime directory, and the framework ref pack; one file per
simple assembly name is selected in that priority order.

Output includes, sorted deterministically:

- assembly name/version, assembly custom attributes, `loaderErrors`
- all types (public, internal and nested/compiler-generated), sorted by full
  name:
  - `visibility`, `kind` (`class`, `struct`, `interface`, `enum`, `delegate`),
    `fsharpKind` derived from `CompilationMapping` (`record`, `union`,
    `exception`, `module`, `class`, ...), abstract/sealed/nested flags,
    declaring type, base type, sorted interfaces, generic parameters
    (position, attributes/names, constraints, attributes)
  - decoded `compilationMapping` data: raw kind, kind name (e.g.
    `SumType|NonPublicRepresentation`), source construct name, non-public flag,
    `sequenceNumber`, `variantNumber`, `resourceName`, `typeDefinitions`
  - decoded `compilationRepresentation` flags/names
  - all fields (type, visibility, static/initonly/literal/notserialized,
    constant value, attributes, mapping/repr, visibility) sorted by name/type
  - all properties (accessors, indexer params, attributes, mapping/repr)
  - all methods and constructors (return type, parameters with defaults and
    attributes, generic parameters, return attributes, flags, attributes,
    mapping/repr)
  - all events (handler type, add/remove accessors, attributes, mapping)
  - nested type names, and `fsharpFields`: every field/property carrying
    `CompilationMapping(Field)` with variant/sequence numbers, owner kind and
    attributes (covers records, exception fields, union case fields)
  - `unionCases`: decoded for union types from the nested `Tags` enum (or the
    static `CompilationMapping(UnionCase)` maker methods), with case name,
    sequence number, nested case type, maker member (`NewCase` / `get_Case`),
    ordered fields, attributes and mapping
- custom attribute data is read with `CustomAttributeData` (constructor args,
  named field/property args, type/enum/array values) without instantiating
  attributes; attributes are sorted by canonical rendering

Example assertions on the fixture:

- `OracleSample.Point` has `fsharpKind="record"`, attributes
  `CompilationMappingAttribute` and `MarkAttribute`, fields `X@`/`Y@`, and
  `fsharpFields` `X`,`Y`
- `OracleSample.Shape` has `fsharpKind="union"` and union cases `Circle`
  (`radius`), `Rect` (`width`,`height`), `Empty`, with case attributes including
  `MarkAttribute` for `Circle`/`Rect`
- `OracleSample.SampleException` has `fsharpKind="exception"` and
  `fsharpFields` `code`,`detail`
- internal compiler-generated types are present and `loaderErrors` is empty

Text output is line-oriented and deterministic (same JSON-visible data in a
readable form):

```sh
./bin/Release/net10.0/oracle shape sample.dll
./bin/Release/net10.0/oracle shape sample.dll --json > /tmp/shape.json
./bin/Release/net10.0/oracle shape /path/to/plain-net-assembly.dll --json
```

### Not implemented

The optional `value` / `printf "%A"` sample command is not implemented; `shape`
is the reflection gate for M0. `shape` never executes assembly code.

## Verification summary commands

```sh
cd tools/oracle
dotnet build oracle.fsproj -c Release

# Tokenizer, AST, typed tree (with fixture compiled above as sample.dll)
./bin/Release/net10.0/oracle tokens sample.fs | head
./bin/Release/net10.0/oracle tokens sample.fs --json > /tmp/tokens.json
./bin/Release/net10.0/oracle ast sample.fs > /tmp/ast.json
./bin/Release/net10.0/oracle typedtree sample.fsproj > /tmp/typedtree.json
./bin/Release/net10.0/oracle typedtree sample.fsproj --optimized --json > /tmp/typedtree-opt.json
./bin/Release/net10.0/oracle typedtree sample.fs sample2.fs --json > /tmp/typedtree-files.json
./bin/Release/net10.0/oracle shape sample.dll > /tmp/shape.txt
./bin/Release/net10.0/oracle shape sample.dll --json > /tmp/shape.json
./bin/Release/net10.0/oracle shape /usr/share/dotnet/shared/Microsoft.NETCore.App/10.0.16/System.Linq.dll --json > /tmp/shape-linq.json
```

Determinism was verified by running `tokens --json`, `ast`, `typedtree
sample.fsproj --json`, and `shape`/`shape --json` twice each in separate
processes and comparing SHA-256 hashes (all equal). Error paths were verified
with a malformed AST input and with `typedtree sample2.fs` alone (exit 1 plus
diagnostics).
