module Oracle.GenericDump

open System
open System.Collections
open System.Collections.Generic
open System.Globalization
open System.Reflection
open Microsoft.FSharp.Reflection
open FSharp.Compiler.Text
open FSharp.Compiler.Syntax
open FSharp.Compiler.Xml
open Oracle.Json
open Oracle.Common

let private allFlags = BindingFlags.Public ||| BindingFlags.NonPublic

let uniquePairs (pairs: (string * J) list) : (string * J) list =
    let seen = Dictionary<string, int>(StringComparer.Ordinal)
    pairs
    |> List.map (fun (k, v) ->
        match seen.TryGetValue k with
        | true, n ->
            seen.[k] <- n + 1
            sprintf "%s#%d" k (n + 1), v
        | _ ->
            seen.[k] <- 1
            k, v)

let inline private safe (f: unit -> 'a) (d: 'a) =
    try f () with _ -> d

let private isFSharpCollection (t: Type) =
    t.IsGenericType &&
    let n = t.GetGenericTypeDefinition().FullName
    n.StartsWith("Microsoft.FSharp.Collections.FSharpSet`", StringComparison.Ordinal)
    || n.StartsWith("Microsoft.FSharp.Collections.FSharpMap`", StringComparison.Ordinal)

/// Generic, deterministic object-graph dump for F# syntax trees and other
/// plain F# union/record values. Not used for reflection-only assemblies.
let rec valueToJ (depth: int) (o: obj) : J =
    if depth > 1024 then JString "<max-depth>"
    else
        match o with
        | null -> JNull
        | :? string as s -> JString s
        | :? bool as b -> JBool b
        | :? char as c -> JString (string c)
        | :? sbyte as v -> JInt (int64 v)
        | :? byte as v -> JInt (int64 v)
        | :? int16 as v -> JInt (int64 v)
        | :? uint16 as v -> JInt (int64 v)
        | :? int32 as v -> JInt (int64 v)
        | :? uint32 as v -> JInt (int64 v)
        | :? int64 as v -> JInt v
        | :? uint64 as v ->
            if v <= uint64 Int64.MaxValue then JInt (int64 v)
            else JString (v.ToString(CultureInfo.InvariantCulture))
        | :? single as v -> JFloat (float v)
        | :? double as v -> JFloat v
        | :? nativeint as v -> JInt (int64 v)
        | :? unativeint as v -> JString (v.ToString(CultureInfo.InvariantCulture))
        | :? decimal as v -> JString (v.ToString(CultureInfo.InvariantCulture))
        | :? bigint as v -> JString (v.ToString(CultureInfo.InvariantCulture))
        | :? DateTime as v -> JString (v.ToString("O", CultureInfo.InvariantCulture))
        | :? Guid as v -> JString (v.ToString("D", CultureInfo.InvariantCulture))
        | :? range as r -> rangeToJ r
        | :? pos as p -> posToJ p
        | :? Ident as id ->
            JObject [
                "ident", JString id.idText
                "range", rangeToJ id.idRange
            ]
        | :? PreXmlDoc as xd ->
            let lines =
                safe (fun () -> xd.ToXmlDoc(false, None).UnprocessedLines |> Array.toList |> List.map JString) []
            JObject [
                "xmlDoc", JArray lines
                "range", rangeToJ xd.Range
            ]
        | :? Type as t ->
            JString (if isNull t.FullName then t.Name else t.FullName)
        | :? (byte[]) as bs ->
            JArray [ for b in bs -> JInt (int64 b) ]
        | :? (uint16[]) as us ->
            JArray [ for u in us -> JInt (int64 u) ]
        | :? Array as arr ->
            let et = o.GetType().GetElementType()
            JArray [ for x in arr -> valueToJ (depth + 1) (if et.IsValueType && isNull x then null else x) ]
        | _ ->
            let t = o.GetType()
            if t.IsEnum then
                JString (o.ToString())
            elif isFSharpCollection t then
                JArray [ for x in (o :?> IEnumerable) -> valueToJ (depth + 1) x ]
            elif FSharpType.IsUnion(t, allFlags) then
                let case, fields = FSharpValue.GetUnionFields(o, t, allFlags)
                let caseFields = case.GetFields()
                let fieldPairs =
                    [ for i in 0 .. caseFields.Length - 1 ->
                        caseFields.[i].Name, valueToJ (depth + 1) fields.[i] ]
                    |> uniquePairs
                JObject [
                    "case", JString case.Name
                    "fields", JObject fieldPairs
                ]
            elif FSharpType.IsTuple t then
                let elems = FSharpValue.GetTupleFields o
                JArray [ for x in elems -> valueToJ (depth + 1) x ]
            elif FSharpType.IsRecord(t, allFlags) then
                let props = FSharpType.GetRecordFields(t, allFlags)
                let vals = FSharpValue.GetRecordFields(o, allFlags)
                let fieldPairs =
                    [ for i in 0 .. props.Length - 1 ->
                        props.[i].Name, valueToJ (depth + 1) vals.[i] ]
                    |> uniquePairs
                JObject [
                    "record", JString (if isNull t.FullName then t.Name else t.FullName)
                    "fields", JObject fieldPairs
                ]
            elif o :? IEnumerable then
                let items = [ for x in (o :?> IEnumerable) -> valueToJ (depth + 1) x ]
                JArray items
            else
                JString (safe (fun () -> o.ToString()) (sprintf "<%s>" (if isNull t.FullName then t.Name else t.FullName)))
