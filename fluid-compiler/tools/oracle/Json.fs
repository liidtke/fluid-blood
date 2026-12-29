module Oracle.Json

open System
open System.Globalization
open System.Text

/// Minimal deterministic JSON model.
type J =
    | JNull
    | JBool of bool
    | JInt of int64
    | JFloat of double
    | JString of string
    | JArray of J list
    | JObject of (string * J) list

let escapeString (s: string) : string =
    let sb = StringBuilder(s.Length + 2)
    sb.Append('"') |> ignore
    for c in s do
        match c with
        | '"' -> sb.Append("\\\"") |> ignore
        | '\\' -> sb.Append("\\\\") |> ignore
        | '\b' -> sb.Append("\\b") |> ignore
        | '\f' -> sb.Append("\\f") |> ignore
        | '\n' -> sb.Append("\\n") |> ignore
        | '\r' -> sb.Append("\\r") |> ignore
        | '\t' -> sb.Append("\\t") |> ignore
        | c when int c < 0x20 -> sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", int c) |> ignore
        | c -> sb.Append(c) |> ignore
    sb.Append('"') |> ignore
    sb.ToString()

let formatFloat (f: float) : string =
    if Double.IsNaN f then "\"NaN\""
    elif Double.IsPositiveInfinity f then "\"Infinity\""
    elif Double.IsNegativeInfinity f then "\"-Infinity\""
    else
        let s = f.ToString("R", CultureInfo.InvariantCulture)
        if s.IndexOfAny([| '.'; 'E'; 'e'; 'N'; 'n' |]) < 0 then s + ".0" else s

let renderCompact (j: J) : string =
    let sb = StringBuilder()
    let rec go j =
        match j with
        | JNull -> sb.Append("null") |> ignore
        | JBool b -> sb.Append(if b then "true" else "false") |> ignore
        | JInt i -> sb.Append(i.ToString(CultureInfo.InvariantCulture)) |> ignore
        | JFloat f -> sb.Append(formatFloat f) |> ignore
        | JString s -> sb.Append(escapeString s) |> ignore
        | JArray xs ->
            sb.Append('[') |> ignore
            xs |> List.iteri (fun i x ->
                if i > 0 then sb.Append(',') |> ignore
                go x)
            sb.Append(']') |> ignore
        | JObject fields ->
            sb.Append('{') |> ignore
            fields |> List.iteri (fun i (k, v) ->
                if i > 0 then sb.Append(',') |> ignore
                sb.Append(escapeString k) |> ignore
                sb.Append(':') |> ignore
                go v)
            sb.Append('}') |> ignore
    go j
    sb.ToString()

let renderPretty (j: J) : string =
    let sb = StringBuilder()
    let nl indent = sb.Append('\n').Append(String(' ', indent)) |> ignore
    let rec go indent j =
        match j with
        | JNull | JBool _ | JInt _ | JFloat _ | JString _ ->
            sb.Append(renderCompact j) |> ignore
        | JArray [] -> sb.Append("[]") |> ignore
        | JArray xs ->
            sb.Append('[') |> ignore
            xs |> List.iteri (fun i x ->
                if i > 0 then sb.Append(',') |> ignore
                nl (indent + 2)
                go (indent + 2) x)
            nl indent
            sb.Append(']') |> ignore
        | JObject [] -> sb.Append("{}") |> ignore
        | JObject fields ->
            sb.Append('{') |> ignore
            fields |> List.iteri (fun i (k, v) ->
                if i > 0 then sb.Append(',') |> ignore
                nl (indent + 2)
                sb.Append(escapeString k) |> ignore
                sb.Append(": ") |> ignore
                go (indent + 2) v)
            nl indent
            sb.Append('}') |> ignore
    go 0 j
    sb.Append('\n').ToString()
