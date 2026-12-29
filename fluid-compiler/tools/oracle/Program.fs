module Oracle.Program

open System
open FSharp.Compiler.CodeAnalysis
open Oracle.Common
open Oracle.Json

let usage =
    """oracle - test-only FSharp.Compiler.Service oracle for M0

Usage:
  oracle <command> [options] <args>

Commands:
  tokens <file.fs>                 Tokenize with the FCS lexer.
  ast <file.fs>                    Parse and dump the untyped FCS syntax tree.
  typedtree <project-or-files>...  Typecheck a .fsproj or an ordered file list.
  shape <assembly.dll>             Reflection metadata shape of an assembly.
  il <assembly.dll>                Raw IL metadata dump (Blood IL JSON schema).
  help [command]                   Show help (also: --help, -h).

Common options:
  --json            Emit compact JSON instead of the default human-readable output.
  --define:SYMBOL   Add a conditional compilation symbol (repeatable).
  --langversion:X   Set the F# language version (e.g. preview, latest, 9.0).
  --help, -h        Show help for the command.

Run 'oracle help <command>' for command-specific options.
"""

let tokensHelp =
    """Usage: oracle tokens [options] <file.fs>

Options:
  --json                Emit JSON: { file, options, tokens: [{kind,text,startLine,startColumn,endLine,endColumn}] }
  --define:SYMBOL       Conditional compilation symbol (repeatable).
  --langversion:X       Language version.
  --lexfilter           Use the FCS lex filter (adds offside/block tokens).
  --skip-trivia         Skip whitespace/comments via FSharpLexerFlags.SkipTrivia.
  --help, -h            Show this help.

Default output: one token per line: startLine:startCol-endLine:endCol<TAB>kind<TAB>escaped-text
Lines/columns are 1-based; end positions are exclusive.
"""

let astHelp =
    """Usage: oracle ast [options] <file.fs>

Options:
  --json                Emit compact JSON (default is pretty JSON).
  --define:SYMBOL       Conditional compilation symbol (repeatable).
  --langversion:X       Language version.
  --help, -h            Show this help.

Output is a normalized JSON representation of the FCS ParsedInput syntax tree:
{ file, options, diagnostics, ast }. Ranges are represented as
{ file, startLine, startColumn, endLine, endColumn } (1-based, end exclusive).
F# unions are { case, fields }, records are { record, fields }, tuples are arrays.
"""

let typedTreeHelp =
    """Usage: oracle typedtree [options] <project.fsproj | file1.fs file2.fs ...>

Inputs (positional):
  A single .fsproj (simple MSBuild evaluation) or an ordered list of source files.
  .sln/.slnx are not supported.

Options:
  --json                Emit compact JSON (default is pretty JSON).
  --ref:PATH            Additional reference assembly or directory of DLLs (repeatable; alias --reference).
  --define:SYMBOL       Conditional compilation symbol (repeatable).
  --langversion:X       Language version.
  --target:KIND         library (default), exe, or winexe.
  --optimize+           Enable optimization flag passed to FCS.
  --optimize-           Disable optimization flag passed to FCS.
  --optimized           Dump GetOptimizedAssemblyContents() instead of checked AssemblyContents.
  --noframework         Do not add the .NET framework reference assemblies.
  --framework-ref-dir:D Use D (a ref-pack directory) for framework references.
  --fsharpcore:PATH     Override the FSharp.Core.dll path.
  --fsc-arg:ARG         Append a raw fsc command-line argument (repeatable).
  --help, -h            Show this help.

Output JSON contains projectFile, sourceFiles, options, diagnostics, signature and
implementationFiles (checked declarations with values, types, expressions and ranges).
"""

let shapeHelp =
    """Usage: oracle shape [options] <assembly.dll>

Options:
  --json                Emit compact JSON (default is deterministic text).
  --ref:PATH            Additional probe assembly or directory (repeatable; alias --reference).
  --core:NAME           Core assembly name for MetadataLoadContext (default System.Private.CoreLib).
  --help, -h            Show this help.

Loads the assembly metadata-only via System.Reflection.MetadataLoadContext and dumps all
types (public and internal), nested types, members, fields, events, generic parameters,
custom attributes, CompilationMapping/CompilationRepresentation data, and decoded
F# union cases / record and exception fields. All collections are deterministically sorted.
"""

let ilHelp =
    """Usage: oracle il [options] <assembly.dll>

Options:
  --json                Emit compact JSON (default is pretty JSON).
  --help, -h            Show this help.

Reads .NET assembly metadata via FSharp.Compiler.AbstractIL.ILBinaryReader in metadata-only
mode and emits JSON matching the Blood IL dump schema: { module, assembly_refs }.
"""

let private error (msg: string) : int =
    eprintfn "error: %s" msg
    2

let private parseCommon (specs: (string * ArgKind) list) (args: string list) =
    parseArgs specs args

let runTokens (args: string list) : int =
    let specs = [
        "--json", Flag
        "--define", Value
        "--langversion", Value
        "--lexfilter", Flag
        "--skip-trivia", Flag
    ]
    match parseCommon specs args with
    | Error e -> error e
    | Ok parsed when parsed.HasFlag "--help" || parsed.HasFlag "-h" ->
        printf "%s" tokensHelp; 0
    | Ok parsed ->
        match parsed.Positional with
        | [file] ->
            let opts : Oracle.Tokens.TokenOptions = {
                File = file
                Defines = parsed.ValuesOf "--define"
                LangVersion = parsed.ValueOf "--langversion"
                LexFilter = parsed.HasFlag "--lexfilter"
                SkipTrivia = parsed.HasFlag "--skip-trivia"
                Json = parsed.HasFlag "--json"
            }
            Oracle.Tokens.run opts
        | _ -> error "tokens expects exactly one file argument"

