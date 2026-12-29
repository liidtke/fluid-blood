module Oracle.Common

open System
open System.Globalization
open System.IO
open System.Text
open FSharp.Compiler.Text
open FSharp.Compiler.Diagnostics
open Oracle.Json

// ---------------------------------------------------------------------------
// Ranges and diagnostics
// ---------------------------------------------------------------------------

/// FCS positions are 1-based line and 0-based column. We expose 1-based columns
/// everywhere in the oracle output (end column is exclusive).
let posToJ (p: pos) : J =
    JObject [
        "line", JInt (int64 p.Line)
        "column", JInt (int64 (p.Column + 1))
    ]

let rangeToJ (r: range) : J =
    JObject [
        "file", JString r.FileName
        "startLine", JInt (int64 r.StartLine)
        "startColumn", JInt (int64 (r.StartColumn + 1))
        "endLine", JInt (int64 r.EndLine)
        "endColumn", JInt (int64 (r.EndColumn + 1))
    ]

let rangeToCompactText (r: range) : string =
    sprintf "%d:%d-%d:%d" r.StartLine (r.StartColumn + 1) r.EndLine (r.EndColumn + 1)

let rangeToTextWithFile (r: range) : string =
    sprintf "%s:%d:%d-%d:%d" r.FileName r.StartLine (r.StartColumn + 1) r.EndLine (r.EndColumn + 1)

let severityText (s: FSharpDiagnosticSeverity) : string =
    match s with
    | FSharpDiagnosticSeverity.Error -> "error"
    | FSharpDiagnosticSeverity.Warning -> "warning"
    | FSharpDiagnosticSeverity.Info -> "info"
    | FSharpDiagnosticSeverity.Hidden -> "hidden"

let diagToJ (d: FSharpDiagnostic) : J =
    JObject [
        "severity", JString (severityText d.Severity)
        "number", JInt (int64 d.ErrorNumber)
        "numberText", JString d.ErrorNumberText
        "subcategory", JString d.Subcategory
        "message", JString d.Message
        "range", rangeToJ d.Range
    ]

let diagToText (d: FSharpDiagnostic) : string =
    let r = d.Range
    sprintf "%s: %s %s: %s"
        (rangeToTextWithFile r)
        (severityText d.Severity)
        d.ErrorNumberText
        (d.Message.Replace('\r', ' ').Replace('\n', ' '))

