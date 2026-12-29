#nowarn "57"
module Oracle.Tokens

open System
open FSharp.Compiler.Text
open FSharp.Compiler.Tokenization
open Oracle.Json
open Oracle.Common

type TokenOptions =
    {
        File: string
        Defines: string list
        LangVersion: string option
        LexFilter: bool
        SkipTrivia: bool
        Json: bool
    }

let run (opts: TokenOptions) : int =
    let full = fullPath opts.File
    let source = readAllText full
    let sourceText = SourceText.ofString source
    let tokens = ResizeArray<FSharpToken>()
    let flags =
        let mutable f = FSharpLexerFlags.Compiling
        if opts.LexFilter then f <- f ||| FSharpLexerFlags.UseLexFilter
        if opts.SkipTrivia then f <- f ||| FSharpLexerFlags.SkipTrivia
        f
    FSharpLexer.Tokenize(
        sourceText,
        (fun t -> tokens.Add t),
        ?langVersion = opts.LangVersion,
        ?filePath = Some full,
        conditionalDefines = opts.Defines,
        flags = flags)
    let tokenText (r: range) =
        try sourceText.GetSubTextFromRange r
        with _ -> ""
    let tokenJ (t: FSharpToken) =
        let r = t.Range
        JObject [
            "kind", JString (t.Kind.ToString())
            "text", JString (tokenText r)
            "startLine", JInt (int64 r.StartLine)
            "startColumn", JInt (int64 (r.StartColumn + 1))
            "endLine", JInt (int64 r.EndLine)
            "endColumn", JInt (int64 (r.EndColumn + 1))
        ]
    if opts.Json then
        let output =
            JObject [
                "file", JString full
                "options", JObject [
                    "langVersion", (match opts.LangVersion with Some v -> JString v | None -> JNull)
                    "defines", JArray (opts.Defines |> List.map JString)
                    "lexFilter", JBool opts.LexFilter
                    "skipTrivia", JBool opts.SkipTrivia
                ]
                "tokens", JArray [ for t in tokens -> tokenJ t ]
            ]
        printfn "%s" (renderCompact output)
    else
        for t in tokens do
            let r = t.Range
            printfn "%s\t%s\t%s"
                (rangeToCompactText r)
                (t.Kind.ToString())
                (escapeLineText (tokenText r))
    0
