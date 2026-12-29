module Oracle.TypedTree

open System
open System.Collections.Generic
open System.IO
open System.Text.RegularExpressions
open System.Xml.Linq
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text
open FSharp.Compiler.Text.Range
open FSharp.Compiler.Symbols
open FSharp.Compiler.Symbols.FSharpExprPatterns
open FSharp.Compiler.Diagnostics
open Oracle.Json
open Oracle.Common
open Oracle.GenericDump

// ---------------------------------------------------------------------------
// Options
// ---------------------------------------------------------------------------

type TypedTreeOptions =
    {
        Inputs: string list
        Refs: string list
        Defines: string list
        LangVersion: string option
        Target: string option
        Optimize: bool option
        OptimizedDump: bool
        NoFramework: bool
        FrameworkRefDir: string option
        FSharpCore: string option
        ExtraFscArgs: string list
        Json: bool
    }

type ProjectInfo =
    {
        SourceFiles: string list
        References: string list
        Defines: string list
        LangVersion: string option
        Target: string
        Optimize: bool option
        ExtraFscArgs: string list
        Warnings: string list
    }

// ---------------------------------------------------------------------------
// Very small MSBuild-ish .fsproj reader (test corpus only)
// ---------------------------------------------------------------------------

let private propRegex = Regex(@"\$\(([^()]+)\)", RegexOptions.Compiled)

let private expandProps (props: Dictionary<string, string>) (s: string) : string =
    let mutable current = s
    let mutable changed = true
    let mutable rounds = 0
    while changed && rounds < 20 do
        changed <- false
        let next =
            propRegex.Replace(current, fun m ->
                let name = m.Groups.[1].Value.Trim()
                match props.TryGetValue name with
                | true, v ->
                    changed <- true
                    v
                | _ -> m.Value)
        current <- next
        rounds <- rounds + 1
    current

let private splitMsBuildList (s: string) =
    s.Split([| ';' |], StringSplitOptions.RemoveEmptyEntries)
    |> Array.map (fun x -> x.Trim())
    |> Array.filter (fun x -> x.Length > 0)
    |> Array.toList

let private splitCommandLine (s: string) : string list =
    let res = ResizeArray<string>()
    let cur = System.Text.StringBuilder()
    let mutable inQuote = false
    let flush () =
        if cur.Length > 0 then
            res.Add(cur.ToString())
            cur.Clear() |> ignore
    for c in s do
        match c with
        | '"' -> inQuote <- not inQuote
        | c when Char.IsWhiteSpace c && not inQuote -> flush ()
        | c -> cur.Append(c) |> ignore
    flush ()
    List.ofSeq res

let private evalCondition (props: Dictionary<string, string>) (projectDir: string) (cond: string) : bool =
    if String.IsNullOrWhiteSpace cond then true
    else
        let c = expandProps props (cond.Trim())
        let cmp = Regex.Match(c, @"^'([^']*)'\s*(==|!=)\s*'([^']*)'$")
        if cmp.Success then
            let a = cmp.Groups.[1].Value
            let b = cmp.Groups.[3].Value
            let eq = String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
            if cmp.Groups.[2].Value = "==" then eq else not eq
        else
            let ex = Regex.Match(c, @"^(Exists|!Exists)\('([^']*)'\)$")
            if ex.Success then
                let p = Path.Combine(projectDir, ex.Groups.[2].Value)
                let exists = File.Exists p || Directory.Exists p
                if ex.Groups.[1].Value = "!Exists" then not exists else exists
            else
                // Unknown conditions are treated as true to avoid silently dropping items.
                true

let private localName (e: XElement) = e.Name.LocalName

let private childElements (e: XElement) (name: string) =
    e.Elements() |> Seq.filter (fun x -> localName x = name)

let private attrValue (e: XElement) (name: string) =
    e.Attributes()
    |> Seq.tryFind (fun a -> a.Name.LocalName = name)
    |> Option.map (fun a -> a.Value)