let hasErrors (diags: FSharpDiagnostic seq) : bool =
    diags |> Seq.exists (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

// ---------------------------------------------------------------------------
// Text escaping for line-oriented output
// ---------------------------------------------------------------------------

let escapeLineText (s: string) : string =
    let sb = StringBuilder(s.Length + 8)
    for c in s do
        match c with
        | '\\' -> sb.Append("\\\\") |> ignore
        | '\n' -> sb.Append("\\n") |> ignore
        | '\r' -> sb.Append("\\r") |> ignore
        | '\t' -> sb.Append("\\t") |> ignore
        | c when int c < 0x20 || int c = 0x7f ->
            sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", int c) |> ignore
        | c -> sb.Append(c) |> ignore
    sb.ToString()

// ---------------------------------------------------------------------------
// Small argument parser
// ---------------------------------------------------------------------------

type ArgKind =
    | Flag
    | Value

type ParsedArgs =
    {
        Positional: string list
        Values: (string * string) list
        Flags: Set<string>
    }

    member x.HasFlag(name: string) = x.Flags.Contains name
    member x.ValuesOf(name: string) = x.Values |> List.filter (fun (k, _) -> k = name) |> List.map snd
    member x.ValueOf(name: string) = x.Values |> List.tryPick (fun (k, v) -> if k = name then Some v else None)

let parseArgs (specs: (string * ArgKind) list) (args: string list) : Result<ParsedArgs, string> =
    let specMap =
        specs @ [ "--help", Flag; "-h", Flag ]
        |> Map.ofList
    let positional = ResizeArray<string>()
    let values = ResizeArray<string * string>()
    let flags = ResizeArray<string>()
    let rec loop (args: string list) =
        match args with
        | [] -> Ok ()
        | arg :: rest when arg.StartsWith("--", StringComparison.Ordinal) || arg = "-h" ->
            let sepIdx = arg.IndexOfAny([| ':'; '=' |])
            let (key, inlineValue) =
                if sepIdx > 0 then arg.Substring(0, sepIdx), Some(arg.Substring(sepIdx + 1))
                else arg, None
            match Map.tryFind key specMap with
            | None -> Error (sprintf "unknown option '%s'" key)
            | Some Flag ->
                match inlineValue with
                | Some _ -> Error (sprintf "option '%s' does not take a value" key)
                | None ->
                    flags.Add key
                    loop rest
            | Some Value ->
                match inlineValue with
                | Some v ->
                    values.Add(key, v)
                    loop rest
                | None ->
                    match rest with
                    | [] -> Error (sprintf "option '%s' requires a value" key)
                    | v :: rest2 ->
                        values.Add(key, v)
                        loop rest2
        | arg :: rest ->
            positional.Add arg
            loop rest
    match loop args with
    | Error e -> Error e
    | Ok () ->
        Ok { Positional = List.ofSeq positional; Values = List.ofSeq values; Flags = Set.ofSeq flags }

// ---------------------------------------------------------------------------
// Framework references and paths
// ---------------------------------------------------------------------------

let private tryParseVersion (s: string) =
    match Version.TryParse(s) with
    | true, v -> Some v
    | _ -> None

/// Locate the Microsoft.NETCore.App.Ref ref pack matching the running runtime.
let findFrameworkRefDir () : string option =
    let runtimeDir = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory()
    let runtimeMajor = Environment.Version.Major
    let dotnetRoot = Path.GetFullPath(Path.Combine(runtimeDir, "..", "..", ".."))
    let packsDir = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref")
    if Directory.Exists packsDir then
        let candidates =
            Directory.GetDirectories(packsDir)
            |> Array.choose (fun versionDir ->
                let refRoot = Path.Combine(versionDir, "ref")
                if not (Directory.Exists refRoot) then None
                else
                    let tfm =
                        Directory.GetDirectories(refRoot)
                        |> Array.tryFind (fun d ->
                            let n = Path.GetFileName d
                            n.StartsWith(sprintf "net%d." runtimeMajor, StringComparison.Ordinal)
                            || n = sprintf "net%d.0" runtimeMajor)
                    match tfm with
                    | Some tfm -> Some(versionDir, tfm)
                    | None -> None)
            |> Array.sortBy (fun (versionDir, _) ->
                match tryParseVersion (Path.GetFileName versionDir) with
                | Some v -> v
                | None -> Version(0, 0))
        match candidates with
        | [||] -> None
        | arr -> Some (snd arr[arr.Length - 1])
    else
        None

let getFrameworkRefs () : string list =
    match findFrameworkRefDir () with
    | Some dir ->
        Directory.GetFiles(dir, "*.dll")
        |> Array.sortWith (fun a b -> String.CompareOrdinal(Path.GetFileName a, Path.GetFileName b))
        |> Array.toList
    | None ->
        // Fallback: implementation assemblies from the shared runtime directory.
        let runtimeDir = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory()
        if Directory.Exists runtimeDir then
            Directory.GetFiles(runtimeDir, "*.dll")
            |> Array.sortWith (fun a b -> String.CompareOrdinal(Path.GetFileName a, Path.GetFileName b))
            |> Array.toList
        else []

let expandRefPath (path: string) : string list =
    let full = Path.GetFullPath path
    if Directory.Exists full then
        Directory.GetFiles(full, "*.dll")
        |> Array.sortWith (fun a b -> String.CompareOrdinal(Path.GetFileName a, Path.GetFileName b))
        |> Array.toList
    elif File.Exists full then
        [ full ]
    else
        failwithf "reference path not found: %s" path

let findFSharpCore (overridePath: string option) : string =
    let candidates =
        match overridePath with
        | Some p -> [ Path.GetFullPath p ]
        | None ->
            let fcsDir =
                match Path.GetDirectoryName(typeof<FSharp.Compiler.CodeAnalysis.FSharpChecker>.Assembly.Location) with
                | null -> ""
                | d -> d
            [ Path.Combine(AppContext.BaseDirectory, "FSharp.Core.dll")
              Path.Combine(fcsDir, "FSharp.Core.dll") ]
    match candidates |> List.tryFind File.Exists with
    | Some p -> Path.GetFullPath p
    | None ->
        failwithf "FSharp.Core.dll not found next to oracle (looked in: %s). Use --fsharpcore:path." (String.Join(", ", candidates))

let readAllText (path: string) : string =
    let full = Path.GetFullPath path
    if not (File.Exists full) then failwithf "file not found: %s" path
    File.ReadAllText(full)

let fullPath (p: string) = Path.GetFullPath p
