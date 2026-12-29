module Oracle.Ast

open System
open System.IO
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text
open Oracle.Json
open Oracle.Common
open Oracle.GenericDump

type AstOptions =
    {
        File: string
        Defines: string list
        LangVersion: string option
        Json: bool
    }

let run (checker: FSharpChecker) (opts: AstOptions) : int =
    let full = fullPath opts.File
    let source = readAllText full
    let argv =
        [
            yield "--targetprofile:netcore"
            yield "--target:library"
            for d in opts.Defines do yield "--define:" + d
            match opts.LangVersion with Some v -> yield "--langversion:" + v | None -> ()
        ]
    let parsingOptions, optionDiags = checker.GetParsingOptionsFromCommandLineArgs([ full ], argv)
    let sourceText = SourceText.ofString source
    let parseResults = checker.ParseFile(full, sourceText, parsingOptions) |> Async.RunSynchronously
    let diags = Array.append (List.toArray optionDiags) parseResults.Diagnostics
    for d in diags do
        eprintfn "%s" (diagToText d)
    let astJ = valueToJ 0 (box parseResults.ParseTree)
    let output =
        JObject [
            "file", JString full
            "options", JObject [
                "langVersion", JString parsingOptions.LangVersionText
                "defines", JArray (parsingOptions.ConditionalDefines |> List.map JString)
                "isExe", JBool parsingOptions.IsExe
            ]
            "diagnostics", JArray (diags |> Array.toList |> List.map diagToJ)
            "ast", astJ
        ]
    if opts.Json then printfn "%s" (renderCompact output)
    else printf "%s" (renderPretty output)
    if hasErrors diags then 1 else 0