let private readProject (path: string) : ProjectInfo =
    let full = Path.GetFullPath path
    if not (File.Exists full) then failwithf "project file not found: %s" path
    let projectDir = Path.GetDirectoryName full
    let doc = XDocument.Load(full)
    let root = doc.Root
    if isNull root then failwithf "invalid project file: %s" path
    let props = Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    props.["Configuration"] <- "Release"
    props.["Platform"] <- "AnyCPU"
    props.["MSBuildProjectDirectory"] <- projectDir
    props.["MSBuildThisFileDirectory"] <- projectDir + string Path.DirectorySeparatorChar
    props.["MSBuildProjectName"] <- Path.GetFileNameWithoutExtension full
    props.["ProjectDir"] <- projectDir + string Path.DirectorySeparatorChar
    let setProp (name: string) (value: string) =
        props.[name] <- expandProps props value
    // Evaluate PropertyGroup elements in document order.
    for pg in childElements root "PropertyGroup" do
        let pgCond = attrValue pg "Condition" |> Option.defaultValue ""
        if evalCondition props projectDir pgCond then
            for p in pg.Elements() do
                let cond = attrValue p "Condition" |> Option.defaultValue ""
                if evalCondition props projectDir cond then
                    setProp (localName p) (p.Value.Trim())
    let tfm =
        match props.TryGetValue "TargetFramework" with
        | true, v when not (String.IsNullOrWhiteSpace v) -> v
        | _ ->
            match props.TryGetValue "TargetFrameworks" with
            | true, v when not (String.IsNullOrWhiteSpace v) ->
                match splitMsBuildList v with
                | x :: _ -> x
                | [] -> "net10.0"
            | _ -> "net10.0"
    props.["TargetFramework"] <- tfm
    let warnings = ResizeArray<string>()
    let expandItem (s: string) = expandProps props s
    let resolveProjectRelative (p: string) =
        let p = p.Replace('\\', Path.DirectorySeparatorChar)
        Path.GetFullPath(Path.Combine(projectDir, p))
    let expandIncludePattern (includeSpec: string) : string list =
        let pieces = splitMsBuildList (expandItem includeSpec)
        pieces
        |> List.collect (fun piece ->
            let p = piece.Replace('\\', Path.DirectorySeparatorChar)
            if p.Contains("*") || p.Contains("?") then
                if p.Contains("**") then
                    let starIdx = p.IndexOf("**", StringComparison.Ordinal)
                    let prefix = p.Substring(0, starIdx).TrimEnd('/', '\\')
                    let baseDir = Path.GetFullPath(Path.Combine(projectDir, prefix))
                    let filePattern = Path.GetFileName(p)
                    if Directory.Exists baseDir then
                        Directory.GetFiles(baseDir, filePattern, SearchOption.AllDirectories)
                        |> Array.sortWith (fun a b -> String.CompareOrdinal(a, b))
                        |> Array.toList
                    else []
                else
                    let combine = Path.Combine(projectDir, p)
                    let dir = Path.GetDirectoryName(combine)
                    let filePat = Path.GetFileName(combine)
                    if Directory.Exists dir then
                        Directory.GetFiles(dir, filePat)
                        |> Array.sortWith (fun a b -> String.CompareOrdinal(Path.GetFileName a, Path.GetFileName b))
                        |> Array.map Path.GetFullPath
                        |> Array.toList
                    else []
            else
                [ resolveProjectRelative p ])
    let sourceFiles = ResizeArray<string>()
    let references = ResizeArray<string>()
    let defines = ResizeArray<string>()
    let extraArgs = ResizeArray<string>()
    let addDefines (s: string) =
        for d in splitMsBuildList s do
            if not (d.StartsWith("$", StringComparison.Ordinal)) then defines.Add d
    match props.TryGetValue "DefineConstants" with
    | true, v -> addDefines v
    | _ -> ()
    // Minimal SDK-style predefined constants for net10.0.
    let tfmLower = tfm.ToLowerInvariant()
    let tfmId = tfmLower.Replace(".", "_").ToUpperInvariant()
    defines.Add "NET"
    defines.Add "NETCOREAPP"
    defines.Add tfmId
    defines.Add (tfmId + "_OR_GREATER")
    let config =
        match props.TryGetValue "Configuration" with
        | true, v -> v.ToUpperInvariant()
        | _ -> "RELEASE"
    if config = "DEBUG" then defines.Add "DEBUG"
    elif config = "RELEASE" then defines.Add "RELEASE"
    defines.Add "TRACE"
    let resolveAssemblyName (name: string) : string option =
        let name = name.Trim()
        if String.IsNullOrEmpty name then None
        else
            let dll = if name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) then name else name + ".dll"
            let candidates =
                [ resolveProjectRelative dll
                  Path.Combine(projectDir, Path.GetFileName dll)
                  Path.Combine(AppContext.BaseDirectory, Path.GetFileName dll) ]
                @ (match findFrameworkRefDir () with
                   | Some d -> [ Path.Combine(d, Path.GetFileName dll) ]
                   | None -> [])
            candidates |> List.tryFind File.Exists
    for ig in childElements root "ItemGroup" do
        let igCond = attrValue ig "Condition" |> Option.defaultValue ""
        if evalCondition props projectDir igCond then
            for item in ig.Elements() do
                let cond = attrValue item "Condition" |> Option.defaultValue ""
                if evalCondition props projectDir cond then
                    let includeOpt = attrValue item "Include"
                    let removeOpt = attrValue item "Remove"
                    match localName item with
                    | "Compile" ->
                        match includeOpt with
                        | Some inc ->
                            for f in expandIncludePattern inc do
                                if not (sourceFiles.Contains f) then sourceFiles.Add f
                        | None -> ()
                        match removeOpt with
                        | Some rem ->
                            for f in expandIncludePattern rem do
                                sourceFiles.Remove f |> ignore
                        | None -> ()
                    | "Reference" ->
                        match includeOpt with
                        | Some inc ->
                            let hint =
                                childElements item "HintPath"
                                |> Seq.tryHead
                                |> Option.map (fun x -> x.Value.Trim())
                            match hint with
                            | Some hp ->
                                let p = resolveProjectRelative (expandItem hp)
                                if File.Exists p then references.Add p
                                else warnings.Add(sprintf "Reference HintPath not found: %s" p)
                            | None ->
                                match resolveAssemblyName (expandItem inc) with
                                | Some p -> references.Add p
                                | None ->
                                    // Framework references are included by default; ignore unknown framework names.
                                    if not (inc.StartsWith("System", StringComparison.Ordinal) || inc = "mscorlib" || inc = "netstandard") then
                                        warnings.Add(sprintf "could not resolve Reference Include=%s" inc)
                        | None -> ()
                    | "ProjectReference" ->
                        match includeOpt with
                        | Some inc ->
                            let refProj = resolveProjectRelative (expandItem inc)
                            if not (File.Exists refProj) then
                                warnings.Add(sprintf "ProjectReference not found: %s" refProj)
                            else
                                let refDoc = XDocument.Load(refProj)
                                let refDir = Path.GetDirectoryName refProj
                                let refAsmName =
                                    let asm =
                                        refDoc.Descendants()
                                        |> Seq.tryFind (fun x -> localName x = "AssemblyName")
                                        |> Option.map (fun x -> x.Value.Trim())
                                    match asm with
                                    | Some n when n.Length > 0 -> n
                                    | _ -> Path.GetFileNameWithoutExtension refProj
                                let candidates =
                                    [ Path.Combine(refDir, "bin", "Release", tfm, refAsmName + ".dll")
                                      Path.Combine(refDir, "bin", "Debug", tfm, refAsmName + ".dll")
                                      Path.Combine(refDir, "bin", "Release", refAsmName + ".dll")
                                      Path.Combine(refDir, "bin", "Debug", refAsmName + ".dll") ]
                                let found = candidates |> List.tryFind File.Exists
                                match found with
                                | Some p -> references.Add p
                                | None ->
                                    let binDir = Path.Combine(refDir, "bin")
                                    let search =
                                        if Directory.Exists binDir then
                                            Directory.GetFiles(binDir, refAsmName + ".dll", SearchOption.AllDirectories)
                                            |> Array.sortWith (fun a b -> String.CompareOrdinal(a, b))
                                            |> Array.tryHead
                                        else None
                                    match search with
                                    | Some p -> references.Add p
                                    | None -> warnings.Add(sprintf "ProjectReference output not found for %s (looked under %s/bin)" refProj refDir)
                        | None -> ()
                    | _ -> ()
    match props.TryGetValue "OtherFlags" with
    | true, v when not (String.IsNullOrWhiteSpace v) ->
        for a in splitCommandLine (expandItem v) do extraArgs.Add a
    | _ -> ()
    match props.TryGetValue "NoWarn" with
    | true, v when not (String.IsNullOrWhiteSpace v) ->
        for n in splitMsBuildList v do extraArgs.Add("--nowarn:" + n)
    | _ -> ()
    match props.TryGetValue "TreatWarningsAsErrors" with
    | true, v when v.Equals("true", StringComparison.OrdinalIgnoreCase) -> extraArgs.Add "--warnaserror+"
    | _ -> ()
    let target =
        match props.TryGetValue "OutputType" with
        | true, v ->
            match v.Trim().ToLowerInvariant() with
            | "exe" -> "exe"
            | "winexe" -> "winexe"
            | _ -> "library"
        | _ -> "library"
    let optimize =
        match props.TryGetValue "Optimize" with
        | true, v -> Some (v.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
        | _ -> None
    let langVersion =
        match props.TryGetValue "LangVersion" with
        | true, v when not (String.IsNullOrWhiteSpace v) && not (v.Contains("$")) -> Some (v.Trim())
        | _ -> None
    let sourceList = List.ofSeq sourceFiles
    if sourceList.IsEmpty then
        warnings.Add(sprintf "no <Compile> files found in %s" full)
    {
        SourceFiles = sourceList
        References = List.ofSeq references
        Defines = List.ofSeq defines |> List.distinct
        LangVersion = langVersion
        Target = target
        Optimize = optimize
        ExtraFscArgs = List.ofSeq extraArgs
        Warnings = List.ofSeq warnings
    }

// ---------------------------------------------------------------------------
// Symbol serialization (public FCS Symbols API)
// ---------------------------------------------------------------------------

let private displayContext = FSharpDisplayContext.Empty

let private safe (f: unit -> 'a) (d: 'a) : 'a =
    try f () with _ -> d

let private safeOpt (f: unit -> 'a) : 'a option =
    try Some (f ()) with _ -> None

let private optionToJ (f: 'a -> J) (o: 'a option) =
    match o with Some x -> f x | None -> JNull

let private stringOptionToJ (o: string option) =
    match o with Some s -> JString s | None -> JNull

let private accessibilityToJ (a: FSharpAccessibility) : J =
    JObject [
        "isPublic", JBool (safe (fun () -> a.IsPublic) false)
        "isPrivate", JBool (safe (fun () -> a.IsPrivate) false)
        "isInternal", JBool (safe (fun () -> a.IsInternal) false)
        "isProtected", JBool (safe (fun () -> a.IsProtected) false)
    ]

let private attrKey (a: FSharpAttribute) = safe (fun () -> a.Format(displayContext)) ""

let private sortAttrs (attrs: FSharpAttribute seq) : FSharpAttribute list =
    safe (fun () -> attrs |> Seq.toList |> List.sortBy attrKey) []

let private rangeKey (r: range) =
    sprintf "%06d:%06d-%06d:%06d" r.StartLine r.StartColumn r.EndLine r.EndColumn

let private symbolDeclKey (decl: unit -> range) (name: unit -> string) =
    rangeKey (safe decl range0) + "|" + safe name ""

let private sortFields (fields: FSharpField seq) : FSharpField list =
    safe (fun () ->
        fields
        |> Seq.toList
        |> List.sortBy (fun f ->
            rangeKey (safe (fun () -> f.DeclarationLocation) range0), safe (fun () -> f.Name) "")) []

let private sortUnionCases (cases: FSharpUnionCase seq) : FSharpUnionCase list =
    safe (fun () ->
        cases
        |> Seq.toList
        |> List.sortBy (fun u ->
            rangeKey (safe (fun () -> u.DeclarationLocation) range0), safe (fun () -> u.Name) "")) []

let private valueSortKey (v: FSharpMemberOrFunctionOrValue) =
    let r = safe (fun () -> v.DeclarationLocation) range0
    let ft = safe (fun () -> v.FullType.Format(displayContext)) ""
    [ rangeKey r
      safe (fun () -> v.FullName) ""
      safe (fun () -> v.CompiledName) ""
      ft
      (if safe (fun () -> v.IsProperty) false then "property" else "value")
      (if safe (fun () -> v.IsPropertyGetterMethod) false then "getter" else "")
      (if safe (fun () -> v.IsPropertySetterMethod) false then "setter" else "") ]
    |> String.concat "|"

let private sortValues (values: FSharpMemberOrFunctionOrValue seq) : FSharpMemberOrFunctionOrValue list =
    safe (fun () -> values |> Seq.toList |> List.sortBy valueSortKey) []

let rec private objValueToJ (depth: int) (o: obj) : J =
    match o with
    | null -> JNull
    | :? FSharpType as t -> JObject [ "fsharpType", typeToJ (depth + 1) t ]
    | :? FSharpEntity as e -> JObject [ "fsharpEntity", JString (safe (fun () -> e.FullName) "") ]
    | :? FSharpMemberOrFunctionOrValue as v -> JObject [ "fsharpValue", JString (safe (fun () -> v.FullName) "") ]
    | _ -> Oracle.GenericDump.valueToJ 0 o

and private genericParamConstraintToJ (depth: int) (c: FSharpGenericParameterConstraint) : J =
    let isCoerces = safe (fun () -> c.IsCoercesToConstraint) false
    let isSimpleChoice = safe (fun () -> c.IsSimpleChoiceConstraint) false
    let isEnum = safe (fun () -> c.IsEnumConstraint) false
    JObject [
        "isCoercesToConstraint", JBool isCoerces
        "coercesToTarget", (if isCoerces then safe (fun () -> typeToJ (depth + 1) c.CoercesToTarget) JNull else JNull)
        "isDefaultsToConstraint", JBool (safe (fun () -> c.IsDefaultsToConstraint) false)
        "isSupportsNullConstraint", JBool (safe (fun () -> c.IsSupportsNullConstraint) false)
        "isNotSupportsNullConstraint", JBool (safe (fun () -> c.IsNotSupportsNullConstraint) false)
        "isComparisonConstraint", JBool (safe (fun () -> c.IsComparisonConstraint) false)
        "isEqualityConstraint", JBool (safe (fun () -> c.IsEqualityConstraint) false)
        "isUnmanagedConstraint", JBool (safe (fun () -> c.IsUnmanagedConstraint) false)
        "isMemberConstraint", JBool (safe (fun () -> c.IsMemberConstraint) false)
        "isNonNullableValueTypeConstraint", JBool (safe (fun () -> c.IsNonNullableValueTypeConstraint) false)
        "isReferenceTypeConstraint", JBool (safe (fun () -> c.IsReferenceTypeConstraint) false)
        "isSimpleChoiceConstraint", JBool isSimpleChoice
        "simpleChoices", (if isSimpleChoice then safe (fun () -> JArray [ for t in c.SimpleChoices -> typeToJ (depth + 1) t ]) (JArray []) else JArray [])
        "isRequiresDefaultConstructorConstraint", JBool (safe (fun () -> c.IsRequiresDefaultConstructorConstraint) false)
        "isEnumConstraint", JBool isEnum
        "enumConstraintTarget", (if isEnum then safe (fun () -> typeToJ (depth + 1) c.EnumConstraintTarget) JNull else JNull)
        "isDelegateConstraint", JBool (safe (fun () -> c.IsDelegateConstraint) false)
        "isAllowsRefStructConstraint", JBool (safe (fun () -> c.IsAllowsRefStructConstraint) false)
    ]

and private typeToJ (depth: int) (t: FSharpType) : J =
    if depth > 24 then
        JObject [ "display", JString (safe (fun () -> t.Format(displayContext)) "<max-depth>") ]
    else
        let display = safe (fun () -> t.Format(displayContext)) "<type>"
        let typeDefName =
            safe (fun () -> if t.HasTypeDefinition then Some (t.TypeDefinition.FullName) else None) None
        let genericArgs =
            safe (fun () -> t.GenericArguments |> Seq.truncate 64 |> Seq.map (typeToJ (depth + 1)) |> Seq.toList) []
        let gp =
            safe (fun () -> if t.IsGenericParameter then Some t.GenericParameter else None) None
        let abbrev =
            safe (fun () -> if t.IsAbbreviation then Some (safe (fun () -> t.AbbreviatedType.Format(displayContext)) "<abbreviation>") else None) None
        JObject [
            "display", JString display
            "typeDefinition", stringOptionToJ typeDefName
            "genericArguments", JArray genericArgs
            "isFunctionType", JBool (safe (fun () -> t.IsFunctionType) false)
            "isTupleType", JBool (safe (fun () -> t.IsTupleType) false)
            "isStructTupleType", JBool (safe (fun () -> t.IsStructTupleType) false)
            "isArrayType", JBool (safe (fun () -> t.IsArrayType) false)
            "isGenericParameter", JBool (safe (fun () -> t.IsGenericParameter) false)
            "genericParameter", optionToJ (genericParamToJ (depth + 1)) gp
            "isAbbreviation", JBool (safe (fun () -> t.IsAbbreviation) false)
            "abbreviatedTypeDisplay", stringOptionToJ abbrev
            "isFSharpList", JBool (safe (fun () -> t.IsFSharpList) false)
            "isFSharpOption", JBool (safe (fun () -> t.IsFSharpOption) false)
            "isFSharpValueOption", JBool (safe (fun () -> t.IsFSharpValueOption) false)
            "isFSharpChoice", JBool (safe (fun () -> t.IsFSharpChoice) false)
            "isAnonRecordType", JBool (safe (fun () -> t.IsAnonRecordType) false)
            "isUnitType", JBool (safe (fun () -> t.IsUnitType) false)
            "isStringType", JBool (safe (fun () -> t.IsStringType) false)
            "isObjectType", JBool (safe (fun () -> t.IsObjectType) false)
            "isBooleanType", JBool (safe (fun () -> t.IsBooleanType) false)
            "isMeasureType", JBool (safe (fun () -> t.IsMeasureType) false)
            "isUnresolved", JBool (safe (fun () -> t.IsUnresolved) false)
            "hasNullAnnotation", JBool (safe (fun () -> t.HasNullAnnotation) false)
            "isNullAmbivalent", JBool (safe (fun () -> t.IsNullAmbivalent) false)
        ]

and private genericParamToJ (depth: int) (gp: FSharpGenericParameter) : J =
    JObject [
        "name", JString (safe (fun () -> gp.Name) "")
        "declarationLocation", rangeToJ (safe (fun () -> gp.DeclarationLocation) range0)
        "isMeasure", JBool (safe (fun () -> gp.IsMeasure) false)
        "isSolveAtCompileTime", JBool (safe (fun () -> gp.IsSolveAtCompileTime) false)
        "isCompilerGenerated", JBool (safe (fun () -> gp.IsCompilerGenerated) false)
        "constraints", JArray [ for c in (safe (fun () -> gp.Constraints |> Seq.toList) [] |> List.sortBy (fun c -> renderCompact (genericParamConstraintToJ depth c))) -> genericParamConstraintToJ depth c ]
        "attributes", JArray [ for a in sortAttrs (safe (fun () -> gp.Attributes) null) -> attributeToJ depth a ]
    ]

and private attributeToJ (depth: int) (a: FSharpAttribute) : J =
    JObject [
        "type", JString (safe (fun () -> a.AttributeType.FullName) "")
        "format", JString (safe (fun () -> a.Format(displayContext)) "")
        "range", rangeToJ (safe (fun () -> a.Range) range0)
        "constructorArguments", JArray [
            for (ty, v) in safe (fun () -> a.ConstructorArguments |> Seq.toList) [] ->
                JObject [
                    "type", typeToJ (depth + 1) ty
                    "value", objValueToJ (depth + 1) v
                ]
        ]
        "namedArguments", JArray [
            for (ty, name, isField, v) in safe (fun () -> a.NamedArguments |> Seq.toList) [] ->
                JObject [
                    "name", JString name
                    "kind", JString (if isField then "field" else "property")
                    "type", typeToJ (depth + 1) ty
                    "value", objValueToJ (depth + 1) v
                ]
        ]
    ]

and private paramToJ (depth: int) (p: FSharpParameter) : J =
    let typeJ =
        match safeOpt (fun () -> p.Type) with
        | Some t -> typeToJ (depth + 1) t
        | None -> JNull
    JObject [
        "name", stringOptionToJ (safe (fun () -> p.Name) None)
        "type", typeJ
        "declarationLocation", rangeToJ (safe (fun () -> p.DeclarationLocation) range0)
        "isParamArrayArg", JBool (safe (fun () -> p.IsParamArrayArg) false)
        "isOutArg", JBool (safe (fun () -> p.IsOutArg) false)
        "isInArg", JBool (safe (fun () -> p.IsInArg) false)
        "isOptionalArg", JBool (safe (fun () -> p.IsOptionalArg) false)
        "attributes", JArray [ for a in sortAttrs (safe (fun () -> p.Attributes) null) -> attributeToJ depth a ]
        "accessibility", (match safeOpt (fun () -> p.Accessibility) with Some a -> accessibilityToJ a | None -> JNull)
    ]

and private fieldToJ (depth: int) (f: FSharpField) : J =
    let fieldTypeJ =
        match safeOpt (fun () -> f.FieldType) with
        | Some t -> typeToJ (depth + 1) t
        | None -> JNull
    let literalJ =
        match safe (fun () -> f.LiteralValue) None with
        | Some v -> objValueToJ (depth + 1) v
        | None -> JNull
    JObject [
        "name", JString (safe (fun () -> f.Name) "")
        "fieldType", fieldTypeJ
        "declarationLocation", rangeToJ (safe (fun () -> f.DeclarationLocation) range0)
        "declaringEntity", stringOptionToJ (safe (fun () -> f.DeclaringEntity |> Option.map (fun e -> e.FullName)) None)
        "declaringUnionCase", stringOptionToJ (safe (fun () -> f.DeclaringUnionCase |> Option.map (fun u -> u.Name)) None)
        "isAnonRecordField", JBool (safe (fun () -> f.IsAnonRecordField) false)
        "isUnionCaseField", JBool (safe (fun () -> f.IsUnionCaseField) false)
        "isMutable", JBool (safe (fun () -> f.IsMutable) false)
        "isLiteral", JBool (safe (fun () -> f.IsLiteral) false)
        "isVolatile", JBool (safe (fun () -> f.IsVolatile) false)
        "isDefaultValue", JBool (safe (fun () -> f.IsDefaultValue) false)
        "isStatic", JBool (safe (fun () -> f.IsStatic) false)
        "isCompilerGenerated", JBool (safe (fun () -> f.IsCompilerGenerated) false)
        "isNameGenerated", JBool (safe (fun () -> f.IsNameGenerated) false)
        "literalValue", literalJ
        "propertyAttributes", JArray [ for a in sortAttrs (safe (fun () -> f.PropertyAttributes) null) -> attributeToJ depth a ]
        "fieldAttributes", JArray [ for a in sortAttrs (safe (fun () -> f.FieldAttributes) null) -> attributeToJ depth a ]
        "accessibility", (match safeOpt (fun () -> f.Accessibility) with Some a -> accessibilityToJ a | None -> JNull)
    ]

and private unionCaseToJ (depth: int) (u: FSharpUnionCase) : J =
    let returnTypeJ =
        match safeOpt (fun () -> u.ReturnType) with
        | Some t -> typeToJ (depth + 1) t
        | None -> JNull
    JObject [
        "name", JString (safe (fun () -> u.Name) "")
        "compiledName", JString (safe (fun () -> u.CompiledName) "")
        "declarationLocation", rangeToJ (safe (fun () -> u.DeclarationLocation) range0)
        "declaringEntity", stringOptionToJ (safeOpt (fun () -> u.DeclaringEntity.FullName))
        "hasFields", JBool (safe (fun () -> u.HasFields) false)
        "fields", JArray [ for f in sortFields (safe (fun () -> u.Fields) null) -> fieldToJ depth f ]
        "returnType", returnTypeJ
        "attributes", JArray [ for a in sortAttrs (safe (fun () -> u.Attributes) null) -> attributeToJ depth a ]
        "accessibility", (match safeOpt (fun () -> u.Accessibility) with Some a -> accessibilityToJ a | None -> JNull)
    ]

and private valueCorePairs (depth: int) (v: FSharpMemberOrFunctionOrValue) : (string * J) list =
    let fullTypeJ =
        match safeOpt (fun () -> v.FullType) with
        | Some t -> typeToJ (depth + 1) t
        | None -> JNull
    let apparentTypeJ =
        match safeOpt (fun () -> v.ApparentEnclosingType) with
        | Some t -> typeToJ (depth + 1) t
        | None -> JNull
    [
        "fullName", JString (safe (fun () -> v.FullName) "")
        "compiledName", JString (safe (fun () -> v.CompiledName) "")
        "logicalName", JString (safe (fun () -> v.LogicalName) "")
        "displayName", JString (safe (fun () -> v.DisplayName) "")
        "declaringEntity", stringOptionToJ (safe (fun () -> v.DeclaringEntity |> Option.map (fun e -> e.FullName)) None)
        "apparentEnclosingEntity", stringOptionToJ (safe (fun () -> v.ApparentEnclosingEntity |> Option.map (fun e -> e.FullName)) None)
        "apparentEnclosingType", apparentTypeJ
        "fullType", fullTypeJ
        "declarationLocation", rangeToJ (safe (fun () -> v.DeclarationLocation) range0)
        "accessibility", (match safeOpt (fun () -> v.Accessibility) with Some a -> accessibilityToJ a | None -> JNull)
        "attributes", JArray [ for a in sortAttrs (safe (fun () -> v.Attributes) null) -> attributeToJ depth a ]
        "genericParameters", JArray [ for gp in safe (fun () -> v.GenericParameters |> Seq.toList) [] -> genericParamToJ depth gp ]
        "inlineAnnotation", JString (safe (fun () -> string v.InlineAnnotation) "")
        "isMutable", JBool (safe (fun () -> v.IsMutable) false)
        "isCompilerGenerated", JBool (safe (fun () -> v.IsCompilerGenerated) false)
        "isModuleValueOrMember", JBool (safe (fun () -> v.IsModuleValueOrMember) false)
        "isExtensionMember", JBool (safe (fun () -> v.IsExtensionMember) false)
        "isOverrideOrExplicitInterfaceImplementation", JBool (safe (fun () -> v.IsOverrideOrExplicitInterfaceImplementation) false)
        "isExplicitInterfaceImplementation", JBool (safe (fun () -> v.IsExplicitInterfaceImplementation) false)
        "isMember", JBool (safe (fun () -> v.IsMember) false)
        "isProperty", JBool (safe (fun () -> v.IsProperty) false)
        "isMethod", JBool (safe (fun () -> v.IsMethod) false)
        "hasSignatureFile", JBool (safe (fun () -> v.HasSignatureFile) false)
        "hasGetterMethod", JBool (safe (fun () -> v.HasGetterMethod) false)
        "hasSetterMethod", JBool (safe (fun () -> v.HasSetterMethod) false)
        "isUnionCaseTester", JBool (safe (fun () -> v.IsUnionCaseTester) false)
        "isEvent", JBool (safe (fun () -> v.IsEvent) false)
        "isDispatchSlot", JBool (safe (fun () -> v.IsDispatchSlot) false)
        "isPropertyGetterMethod", JBool (safe (fun () -> v.IsPropertyGetterMethod) false)
        "isPropertySetterMethod", JBool (safe (fun () -> v.IsPropertySetterMethod) false)
        "isPropertyAccessor", JBool (safe (fun () -> v.IsPropertyAccessor) false)
        "isEventAddMethod", JBool (safe (fun () -> v.IsEventAddMethod) false)
        "isEventRemoveMethod", JBool (safe (fun () -> v.IsEventRemoveMethod) false)
        "isInstanceMember", JBool (safe (fun () -> v.IsInstanceMember) false)
        "isInstanceMemberInCompiledCode", JBool (safe (fun () -> v.IsInstanceMemberInCompiledCode) false)
        "isImplicitConstructor", JBool (safe (fun () -> v.IsImplicitConstructor) false)
        "isTypeFunction", JBool (safe (fun () -> v.IsTypeFunction) false)
        "isActivePattern", JBool (safe (fun () -> v.IsActivePattern) false)
        "isBaseValue", JBool (safe (fun () -> v.IsBaseValue) false)
        "isConstructorThisValue", JBool (safe (fun () -> v.IsConstructorThisValue) false)
        "isMemberThisValue", JBool (safe (fun () -> v.IsMemberThisValue) false)
        "isValCompiledAsMethod", JBool (safe (fun () -> v.IsValCompiledAsMethod) false)
        "isRefCell", JBool (safe (fun () -> v.IsRefCell) false)
        "isReferencedValue", JBool (safe (fun () -> v.IsReferencedValue) false)
        "isValue", JBool (safe (fun () -> v.IsValue) false)
        "isFunction", JBool (safe (fun () -> v.IsFunction) false)
        "isConstructor", JBool (safe (fun () -> v.IsConstructor) false)
    ]

and private attrFormatsToJ (depth: int) (attrs: FSharpAttribute seq) : J =
    JArray [ for a in sortAttrs attrs -> JString (attrKey a) ]

and private valueRefToJ (depth: int) (v: FSharpMemberOrFunctionOrValue) : J =
    let fullTypeJ =
        match safeOpt (fun () -> v.FullType) with
        | Some t -> typeToJ (depth + 1) t
        | None -> JNull
    JObject [
        "fullName", JString (safe (fun () -> v.FullName) "")
        "compiledName", JString (safe (fun () -> v.CompiledName) "")
        "logicalName", JString (safe (fun () -> v.LogicalName) "")
        "displayName", JString (safe (fun () -> v.DisplayName) "")
        "declaringEntity", stringOptionToJ (safe (fun () -> v.DeclaringEntity |> Option.map (fun e -> e.FullName)) None)
        "fullType", fullTypeJ
        "inlineAnnotation", JString (safe (fun () -> string v.InlineAnnotation) "")
        "accessibility", (match safeOpt (fun () -> v.Accessibility) with Some a -> accessibilityToJ a | None -> JNull)
        "attributes", attrFormatsToJ depth (safe (fun () -> v.Attributes) null)
        "isMutable", JBool (safe (fun () -> v.IsMutable) false)
        "isCompilerGenerated", JBool (safe (fun () -> v.IsCompilerGenerated) false)
        "isMember", JBool (safe (fun () -> v.IsMember) false)
        "isProperty", JBool (safe (fun () -> v.IsProperty) false)
        "isMethod", JBool (safe (fun () -> v.IsMethod) false)
        "isModuleValueOrMember", JBool (safe (fun () -> v.IsModuleValueOrMember) false)
        "isValue", JBool (safe (fun () -> v.IsValue) false)
        "isFunction", JBool (safe (fun () -> v.IsFunction) false)
        "isConstructor", JBool (safe (fun () -> v.IsConstructor) false)
        "isPropertyGetterMethod", JBool (safe (fun () -> v.IsPropertyGetterMethod) false)
        "isPropertySetterMethod", JBool (safe (fun () -> v.IsPropertySetterMethod) false)
        "isUnionCaseTester", JBool (safe (fun () -> v.IsUnionCaseTester) false)
    ]

and private fieldRefToJ (depth: int) (f: FSharpField) : J =
    let fieldTypeJ =
        match safeOpt (fun () -> f.FieldType) with
        | Some t -> typeToJ (depth + 1) t
        | None -> JNull
    JObject [
        "name", JString (safe (fun () -> f.Name) "")
        "fieldType", fieldTypeJ
        "declaringEntity", stringOptionToJ (safe (fun () -> f.DeclaringEntity |> Option.map (fun e -> e.FullName)) None)
        "declaringUnionCase", stringOptionToJ (safe (fun () -> f.DeclaringUnionCase |> Option.map (fun u -> u.Name)) None)
        "accessibility", (match safeOpt (fun () -> f.Accessibility) with Some a -> accessibilityToJ a | None -> JNull)
        "attributes", attrFormatsToJ depth (safe (fun () -> f.FieldAttributes) null)
        "isStatic", JBool (safe (fun () -> f.IsStatic) false)
        "isMutable", JBool (safe (fun () -> f.IsMutable) false)
        "isLiteral", JBool (safe (fun () -> f.IsLiteral) false)
        "isUnionCaseField", JBool (safe (fun () -> f.IsUnionCaseField) false)
        "isAnonRecordField", JBool (safe (fun () -> f.IsAnonRecordField) false)
        "isCompilerGenerated", JBool (safe (fun () -> f.IsCompilerGenerated) false)
    ]

and private unionCaseRefToJ (depth: int) (u: FSharpUnionCase) : J =
    JObject [
        "name", JString (safe (fun () -> u.Name) "")
        "compiledName", JString (safe (fun () -> u.CompiledName) "")
        "declaringEntity", stringOptionToJ (safeOpt (fun () -> u.DeclaringEntity.FullName))
        "hasFields", JBool (safe (fun () -> u.HasFields) false)
        "fields", JArray [ for f in sortFields (safe (fun () -> u.Fields) null) -> fieldRefToJ depth f ]
        "accessibility", (match safeOpt (fun () -> u.Accessibility) with Some a -> accessibilityToJ a | None -> JNull)
        "attributes", attrFormatsToJ depth (safe (fun () -> u.Attributes) null)
    ]

and private valueToJ (depth: int) (v: FSharpMemberOrFunctionOrValue) : J =
    let literalJ =
        match safe (fun () -> v.LiteralValue) None with
        | Some x -> objValueToJ (depth + 1) x
        | None -> JNull
    let groups =
        safe (fun () ->
            v.CurriedParameterGroups
            |> Seq.map (fun group -> JArray [ for p in group -> paramToJ depth p ])
            |> Seq.toList) []
    let retParam =
        match safeOpt (fun () -> v.ReturnParameter) with
        | Some p -> paramToJ depth p
        | None -> JNull
    JObject (valueCorePairs depth v @ [
        "curriedParameterGroups", JArray groups
        "returnParameter", retParam
        "literalValue", literalJ
    ])

and private entityCorePairs (depth: int) (e: FSharpEntity) : (string * J) list =
    let baseTypeJ =
        match safeOpt (fun () -> e.BaseType) with
        | Some (Some t) -> typeToJ (depth + 1) t
        | _ -> JNull
    let abbrevJ =
        if safe (fun () -> e.IsFSharpAbbreviation) false then
            match safeOpt (fun () -> e.AbbreviatedType) with
            | Some t -> typeToJ (depth + 1) t
            | None -> JNull
        else JNull
    [
        "fullName", JString (safe (fun () -> e.FullName) "")
        "compiledName", JString (safe (fun () -> e.CompiledName) "")
        "logicalName", JString (safe (fun () -> e.LogicalName) "")
        "displayName", JString (safe (fun () -> e.DisplayName) "")
        "qualifiedName", stringOptionToJ (safe (fun () -> e.QualifiedName) None)
        "basicQualifiedName", stringOptionToJ (safe (fun () -> e.BasicQualifiedName) None)
        "accessPath", JString (safe (fun () -> e.AccessPath) "")
        "namespace", stringOptionToJ (safe (fun () -> e.Namespace) None)
        "declarationLocation", rangeToJ (safe (fun () -> e.DeclarationLocation) range0)
        "accessibility", (match safeOpt (fun () -> e.Accessibility) with Some a -> accessibilityToJ a | None -> JNull)
        "representationAccessibility", (match safeOpt (fun () -> e.RepresentationAccessibility) with Some a -> accessibilityToJ a | None -> JNull)
        "isFSharpRecord", JBool (safe (fun () -> e.IsFSharpRecord) false)
        "isFSharpUnion", JBool (safe (fun () -> e.IsFSharpUnion) false)
        "isFSharpModule", JBool (safe (fun () -> e.IsFSharpModule) false)
        "isFSharpExceptionDeclaration", JBool (safe (fun () -> e.IsFSharpExceptionDeclaration) false)
        "isFSharpAbbreviation", JBool (safe (fun () -> e.IsFSharpAbbreviation) false)
        "isValueType", JBool (safe (fun () -> e.IsValueType) false)
        "isClass", JBool (safe (fun () -> e.IsClass) false)
        "isInterface", JBool (safe (fun () -> e.IsInterface) false)
        "isEnum", JBool (safe (fun () -> e.IsEnum) false)
        "isDelegate", JBool (safe (fun () -> e.IsDelegate) false)
        "isAbstractClass", JBool (safe (fun () -> e.IsAbstractClass) false)
        "isMeasure", JBool (safe (fun () -> e.IsMeasure) false)
        "isByRef", JBool (safe (fun () -> e.IsByRef) false)
        "isOpaque", JBool (safe (fun () -> e.IsOpaque) false)
        "isArrayType", JBool (safe (fun () -> e.IsArrayType) false)
        "arrayRank", JInt (int64 (safe (fun () -> e.ArrayRank) 0))
        "isAttributeType", JBool (safe (fun () -> e.IsAttributeType) false)
        "isNamespace", JBool (safe (fun () -> e.IsNamespace) false)
        "hasFSharpModuleSuffix", JBool (safe (fun () -> e.HasFSharpModuleSuffix) false)
        "hasAssemblyCodeRepresentation", JBool (safe (fun () -> e.HasAssemblyCodeRepresentation) false)
        "isFSharp", JBool (safe (fun () -> e.IsFSharp) false)
        "isUnresolved", JBool (safe (fun () -> e.IsUnresolved) false)
        "attributes", JArray [ for a in sortAttrs (safe (fun () -> e.Attributes) null) -> attributeToJ depth a ]
        "genericParameters", JArray [ for gp in safe (fun () -> e.GenericParameters |> Seq.toList) [] -> genericParamToJ depth gp ]
        "baseType", baseTypeJ
        "declaredInterfaces", JArray [
            for t in (safe (fun () -> e.DeclaredInterfaces |> Seq.toList) [] |> List.sortBy (fun t -> safe (fun () -> t.Format(displayContext)) "")) ->
                typeToJ (depth + 1) t
        ]
        "fsharpFields", JArray [ for f in sortFields (safe (fun () -> e.FSharpFields) null) -> fieldToJ depth f ]
        "unionCases", JArray [ for u in sortUnionCases (safe (fun () -> e.UnionCases) null) -> unionCaseToJ depth u ]
        "abbreviatedType", abbrevJ
    ]

and private entityToJ (depth: int) (e: FSharpEntity) : J =
    if depth > 16 then
        JObject [ "fullName", JString (safe (fun () -> e.FullName) ""); "truncated", JBool true ]
    else
        JObject (entityCorePairs depth e @ [
            "membersFunctionsAndValues", JArray [ for m in sortValues (safe (fun () -> e.MembersFunctionsAndValues) null) -> valueToJ (depth + 1) m ]
            "nestedEntities", JArray [
                for n in (safe (fun () -> e.NestedEntities |> Seq.toList) [] |> List.sortBy (fun n -> safe (fun () -> n.FullName) "")) ->
                    entityToJ (depth + 1) n
            ]
        ])

and private entityHeaderToJ (depth: int) (e: FSharpEntity) : J =
    JObject (entityCorePairs depth e)

and private signatureToJ (depth: int) (s: FSharpAssemblySignature) : J =
    JObject [
        "attributes", JArray [ for a in sortAttrs (safe (fun () -> s.Attributes) null) -> attributeToJ depth a ]
        "entities", JArray [
            for e in (safe (fun () -> s.Entities |> Seq.toList) [] |> List.sortBy (fun e -> safe (fun () -> e.FullName) "")) ->
                entityToJ depth e
        ]
    ]

// ---------------------------------------------------------------------------
// Typed expression serialization (FSharpExprPatterns)
// ---------------------------------------------------------------------------

let private abstractParamToJ (depth: int) (p: FSharpAbstractParameter) : J =
    let typeJ =
        match safeOpt (fun () -> p.Type) with
        | Some t -> typeToJ (depth + 1) t
        | None -> JNull
    JObject [
        "name", stringOptionToJ (safe (fun () -> p.Name) None)
        "type", typeJ
        "isInArg", JBool (safe (fun () -> p.IsInArg) false)
        "isOutArg", JBool (safe (fun () -> p.IsOutArg) false)
        "isOptionalArg", JBool (safe (fun () -> p.IsOptionalArg) false)
        "attributes", JArray [ for a in sortAttrs (safe (fun () -> p.Attributes) null) -> attributeToJ depth a ]
    ]

let private abstractSignatureToJ (depth: int) (s: FSharpAbstractSignature) : J =
    JObject [
        "name", JString (safe (fun () -> s.Name) "")
        "declaringType", (match safeOpt (fun () -> s.DeclaringType) with Some t -> typeToJ (depth + 1) t | None -> JNull)
        "declaringTypeGenericParameters", JArray [ for gp in safe (fun () -> s.DeclaringTypeGenericParameters |> Seq.toList) [] -> genericParamToJ depth gp ]
        "methodGenericParameters", JArray [ for gp in safe (fun () -> s.MethodGenericParameters |> Seq.toList) [] -> genericParamToJ depth gp ]
        "abstractArguments", JArray [
            for group in safe (fun () -> s.AbstractArguments |> Seq.toList) [] ->
                JArray [ for p in group -> abstractParamToJ depth p ]
        ]
        "abstractReturnType", (match safeOpt (fun () -> s.AbstractReturnType) with Some t -> typeToJ (depth + 1) t | None -> JNull)
    ]

let rec private exprToJ (depth: int) (e: FSharpExpr) : J =
    if depth > 256 then
        JObject [
            "kind", JString "Truncated"
            "range", rangeToJ e.Range
            "type", typeToJ (depth + 1) e.Type
        ]
    else
        let mk kind fields =
            JObject (("kind", JString kind) :: ("range", rangeToJ e.Range) :: ("type", typeToJ (depth + 1) e.Type) :: fields)
        let optE (o: FSharpExpr option) =
            match o with Some x -> exprToJ (depth + 1) x | None -> JNull
        let listE (xs: FSharpExpr seq) =
            JArray [ for x in xs -> exprToJ (depth + 1) x ]
        let listT (xs: FSharpType seq) =
            JArray [ for x in xs -> typeToJ (depth + 1) x ]
        let listV (xs: FSharpMemberOrFunctionOrValue seq) =
            JArray [ for x in xs -> valueRefToJ (depth + 1) x ]
        let dbg (d: obj) = Oracle.GenericDump.valueToJ 0 d
        let objOptE (o: FSharpExpr option) = optE o
        match e with
        | DebugPoint (dp, body) ->
            mk "DebugPoint" [ "debugPoint", dbg (box dp); "body", exprToJ (depth + 1) body ]
        | FSharpExprPatterns.Value v ->
            mk "Value" [ "value", valueRefToJ (depth + 1) v ]
        | Const (v, ty) ->
            mk "Const" [ "value", objValueToJ (depth + 1) v; "constType", typeToJ (depth + 1) ty ]
        | TypeLambda (gps, body) ->
            mk "TypeLambda" [
                "genericParameters", JArray [ for gp in gps -> genericParamToJ (depth + 1) gp ]
                "body", exprToJ (depth + 1) body
            ]
        | Lambda (v, body) ->
            mk "Lambda" [ "param", valueRefToJ (depth + 1) v; "body", exprToJ (depth + 1) body ]
        | Application (func, tys, args) ->
            mk "Application" [
                "func", exprToJ (depth + 1) func
                "typeArgs", listT tys
                "args", listE args
            ]
        | IfThenElse (guard, thenE, elseE) ->
            mk "IfThenElse" [
                "guard", exprToJ (depth + 1) guard
                "then", exprToJ (depth + 1) thenE
                "else", exprToJ (depth + 1) elseE
            ]
        | Let ((v, bindExpr, dp), body) ->
            mk "Let" [
                "binding", JObject [
                    "var", valueRefToJ (depth + 1) v
                    "expr", exprToJ (depth + 1) bindExpr
                    "debugPoint", dbg (box dp)
                ]
                "body", exprToJ (depth + 1) body
            ]
        | LetRec (bindings, body) ->
            mk "LetRec" [
                "bindings", JArray [
                    for (v, bindExpr, dp) in bindings ->
                        JObject [
                            "var", valueRefToJ (depth + 1) v
                            "expr", exprToJ (depth + 1) bindExpr
                            "debugPoint", dbg (box dp)
                        ]
                ]
                "body", exprToJ (depth + 1) body
            ]
        | NewRecord (ty, args) ->
            mk "NewRecord" [ "recordType", typeToJ (depth + 1) ty; "args", listE args ]
        | NewAnonRecord (ty, args) ->
            mk "NewAnonRecord" [ "recordType", typeToJ (depth + 1) ty; "args", listE args ]
        | NewUnionCase (ty, case, args) ->
            mk "NewUnionCase" [
                "unionType", typeToJ (depth + 1) ty
                "case", unionCaseRefToJ (depth + 1) case
                "args", listE args
            ]
        | NewTuple (ty, args) ->
            mk "NewTuple" [ "tupleType", typeToJ (depth + 1) ty; "args", listE args ]
        | TupleGet (ty, idx, tupleExpr) ->
            mk "TupleGet" [ "tupleType", typeToJ (depth + 1) ty; "index", JInt (int64 idx); "expr", exprToJ (depth + 1) tupleExpr ]
        | CallWithWitnesses (objOpt, memberOrFunc, typeArgs1, typeArgs2, witnessArgs, argExprs) ->
            // Check whether the compiler supplied a witness list by inspecting the
            // active pattern's sixth field: FCS returns (witnessArgs, argExprs).
            mk "Call" [
                "obj", objOptE objOpt
                "member", valueRefToJ (depth + 1) memberOrFunc
                "typeArgs1", listT typeArgs1
                "typeArgs2", listT typeArgs2
                "witnessArgs", listE witnessArgs
                "args", listE argExprs
            ]
        | NewObject (ctor, typeArgs, args) ->
            mk "NewObject" [
                "constructor", valueRefToJ (depth + 1) ctor
                "typeArgs", listT typeArgs
                "args", listE args
            ]
        | FSharpFieldGet (objOpt, ty, field) ->
            mk "FSharpFieldGet" [
                "obj", objOptE objOpt
                "recordOrClassType", typeToJ (depth + 1) ty
                "field", fieldRefToJ (depth + 1) field
            ]
        | AnonRecordGet (expr, ty, idx) ->
            mk "AnonRecordGet" [
                "expr", exprToJ (depth + 1) expr
                "recordType", typeToJ (depth + 1) ty
                "fieldIndex", JInt (int64 idx)
            ]
        | FSharpFieldSet (objOpt, ty, field, value) ->
            mk "FSharpFieldSet" [
                "obj", objOptE objOpt
                "recordOrClassType", typeToJ (depth + 1) ty
                "field", fieldRefToJ (depth + 1) field
                "value", exprToJ (depth + 1) value
            ]
        | UnionCaseGet (expr, ty, case, field) ->
            mk "UnionCaseGet" [
                "expr", exprToJ (depth + 1) expr
                "unionType", typeToJ (depth + 1) ty
                "case", unionCaseRefToJ (depth + 1) case
                "field", fieldRefToJ (depth + 1) field
            ]
        | UnionCaseSet (expr, ty, case, field, value) ->
            mk "UnionCaseSet" [
                "expr", exprToJ (depth + 1) expr
                "unionType", typeToJ (depth + 1) ty
                "case", unionCaseRefToJ (depth + 1) case
                "field", fieldRefToJ (depth + 1) field
                "value", exprToJ (depth + 1) value
            ]
        | UnionCaseTag (expr, ty) ->
            mk "UnionCaseTag" [ "expr", exprToJ (depth + 1) expr; "unionType", typeToJ (depth + 1) ty ]
        | UnionCaseTest (expr, ty, case) ->
            mk "UnionCaseTest" [
                "expr", exprToJ (depth + 1) expr
                "unionType", typeToJ (depth + 1) ty
                "case", unionCaseRefToJ (depth + 1) case
            ]
        | NewArray (ty, args) ->
            mk "NewArray" [ "arrayType", typeToJ (depth + 1) ty; "args", listE args ]
        | Coerce (ty, expr) ->
            mk "Coerce" [ "targetType", typeToJ (depth + 1) ty; "expr", exprToJ (depth + 1) expr ]
        | Quote expr ->
            mk "Quote" [ "expr", exprToJ (depth + 1) expr ]
        | TypeTest (ty, expr) ->
            mk "TypeTest" [ "testType", typeToJ (depth + 1) ty; "expr", exprToJ (depth + 1) expr ]
        | Sequential (first, second) ->
            mk "Sequential" [ "first", exprToJ (depth + 1) first; "second", exprToJ (depth + 1) second ]
        | FastIntegerForLoop (start, limit, consume, isUp, dpFor, dpIn) ->
            mk "FastIntegerForLoop" [
                "start", exprToJ (depth + 1) start
                "limit", exprToJ (depth + 1) limit
                "consume", exprToJ (depth + 1) consume
                "isUp", JBool isUp
                "debugPointFor", dbg (box dpFor)
                "debugPointInOrTo", dbg (box dpIn)
            ]
        | WhileLoop (guard, body, dpWhile) ->
            mk "WhileLoop" [
                "guard", exprToJ (depth + 1) guard
                "body", exprToJ (depth + 1) body
                "debugPoint", dbg (box dpWhile)
            ]
        | TryFinally (body, finalizeExpr, dpTry, dpFinally) ->
            mk "TryFinally" [
                "body", exprToJ (depth + 1) body
                "finally", exprToJ (depth + 1) finalizeExpr
                "debugPointTry", dbg (box dpTry)
                "debugPointFinally", dbg (box dpFinally)
            ]
        | TryWith (body, var1, expr1, catchVar, catchExpr, dpTry, dpWith) ->
            mk "TryWith" [
                "body", exprToJ (depth + 1) body
                "var1", valueRefToJ (depth + 1) var1
                "expr1", exprToJ (depth + 1) expr1
                "catchVar", valueRefToJ (depth + 1) catchVar
                "catchExpr", exprToJ (depth + 1) catchExpr
                "debugPointTry", dbg (box dpTry)
                "debugPointWith", dbg (box dpWith)
            ]
        | NewDelegate (ty, expr) ->
            mk "NewDelegate" [ "delegateType", typeToJ (depth + 1) ty; "expr", exprToJ (depth + 1) expr ]
        | DefaultValue ty ->
            mk "DefaultValue" [ "defaultType", typeToJ (depth + 1) ty ]
        | AddressSet (lhs, rhs) ->
            mk "AddressSet" [ "lvalue", exprToJ (depth + 1) lhs; "rvalue", exprToJ (depth + 1) rhs ]
        | ValueSet (v, value) ->
            mk "ValueSet" [ "valueRef", valueRefToJ (depth + 1) v; "value", exprToJ (depth + 1) value ]
        | AddressOf expr ->
            mk "AddressOf" [ "expr", exprToJ (depth + 1) expr ]
        | ThisValue ty ->
            mk "ThisValue" [ "thisType", typeToJ (depth + 1) ty ]
        | BaseValue ty ->
            mk "BaseValue" [ "baseType", typeToJ (depth + 1) ty ]
        | ILAsm (asmCode, typeArgs, argExprs) ->
            mk "ILAsm" [ "asmCode", JString asmCode; "typeArgs", listT typeArgs; "argExprs", listE argExprs ]
        | ILFieldGet (objOpt, fieldType, fieldName) ->
            mk "ILFieldGet" [ "obj", objOptE objOpt; "fieldType", typeToJ (depth + 1) fieldType; "fieldName", JString fieldName ]
        | ILFieldSet (objOpt, fieldType, fieldName, value) ->
            mk "ILFieldSet" [
                "obj", objOptE objOpt
                "fieldType", typeToJ (depth + 1) fieldType
                "fieldName", JString fieldName
                "value", exprToJ (depth + 1) value
            ]
        | ObjectExpr (ty, baseCall, overrides, interfaces) ->
            let overrideToJ (o: FSharpObjectExprOverride) =
                JObject [
                    "signature", abstractSignatureToJ (depth + 1) o.Signature
                    "genericParameters", JArray [ for gp in o.GenericParameters -> genericParamToJ (depth + 1) gp ]
                    "curriedParameterGroups", JArray [
                        for group in o.CurriedParameterGroups -> JArray [ for p in group -> valueRefToJ (depth + 1) p ]
                    ]
                    "body", exprToJ (depth + 1) o.Body
                ]
            mk "ObjectExpr" [
                "objectType", typeToJ (depth + 1) ty
                "baseCall", exprToJ (depth + 1) baseCall
                "overrides", JArray [ for o in overrides -> overrideToJ o ]
                "interfaces", JArray [
                    for (ity, os) in interfaces ->
                        JObject [
                            "interfaceType", typeToJ (depth + 1) ity
                            "overrides", JArray [ for o in os -> overrideToJ o ]
                        ]
                ]
            ]
        | DecisionTree (inputExpr, targets) ->
            mk "DecisionTree" [
                "input", exprToJ (depth + 1) inputExpr
                "targets", JArray [
                    for (vars, body) in targets ->
                        JObject [
                            "bindings", JArray [ for v in vars -> valueRefToJ (depth + 1) v ]
                            "body", exprToJ (depth + 1) body
                        ]
                ]
            ]
        | DecisionTreeSuccess (idx, exprs) ->
            mk "DecisionTreeSuccess" [ "targetIndex", JInt (int64 idx); "args", listE exprs ]
        | TraitCall (sourceTypes, traitName, memberFlags, typeArgs, argTypes, argExprs) ->
            mk "TraitCall" [
                "sourceTypes", listT sourceTypes
                "traitName", JString traitName
                "memberFlags", dbg (box memberFlags)
                "typeArgs", listT typeArgs
                "argTypes", listT argTypes
                "args", listE argExprs
            ]
        | WitnessArg n ->
            mk "WitnessArg" [ "index", JInt (int64 n) ]
        | _ ->
            mk "Unknown" [ "display", JString (safe (fun () -> sprintf "%A" e) "<unprintable>") ]

let rec private declarationToJ (depth: int) (d: FSharpImplementationFileDeclaration) : J =
    match d with
    | FSharpImplementationFileDeclaration.Entity (entity, subDecls) ->
        JObject [
            "kind", JString "Entity"
            "entity", entityHeaderToJ depth entity
            "declarations", JArray [ for sub in subDecls -> declarationToJ (depth + 1) sub ]
        ]
    | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue (v, curriedArgs, body) ->
        JObject [
            "kind", JString "MemberOrFunctionOrValue"
            "value", valueToJ depth v
            "curriedArgs", JArray [
                for group in curriedArgs -> JArray [ for a in group -> valueRefToJ (depth + 1) a ]
            ]
            "body", exprToJ (depth + 1) body
        ]
    | FSharpImplementationFileDeclaration.InitAction action ->
        JObject [
            "kind", JString "InitAction"
            "body", exprToJ (depth + 1) action
        ]

let private fileToJ (depth: int) (f: FSharpImplementationFileContents) : J =
    JObject [
        "fileName", JString (safe (fun () -> f.FileName) "")
        "qualifiedName", JString (safe (fun () -> f.QualifiedName) "")
        "isScript", JBool (safe (fun () -> f.IsScript) false)
        "hasExplicitEntryPoint", JBool (safe (fun () -> f.HasExplicitEntryPoint) false)
        "declarations", JArray [ for d in safe (fun () -> f.Declarations |> Seq.toList) [] -> declarationToJ depth d ]
    ]

// ---------------------------------------------------------------------------
// Command entry point
// ---------------------------------------------------------------------------

let run (opts: TypedTreeOptions) : int =
    if opts.Inputs.IsEmpty then failwith "typedtree requires a .fsproj or one or more source files"
    let isProjectFile (p: string) =
        let ext = Path.GetExtension(p).ToLowerInvariant()
        ext = ".fsproj" || ext = ".csproj" || ext = ".vbproj"
    let isSolutionFile (p: string) =
        let ext = Path.GetExtension(p).ToLowerInvariant()
        ext = ".sln" || ext = ".slnx"
    let projectPath, projectInfo =
        match opts.Inputs with
        | [p] when isSolutionFile p ->
            failwithf "solution files are not supported by the oracle; pass a .fsproj or a list of files: %s" p
        | [p] when isProjectFile p ->
            let full = Path.GetFullPath p
            let info = readProject full
            for w in info.Warnings do eprintfn "warning: %s" w
            Some full, Some info
        | inputs ->
            let files =
                inputs
                |> List.map (fun f ->
                    let full = Path.GetFullPath f
                    if not (File.Exists full) then failwithf "source file not found: %s" f
                    full)
            let firstDir = Path.GetDirectoryName files.Head
            let proj = Path.Combine(firstDir, Path.GetFileName(files.Head) + ".oracle.fsproj")
            None, Some {
                SourceFiles = files
                References = []
                Defines = []
                LangVersion = None
                Target = "library"
                Optimize = None
                ExtraFscArgs = []
                Warnings = []
            }
    let info = projectInfo.Value
    let projFile =
        match projectPath with
        | Some p -> p
        | None ->
            let firstDir = Path.GetDirectoryName info.SourceFiles.Head
            Path.Combine(firstDir, Path.GetFileName(info.SourceFiles.Head) + ".oracle.fsproj")
    let explicitRefs = opts.Refs |> List.collect expandRefPath
    let fsCore = findFSharpCore opts.FSharpCore
    let frameworkRefs =
        if opts.NoFramework then []
        else
            match opts.FrameworkRefDir with
            | Some dir ->
                let full = Path.GetFullPath dir
                if not (Directory.Exists full) then failwithf "framework reference directory not found: %s" dir
                Directory.GetFiles(full, "*.dll")
                |> Array.sortWith (fun a b -> String.CompareOrdinal(Path.GetFileName a, Path.GetFileName b))
                |> Array.toList
            | None -> getFrameworkRefs ()
    let orderedRefs =
        (info.References |> List.map Path.GetFullPath)
        @ (explicitRefs |> List.map Path.GetFullPath)
        @ [ fsCore ]
        @ frameworkRefs
    let seenRefNames = HashSet<string>(StringComparer.OrdinalIgnoreCase)
    let refs =
        orderedRefs
        |> List.filter (fun p -> seenRefNames.Add(Path.GetFileNameWithoutExtension p))
    let defines =
        (info.Defines @ opts.Defines)
        |> List.map (fun d -> d.Trim())
        |> List.filter (fun d -> d.Length > 0)
        |> List.distinct
    let langVersion = opts.LangVersion |> Option.orElse info.LangVersion
    let target = opts.Target |> Option.defaultValue info.Target
    let optimize = defaultArg (opts.Optimize |> Option.orElse info.Optimize) true
    let extraArgs = info.ExtraFscArgs @ opts.ExtraFscArgs
    let argv =
        [
            yield "--simpleresolution"
            yield "--noframework"
            yield "--targetprofile:netcore"
            yield "--target:" + target
            if optimize then yield "--optimize+" else yield "--optimize-"
            for d in defines do yield "--define:" + d
            match langVersion with Some v -> yield "--langversion:" + v | None -> ()
            for a in extraArgs do yield a
            for r in refs do yield "-r:" + r
            for f in info.SourceFiles do yield f
        ]
    let checker = FSharpChecker.Create(keepAssemblyContents = true)
    let options = checker.GetProjectOptionsFromCommandLineArgs(projFile, Array.ofList argv)
    let results = checker.ParseAndCheckProject(options) |> Async.RunSynchronously
    let diags = results.Diagnostics |> Array.toList
    for d in diags do
        eprintfn "%s" (diagToText d)
    let contentsOpt =
        try
            Some (if opts.OptimizedDump then results.GetOptimizedAssemblyContents() else results.AssemblyContents)
        with _ -> None
    let signatureOpt =
        try Some results.AssemblySignature with _ -> None
    let output =
        JObject [
            "projectFile", JString projFile
            "sourceFiles", JArray (info.SourceFiles |> List.map JString)
            "options", JObject [
                "target", JString target
                "optimize", JBool optimize
                "langVersion", (match langVersion with Some v -> JString v | None -> JNull)
                "defines", JArray (defines |> List.map JString)
                "references", JArray (refs |> List.map JString)
                "contents", JString (if opts.OptimizedDump then "optimized" else "checked")
            ]
            "diagnostics", JArray (diags |> List.map diagToJ)
            "signature", (match signatureOpt with Some s -> signatureToJ 0 s | None -> JNull)
            "implementationFiles", (match contentsOpt with
                                     | Some c -> JArray [ for f in safe (fun () -> c.ImplementationFiles |> Seq.toList) [] -> fileToJ 0 f ]
                                     | None -> JArray [])
        ]
    if opts.Json then printfn "%s" (renderCompact output)
    else printf "%s" (renderPretty output)
    if hasErrors diags then 1 else 0