let runAst (args: string list) : int =
    let specs = [
        "--json", Flag
        "--define", Value
        "--langversion", Value
    ]
    match parseCommon specs args with
    | Error e -> error e
    | Ok parsed when parsed.HasFlag "--help" || parsed.HasFlag "-h" ->
        printf "%s" astHelp; 0
    | Ok parsed ->
        match parsed.Positional with
        | [file] ->
            let opts : Oracle.Ast.AstOptions = {
                File = file
                Defines = parsed.ValuesOf "--define"
                LangVersion = parsed.ValueOf "--langversion"
                Json = parsed.HasFlag "--json"
            }
            let checker = FSharpChecker.Create()
            Oracle.Ast.run checker opts
        | _ -> error "ast expects exactly one file argument"

let runTypedTree (args: string list) : int =
    let specs = [
        "--json", Flag
        "--ref", Value
        "--reference", Value
        "--define", Value
        "--langversion", Value
        "--target", Value
        "--optimize+", Flag
        "--optimize-", Flag
        "--optimized", Flag
        "--noframework", Flag
        "--framework-ref-dir", Value
        "--fsharpcore", Value
        "--fsc-arg", Value
    ]
    match parseCommon specs args with
    | Error e -> error e
    | Ok parsed when parsed.HasFlag "--help" || parsed.HasFlag "-h" ->
        printf "%s" typedTreeHelp; 0
    | Ok parsed ->
        if parsed.HasFlag "--optimize+" && parsed.HasFlag "--optimize-" then
            error "cannot pass both --optimize+ and --optimize-"
        else
            let optimize =
                if parsed.HasFlag "--optimize+" then Some true
                elif parsed.HasFlag "--optimize-" then Some false
                else None
            let targetOpt = parsed.ValueOf "--target"
            let target =
                match targetOpt with
                | None -> None
                | Some t when t = "library" || t = "exe" || t = "winexe" -> Some t
                | Some t -> failwithf "unsupported --target value '%s' (expected library, exe or winexe)" t
            let opts : Oracle.TypedTree.TypedTreeOptions = {
                Inputs = parsed.Positional
                Refs = (parsed.ValuesOf "--ref") @ (parsed.ValuesOf "--reference")
                Defines = parsed.ValuesOf "--define"
                LangVersion = parsed.ValueOf "--langversion"
                Target = target
                Optimize = optimize
                OptimizedDump = parsed.HasFlag "--optimized"
                NoFramework = parsed.HasFlag "--noframework"
                FrameworkRefDir = parsed.ValueOf "--framework-ref-dir"
                FSharpCore = parsed.ValueOf "--fsharpcore"
                ExtraFscArgs = parsed.ValuesOf "--fsc-arg"
                Json = parsed.HasFlag "--json"
            }
            Oracle.TypedTree.run opts

let runShape (args: string list) : int =
    let specs = [
        "--json", Flag
        "--ref", Value
        "--reference", Value
        "--core", Value
    ]
    match parseCommon specs args with
    | Error e -> error e
    | Ok parsed when parsed.HasFlag "--help" || parsed.HasFlag "-h" ->
        printf "%s" shapeHelp; 0
    | Ok parsed ->
        match parsed.Positional with
        | [assemblyPath] ->
            let shape =
                Oracle.Shape.loadAssemblyShape
                    assemblyPath
                    ((parsed.ValuesOf "--ref") @ (parsed.ValuesOf "--reference"))
                    (parsed.ValueOf "--core")
            if parsed.HasFlag "--json" then
                printfn "%s" (renderCompact (Oracle.Shape.assemblyToJ shape))
            else
                printf "%s" (Oracle.Shape.assemblyToText shape)
            for e in shape.LoaderErrors do
                eprintfn "warning: loader error: %s" e
            0
        | _ -> error "shape expects exactly one assembly path"

let runIl (args: string list) : int =
    let specs = [
        "--json", Flag
    ]
    match parseCommon specs args with
    | Error e -> error e
    | Ok parsed when parsed.HasFlag "--help" || parsed.HasFlag "-h" ->
        printf "%s" ilHelp; 0
    | Ok parsed ->
        match parsed.Positional with
        | [assemblyPath] ->
            let j = Oracle.Il.dumpAssembly assemblyPath
            if parsed.HasFlag "--json" then
                printfn "%s" (renderCompact j)
            else
                printf "%s" (renderPretty j)
            0
        | _ -> error "il expects exactly one assembly path"

let dispatch (argv: string list) : int =
    match argv with
    | [] ->
        eprintf "%s" usage
        2
    | ("--help" | "-h" | "help") :: rest ->
        match rest with
        | "tokens" :: _ -> printf "%s" tokensHelp
        | "ast" :: _ -> printf "%s" astHelp
        | "typedtree" :: _ -> printf "%s" typedTreeHelp
        | "shape" :: _ -> printf "%s" shapeHelp
        | "il" :: _ -> printf "%s" ilHelp
        | _ -> printf "%s" usage
        0
    | "tokens" :: rest -> runTokens rest
    | "ast" :: rest -> runAst rest
    | "typedtree" :: rest -> runTypedTree rest
    | "shape" :: rest -> runShape rest
    | "il" :: rest -> runIl rest
    | cmd :: _ ->
        eprintfn "error: unknown command '%s'" cmd
        eprintf "%s" usage
        2

[<EntryPoint>]
let main argv =
    try
        dispatch (List.ofArray argv)
    with ex ->
        eprintfn "error: %s" ex.Message
        if not (String.IsNullOrEmpty(Environment.GetEnvironmentVariable "ORACLE_DEBUG")) then
            eprintfn "%O" ex
        2
