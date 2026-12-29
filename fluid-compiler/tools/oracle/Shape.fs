module Oracle.Shape

open System
open System.Collections
open System.Collections.Generic
open System.Globalization
open System.IO
open System.Reflection
open Oracle.Json
open Oracle.Common

// ---------------------------------------------------------------------------
// Model
// ---------------------------------------------------------------------------

type AttrArg =
    {
        Name: string option
        MemberKind: string option
        TypeDisplay: string
        Value: J
    }

type Attr =
    {
        TypeName: string
        Args: AttrArg list
        NamedArgs: AttrArg list
    }

type Mapping =
    {
        Kind: int
        KindName: string
        SourceConstruct: string
        NonPublic: bool
        SequenceNumber: int
        VariantNumber: int
        ResourceName: string option
        TypeDefinitions: string list
    }

type Repr =
    {
        Flags: int
        Names: string list
    }

type GenericParamShape =
    {
        Name: string
        Position: int
        Attributes: int
        AttributeNames: string list
        Constraints: string list
        CustomAttributes: Attr list
    }

type ParamShape =
    {
        Name: string option
        Type: string
        IsOut: bool
        IsIn: bool
        IsOptional: bool
        HasDefaultValue: bool
        DefaultValue: J option
        CustomAttributes: Attr list
    }

type FieldShape =
    {
        Name: string
        FieldType: string
        Visibility: string
        IsStatic: bool
        IsInitOnly: bool
        IsLiteral: bool
        IsNotSerialized: bool
        IsSpecialName: bool
        Constant: J option
        CustomAttributes: Attr list
        Mapping: Mapping option
        Repr: Repr option
    }

type PropertyShape =
    {
        Name: string
        PropertyType: string
        Visibility: string
        IsStatic: bool
        IsIndexer: bool
        Getter: string option
        Setter: string option
        IndexParameters: ParamShape list
        CustomAttributes: Attr list
        Mapping: Mapping option
        Repr: Repr option
    }

type MethodShape =
    {
        Name: string
        ReturnType: string
        Visibility: string
        IsStatic: bool
        IsAbstract: bool
        IsVirtual: bool
        IsFinal: bool
        IsSpecialName: bool
        IsConstructor: bool
        IsHideBySig: bool
        GenericParameters: GenericParamShape list
        Parameters: ParamShape list
        ReturnCustomAttributes: Attr list
        CustomAttributes: Attr list
        Mapping: Mapping option
        Repr: Repr option
    }

type EventShape =
    {
        Name: string
        EventHandlerType: string
        Visibility: string
        IsStatic: bool
        AddMethod: string option
        RemoveMethod: string option
        CustomAttributes: Attr list
        Mapping: Mapping option
    }

type FSharpFieldShape =
    {
        Name: string
        Type: string
        SequenceNumber: int
        VariantNumber: int
        OwnerKind: string
        CustomAttributes: Attr list
        Mapping: Mapping
    }

type UnionCaseShape =
    {
        Name: string
        SequenceNumber: int
        NestedType: string option
        MakerMember: string option
        Fields: FSharpFieldShape list
        CustomAttributes: Attr list
        Mapping: Mapping option
    }

type TypeShape =
    {
        FullName: string
        Namespace: string option
        Name: string
        Visibility: string
        Kind: string
        FSharpKind: string option
        IsAbstract: bool
        IsSealed: bool
        IsGenericTypeDefinition: bool
        IsNested: bool
        DeclaringType: string option
        BaseType: string option
        Interfaces: string list
        GenericParameters: GenericParamShape list
        CustomAttributes: Attr list
        Mapping: Mapping option
        Repr: Repr option
        Fields: FieldShape list
        Properties: PropertyShape list
        Methods: MethodShape list
        Events: EventShape list
        NestedTypes: string list
        FSharpFields: FSharpFieldShape list
        UnionCases: UnionCaseShape list
    }

type AssemblyShape =
    {
        Path: string
        Name: string
        Version: string option
        CustomAttributes: Attr list
        Types: TypeShape list
        LoaderErrors: string list
    }

// ---------------------------------------------------------------------------
// Reflection helpers
// ---------------------------------------------------------------------------

let private allInstanceAndStatic = BindingFlags.Public ||| BindingFlags.NonPublic ||| BindingFlags.Instance ||| BindingFlags.Static
let private allDeclared = allInstanceAndStatic ||| BindingFlags.DeclaredOnly

let private safe (f: unit -> 'a) (d: 'a) =
    try f () with _ -> d

let rec typeDisplay (t: Type) : string =
    if isNull t then ""
    elif t.IsGenericParameter then t.Name
    elif t.IsArray then
        let rank = t.GetArrayRank()
        let elem = typeDisplay (t.GetElementType())
        elem + "[" + String(',', rank - 1) + "]"
    elif t.IsByRef then
        typeDisplay (t.GetElementType()) + "&"
    elif t.IsPointer then
        typeDisplay (t.GetElementType()) + "*"
    elif t.IsGenericType then
        let def = t.GetGenericTypeDefinition()
        let rawName = match def.FullName with null -> def.Name | s -> s
        let tick = rawName.IndexOf('`')
        let baseName = if tick >= 0 then rawName.Substring(0, tick) else rawName
        let args = t.GetGenericArguments() |> Array.map typeDisplay
        baseName + "<" + String.Join(", ", args) + ">"
    else
        match t.FullName with
        | null -> t.Name
        | s -> s

let private typeName (t: Type) : string =
    if isNull t then ""
    else match t.FullName with null -> t.Name | s -> s

let private visibilityFromFlags (isPublic: bool) (isPrivate: bool) (isFamily: bool) (isAssembly: bool) (isFamAndAssem: bool) (isFamOrAssem: bool) =
    if isPublic then "public"
    elif isPrivate then "private"
    elif isFamOrAssem then "protected internal"
    elif isFamily then "protected"
    elif isAssembly then "internal"
    elif isFamAndAssem then "private protected"
    else "private"

let private typeVisibility (t: Type) =
    if t.IsNested then
        visibilityFromFlags t.IsNestedPublic t.IsNestedPrivate t.IsNestedFamily t.IsNestedAssembly t.IsNestedFamANDAssem t.IsNestedFamORAssem
    else
        visibilityFromFlags t.IsPublic false false (not t.IsPublic) false false

let private methodVisibility (m: MethodBase) =
    if m.IsPublic then "public"
    elif m.IsPrivate then "private"
    elif m.IsFamily then "protected"
    elif m.IsAssembly then "internal"
    elif m.IsFamilyAndAssembly then "private protected"
    elif m.IsFamilyOrAssembly then "protected internal"
    else "private"

let private fieldVisibility (f: FieldInfo) =
    if f.IsPublic then "public"
    elif f.IsPrivate then "private"
    elif f.IsFamily then "protected"
    elif f.IsAssembly then "internal"
    elif f.IsFamilyAndAssembly then "private protected"
    elif f.IsFamilyOrAssembly then "protected internal"
    else "private"

let private visibilityRank = function
    | "public" -> 4
    | "protected internal" -> 3
    | "internal" -> 2
    | "private protected" -> 2
    | "protected" -> 1
    | _ -> 0

let private mostVisible (a: string) (b: string) = if visibilityRank a >= visibilityRank b then a else b

let private sourceConstructName (kind: int) =
    match kind &&& 31 with
    | 0 -> "None"
    | 1 -> "SumType"
    | 2 -> "RecordType"
    | 3 -> "ObjectType"
    | 4 -> "Field"
    | 5 -> "Exception"
    | 6 -> "Closure"
    | 7 -> "Module"
    | 8 -> "UnionCase"
    | 9 -> "Value"
    | n -> sprintf "Unknown(%d)" n

let private sourceConstructKindName (raw: int) =
    let baseName = sourceConstructName raw
    if (raw &&& 32) <> 0 then baseName + "|NonPublicRepresentation" else baseName

let private representationFlagNames (raw: int) =
    let names =
        [
            if (raw &&& 1) <> 0 then "Static"
            if (raw &&& 2) <> 0 then "Instance"
            if (raw &&& 4) <> 0 then "ModuleSuffix"
            if (raw &&& 8) <> 0 then "UseNullAsTrueValue"
            if (raw &&& 16) <> 0 then "Event"
        ]
    let knownBits = 1 ||| 2 ||| 4 ||| 8 ||| 16
    let extra = raw &&& ~~~knownBits
    let all = if extra <> 0 then names @ [ sprintf "Unknown(0x%x)" extra ] else names
    if all.IsEmpty then [ "None" ] else all

let private genericParamAttributeNames (raw: int) =
    let names =
        [
            if (raw &&& 1) <> 0 then "Covariant"
            if (raw &&& 2) <> 0 then "Contravariant"
            if (raw &&& 4) <> 0 then "ReferenceTypeConstraint"
            if (raw &&& 8) <> 0 then "NotNullableValueTypeConstraint"
            if (raw &&& 16) <> 0 then "DefaultConstructorConstraint"
            if (raw &&& 32) <> 0 then "AllowByRefLike"
        ]
    let knownBits = 1 ||| 2 ||| 4 ||| 8 ||| 16 ||| 32
    let extra = raw &&& ~~~knownBits
    let all = if extra <> 0 then names @ [ sprintf "Unknown(0x%x)" extra ] else names
    if all.IsEmpty then [ "None" ] else all

let rec private boxToAttrVal (declaredType: Type) (v: obj) : J =
    if isNull v then JNull
    else
        let vt = declaredType
        if not (isNull vt) && vt.IsEnum then
            try JInt (Convert.ToInt64(v, CultureInfo.InvariantCulture))
            with _ -> JString (v.ToString())
        elif v :? Type then JString (typeDisplay (v :?> Type))
        elif v :? string then JString (v :?> string)
        elif v :? bool then JBool (unbox<bool> v)
        elif v :? char then JString (string (unbox<char> v))
        elif v :? float32 then JFloat (float (unbox<float32> v))
        elif v :? double then JFloat (unbox<double> v)
        elif v :? sbyte then JInt (int64 (unbox<sbyte> v))
        elif v :? byte then JInt (int64 (unbox<byte> v))
        elif v :? int16 then JInt (int64 (unbox<int16> v))
        elif v :? uint16 then JInt (int64 (unbox<uint16> v))
        elif v :? int32 then JInt (int64 (unbox<int32> v))
        elif v :? uint32 then JInt (int64 (unbox<uint32> v))
        elif v :? int64 then JInt (unbox<int64> v)
        elif v :? uint64 then
            let u = unbox<uint64> v
            if u <= uint64 Int64.MaxValue then JInt (int64 u)
            else JString (u.ToString(CultureInfo.InvariantCulture))
        elif v :? decimal then JString ((unbox<decimal> v).ToString(CultureInfo.InvariantCulture))
        elif v :? IEnumerable && not (v :? string) then
            let et =
                if not (isNull vt) && vt.IsArray then vt.GetElementType()
                else typeof<obj>
            JArray [ for x in (v :?> IEnumerable) -> boxToAttrVal et x ]
        else JString (safe (fun () -> v.ToString()) (sprintf "<%s>" (typeName (v.GetType()))))

let rec private typedArgValue (ta: CustomAttributeTypedArgument) : J =
    let vt = ta.ArgumentType
    if isNull ta.Value then JNull
    elif not (isNull vt) && vt.IsArray then
        match ta.Value with
        | :? IEnumerable<CustomAttributeTypedArgument> as xs ->
            JArray [ for x in xs -> typedArgValue x ]
        | :? IEnumerable as xs ->
            let et = if isNull (vt.GetElementType()) then typeof<obj> else vt.GetElementType()
            JArray [ for x in xs -> boxToAttrVal et x ]
        | _ -> JNull
    else
        boxToAttrVal vt ta.Value

let private extractTypeList (ta: CustomAttributeTypedArgument) : string list =
    match ta.Value with
    | null -> []
    | :? IEnumerable<CustomAttributeTypedArgument> as xs ->
        [ for x in xs ->
            match x.Value with
            | :? Type as t -> typeDisplay t
            | v -> safe (fun () -> v.ToString()) "" ]
    | :? IEnumerable as xs ->
        [ for x in xs ->
            match x with
            | :? Type as t -> typeDisplay t
            | v -> safe (fun () -> v.ToString()) "" ]
    | v -> [ safe (fun () -> v.ToString()) "" ]

let private decodeMapping (ca: CustomAttributeData) : Mapping option =
    if isNull ca.AttributeType || ca.AttributeType.FullName <> "Microsoft.FSharp.Core.CompilationMappingAttribute" then None
    else
        try
            let rawArgs = ca.ConstructorArguments |> Seq.toList
            let asInt (i: int) =
                if i < rawArgs.Length && not (isNull rawArgs.[i].Value) then
                    Convert.ToInt32(rawArgs.[i].Value, CultureInfo.InvariantCulture)
                else 0
            let isStringArg (i: int) =
                i < rawArgs.Length && not (isNull rawArgs.[i].ArgumentType) && rawArgs.[i].ArgumentType.FullName = "System.String"
            let kind, variant, seqNo, resourceName, typeDefs =
                match rawArgs.Length with
                | 1 ->
                    asInt 0, 0, 0, None, []
                | 2 when isStringArg 0 ->
                    let rn = rawArgs.[0].Value |> Option.ofObj |> Option.map string
                    0, 0, 0, rn, extractTypeList rawArgs.[1]
                | 2 ->
                    asInt 0, 0, asInt 1, None, []
                | 3 ->
                    asInt 0, asInt 1, asInt 2, None, []
                | 5 ->
                    let rn = rawArgs.[3].Value |> Option.ofObj |> Option.map string
                    asInt 0, asInt 1, asInt 2, rn, extractTypeList rawArgs.[4]
                | _ ->
                    0, 0, 0, None, []
            Some {
                Kind = kind
                KindName = sourceConstructKindName kind
                SourceConstruct = sourceConstructName kind
                NonPublic = (kind &&& 32) <> 0
                SequenceNumber = seqNo
                VariantNumber = variant
                ResourceName = resourceName
                TypeDefinitions = typeDefs
            }
        with _ -> None

let private decodeRepr (ca: CustomAttributeData) : Repr option =
    if isNull ca.AttributeType || ca.AttributeType.FullName <> "Microsoft.FSharp.Core.CompilationRepresentationAttribute" then None
    else
        try
            let raw =
                ca.ConstructorArguments
                |> Seq.tryHead
                |> Option.map (fun a -> Convert.ToInt32(a.Value, CultureInfo.InvariantCulture))
                |> Option.defaultValue 0
            Some { Flags = raw; Names = representationFlagNames raw }
        with _ -> None

let private attrTypeName (ca: CustomAttributeData) : string =
    if isNull ca.AttributeType then "<unknown>"
    else typeDisplay ca.AttributeType

let private parseAttr (ca: CustomAttributeData) : Attr =
    let ctorParams =
        safe (fun () -> ca.Constructor.GetParameters()) [||]
    let ctorArgs =
        ca.ConstructorArguments
        |> Seq.mapi (fun i ta ->
            let pname =
                if i < ctorParams.Length && not (isNull ctorParams.[i].Name) then Some ctorParams.[i].Name else None
            { Name = pname
              MemberKind = None
              TypeDisplay = safe (fun () -> typeDisplay ta.ArgumentType) ""
              Value = typedArgValue ta })
        |> Seq.toList
    let namedArgs =
        ca.NamedArguments
        |> Seq.map (fun na ->
            { Name = Some na.MemberName
              MemberKind = Some (if na.IsField then "field" else "property")
              TypeDisplay = safe (fun () -> typeDisplay na.TypedValue.ArgumentType) ""
              Value = typedArgValue na.TypedValue })
        |> Seq.toList
    { TypeName = attrTypeName ca
      Args = ctorArgs
      NamedArgs = namedArgs }

let attrArgToJ (arg: AttrArg) : J =
    JObject [
        match arg.Name with Some n -> yield "name", JString n | None -> ()
        match arg.MemberKind with Some k -> yield "memberKind", JString k | None -> ()
        yield "type", JString arg.TypeDisplay
        yield "value", arg.Value
    ]

let attrToJ (a: Attr) : J =
    JObject [
        "type", JString a.TypeName
        "constructorArguments", JArray (a.Args |> List.map attrArgToJ)
        "namedArguments", JArray (a.NamedArgs |> List.map attrArgToJ)
    ]

let private attrToText (a: Attr) : string =
    let fmtArg (arg: AttrArg) =
        let prefix =
            match arg.Name with
            | Some n ->
                match arg.MemberKind with
                | Some k -> sprintf "%s %s=" k n
                | None -> sprintf "%s = " n
            | None -> ""
        prefix + renderCompact arg.Value
    let ctor = a.Args |> List.map fmtArg |> String.concat ", "
    let named =
        a.NamedArgs
        |> List.map (fun x -> sprintf "%s %s=%s" (defaultArg x.MemberKind "named") (defaultArg x.Name "?") (renderCompact x.Value))
    let all =
        match ctor, named with
        | "", [] -> ""
        | c, [] -> c
        | "", ns -> String.concat ", " ns
        | c, ns -> c + ", " + String.concat ", " ns
    a.TypeName + "(" + all + ")"

let private attrSortKey (a: Attr) = a.TypeName + "\u0000" + renderCompact (attrToJ a)

let private parseAttrs (datas: IEnumerable<CustomAttributeData>) : Attr list * Mapping option * Repr option =
    let parsed =
        try
            [ for ca in datas -> parseAttr ca, decodeMapping ca, decodeRepr ca ]
        with _ -> []
    let attrs = parsed |> List.map (fun (a, _, _) -> a) |> List.sortBy attrSortKey
    let mapping = parsed |> List.tryPick (fun (_, m, _) -> m)
    let repr = parsed |> List.tryPick (fun (_, _, r) -> r)
    attrs, mapping, repr

let private attrsOfMember (mi: MemberInfo) : Attr list * Mapping option * Repr option =
    parseAttrs (safe (fun () -> CustomAttributeData.GetCustomAttributes(mi)) ([||] : CustomAttributeData[]))

let private attrsOfParameter (pi: ParameterInfo) : Attr list =
    let (attrs, _, _) = parseAttrs (safe (fun () -> CustomAttributeData.GetCustomAttributes(pi)) ([||] : CustomAttributeData[]))
    attrs

let private attrsOfAssembly (a: Assembly) : Attr list * Mapping option * Repr option =
    parseAttrs (safe (fun () -> CustomAttributeData.GetCustomAttributes(a)) ([||] : CustomAttributeData[]))

let private defaultJOfParameter (pi: ParameterInfo) : bool * J option =
    try
        if pi.HasDefaultValue then
            let v = pi.DefaultValue
            true, Some (boxToAttrVal pi.ParameterType v)
        else false, None
    with _ -> false, None

let private paramShape (pi: ParameterInfo) : ParamShape =
    let hasDefault, defaultJ = defaultJOfParameter pi
    { Name = Option.ofObj pi.Name
      Type = safe (fun () -> typeDisplay pi.ParameterType) ""
      IsOut = pi.IsOut
      IsIn = pi.IsIn
      IsOptional = pi.IsOptional
      HasDefaultValue = hasDefault
      DefaultValue = defaultJ
      CustomAttributes = attrsOfParameter pi }

let private genericParamShape (gp: Type) : GenericParamShape =
    let attrsRaw = safe (fun () -> int gp.GenericParameterAttributes) 0
    let constraints =
        safe (fun () -> gp.GetGenericParameterConstraints() |> Array.map typeDisplay |> Array.distinct |> Array.sortWith (fun a b -> String.CompareOrdinal(a, b)) |> Array.toList) []
    let (attrs, _, _) =
        parseAttrs (safe (fun () -> CustomAttributeData.GetCustomAttributes(gp)) ([||] : CustomAttributeData[]))
    { Name = gp.Name
      Position = safe (fun () -> gp.GenericParameterPosition) -1
      Attributes = attrsRaw
      AttributeNames = genericParamAttributeNames attrsRaw
      Constraints = constraints
      CustomAttributes = attrs }

let private fsharpKindOfMapping (m: Mapping option) : string option =
    match m with
    | None -> None
    | Some m ->
        match m.SourceConstruct with
        | "SumType" -> Some "union"
        | "RecordType" -> Some "record"
        | "Exception" -> Some "exception"
        | "Module" -> Some "module"
        | "ObjectType" -> Some "class"
        | "Value" -> Some "value"
        | "Field" -> Some "field"
        | "UnionCase" -> Some "unionCase"
        | "Closure" -> Some "closure"
        | _ -> None

let private isDelegateType (t: Type) : bool =
    let rec loop (b: Type) =
        if isNull b then false
        elif b.FullName = "System.MulticastDelegate" then true
        else loop (safe (fun () -> b.BaseType) null)
    loop (safe (fun () -> t.BaseType) null)

let private typeKind (t: Type) : string =
    if t.IsInterface then "interface"
    elif t.IsEnum then "enum"
    elif t.IsValueType then "struct"
    elif isDelegateType t then "delegate"
    else "class"

// ---------------------------------------------------------------------------
// Collection
// ---------------------------------------------------------------------------

let private propertyAccessors (p: PropertyInfo) =
    let g = safe (fun () -> p.GetGetMethod(true)) null
    let s = safe (fun () -> p.GetSetMethod(true)) null
    Option.ofObj g, Option.ofObj s

let private propertyVisibility (p: PropertyInfo) : string =
    let g, s = propertyAccessors p
    match g, s with
    | Some g, Some s -> mostVisible (methodVisibility g) (methodVisibility s)
    | Some g, None -> methodVisibility g
    | None, Some s -> methodVisibility s
    | None, None -> "private"

let private propertyIsStatic (p: PropertyInfo) : bool =
    let g, s = propertyAccessors p
    match g, s with
    | Some g, _ -> g.IsStatic
    | None, Some s -> s.IsStatic
    | None, None -> false

let private fsharpFieldEntries (ownerKind: string) (attrs: Attr list) (mapping: Mapping option) (name: string) (typeStr: string) : FSharpFieldShape list =
    match mapping with
    | Some m when m.SourceConstruct = "Field" ->
        [ { Name = name
            Type = typeStr
            SequenceNumber = m.SequenceNumber
            VariantNumber = m.VariantNumber
            OwnerKind = ownerKind
            CustomAttributes = attrs
            Mapping = m } ]
    | _ -> []

let private methodSortKey (m: MethodShape) =
    let paramsText =
        m.Parameters
        |> List.map (fun p -> p.Type)
        |> String.concat ","
    sprintf "%s|%s|%d|%s|%s|%s" m.Name (if m.IsStatic then "S" else "I") m.GenericParameters.Length m.ReturnType paramsText (if m.IsConstructor then "c" else "m")

let private propertySortKey (p: PropertyShape) =
    let idx = p.IndexParameters |> List.map (fun x -> x.Type) |> String.concat ","
    sprintf "%s|%s|%s|%s" p.Name p.PropertyType idx (if p.IsStatic then "S" else "I")

let private fieldSortKey (f: FieldShape) = sprintf "%s|%s|%s" f.Name f.FieldType (if f.IsStatic then "S" else "I")

let rec private parseRawType (t: Type) : TypeShape =
    let attrs, mapping, repr = attrsOfMember t
    let genericParams =
        safe (fun () ->
            t.GetGenericArguments()
            |> Array.filter (fun x -> x.IsGenericParameter)
            |> Array.map genericParamShape
            |> Array.toList) []
    let interfaces =
        safe (fun () ->
            t.GetInterfaces()
            |> Array.map typeDisplay
            |> Array.distinct
            |> Array.sortWith (fun a b -> String.CompareOrdinal(a, b))
            |> Array.toList) []
    let nestedTypes =
        safe (fun () ->
            t.GetNestedTypes(BindingFlags.Public ||| BindingFlags.NonPublic)
            |> Array.map typeName
            |> Array.sortWith (fun a b -> String.CompareOrdinal(a, b))
            |> Array.toList) []
    let fields =
        safe (fun () -> t.GetFields(allDeclared)) [||]
        |> Array.map (fun f ->
            let fa, fm, fr = attrsOfMember f
            let constant =
                if f.IsLiteral then
                    try Some (boxToAttrVal f.FieldType (f.GetRawConstantValue()))
                    with _ ->
                        try Some (boxToAttrVal f.FieldType (f.GetValue(null)))
                        with _ -> None
                else None
            { Name = f.Name
              FieldType = safe (fun () -> typeDisplay f.FieldType) ""
              Visibility = fieldVisibility f
              IsStatic = f.IsStatic
              IsInitOnly = f.IsInitOnly
              IsLiteral = f.IsLiteral
              IsNotSerialized = ((int f.Attributes) &&& 0x80) <> 0
              IsSpecialName = f.IsSpecialName
              Constant = constant
              CustomAttributes = fa
              Mapping = fm
              Repr = fr })
        |> Array.sortBy fieldSortKey
        |> Array.toList
    let properties =
        safe (fun () -> t.GetProperties(allDeclared)) [||]
        |> Array.map (fun p ->
            let pa, pm, pr = attrsOfMember p
            let g, s = propertyAccessors p
            let idxParams =
                safe (fun () -> p.GetIndexParameters()) [||]
                |> Array.map paramShape
                |> Array.toList
            { Name = p.Name
              PropertyType = safe (fun () -> typeDisplay p.PropertyType) ""
              Visibility = propertyVisibility p
              IsStatic = propertyIsStatic p
              IsIndexer = idxParams.Length > 0
              Getter = g |> Option.map (fun x -> x.Name)
              Setter = s |> Option.map (fun x -> x.Name)
              IndexParameters = idxParams
              CustomAttributes = pa
              Mapping = pm
              Repr = pr })
        |> Array.sortBy propertySortKey
        |> Array.toList
    let methods =
        let declaredMethods = safe (fun () -> t.GetMethods(allDeclared)) [||]
        let ctors = safe (fun () -> t.GetConstructors(allInstanceAndStatic)) [||]
        let all = Array.append (declaredMethods |> Array.map (fun m -> m :> MethodBase)) (ctors |> Array.map (fun c -> c :> MethodBase))
        all
        |> Array.map (fun mb ->
            let ma, mm, mr = attrsOfMember mb
            let mi = match mb with :? MethodInfo as x -> Some x | _ -> None
            let retAttrs =
                match mi with
                | Some m ->
                    safe (fun () -> m.ReturnParameter) null
                    |> Option.ofObj
                    |> Option.map attrsOfParameter
                    |> Option.defaultValue []
                | None -> []
            let pars =
                safe (fun () -> mb.GetParameters()) [||]
                |> Array.map paramShape
                |> Array.toList
            let mgps =
                match mi with
                | Some m ->
                    safe (fun () ->
                        m.GetGenericArguments()
                        |> Array.filter (fun x -> x.IsGenericParameter)
                        |> Array.map genericParamShape
                        |> Array.toList) []
                | None -> []
            let attrs = mb.Attributes
            let isCtor = match mb with :? ConstructorInfo -> true | _ -> false
            { Name = mb.Name
              ReturnType = (match mi with Some m -> safe (fun () -> typeDisplay m.ReturnType) "System.Void" | None -> "System.Void")
              Visibility = methodVisibility mb
              IsStatic = (attrs &&& MethodAttributes.Static) <> enum 0
              IsAbstract = (attrs &&& MethodAttributes.Abstract) <> enum 0
              IsVirtual = (attrs &&& MethodAttributes.Virtual) <> enum 0
              IsFinal = (attrs &&& MethodAttributes.Final) <> enum 0
              IsSpecialName = (attrs &&& MethodAttributes.SpecialName) <> enum 0
              IsConstructor = isCtor
              IsHideBySig = (attrs &&& MethodAttributes.HideBySig) <> enum 0
              GenericParameters = mgps
              Parameters = pars
              ReturnCustomAttributes = retAttrs
              CustomAttributes = ma
              Mapping = mm
              Repr = mr })
        |> Array.sortBy methodSortKey
        |> Array.toList
    let events =
        safe (fun () -> t.GetEvents(allDeclared)) [||]
        |> Array.map (fun e ->
            let ea, em, _ = attrsOfMember e
            let addM = safe (fun () -> e.GetAddMethod(true)) null |> Option.ofObj
            let remM = safe (fun () -> e.GetRemoveMethod(true)) null |> Option.ofObj
            let vis =
                match addM, remM with
                | Some a, Some r -> mostVisible (methodVisibility a) (methodVisibility r)
                | Some a, None -> methodVisibility a
                | None, Some r -> methodVisibility r
                | None, None -> "private"
            let isStatic =
                match addM, remM with
                | Some a, _ -> a.IsStatic
                | None, Some r -> r.IsStatic
                | _ -> false
            { Name = e.Name
              EventHandlerType = safe (fun () -> typeDisplay e.EventHandlerType) ""
              Visibility = vis
              IsStatic = isStatic
              AddMethod = addM |> Option.map (fun x -> x.Name)
              RemoveMethod = remM |> Option.map (fun x -> x.Name)
              CustomAttributes = ea
              Mapping = em })
        |> Array.sortBy (fun e -> sprintf "%s|%s" e.Name e.EventHandlerType)
        |> Array.toList
    let fsharpFields =
        let fromFields =
            fields
            |> List.collect (fun f -> fsharpFieldEntries "field" f.CustomAttributes f.Mapping f.Name f.FieldType)
        let fromProps =
            propertiesPane properties
        fromFields @ fromProps
        |> List.sortBy (fun x -> x.VariantNumber, x.SequenceNumber, x.Name, x.OwnerKind)
    {
        FullName = typeName t
        Namespace = Option.ofObj t.Namespace
        Name = t.Name
        Visibility = typeVisibility t
        Kind = typeKind t
        FSharpKind = fsharpKindOfMapping mapping
        IsAbstract = t.IsAbstract
        IsSealed = t.IsSealed
        IsGenericTypeDefinition = t.IsGenericTypeDefinition
        IsNested = t.IsNested
        DeclaringType = safe (fun () -> t.DeclaringType) null |> Option.ofObj |> Option.map typeName
        BaseType = safe (fun () -> t.BaseType) null |> Option.ofObj |> Option.map typeDisplay
        Interfaces = interfaces
        GenericParameters = genericParams
        CustomAttributes = attrs
        Mapping = mapping
        Repr = repr
        Fields = fields
        Properties = properties
        Methods = methods
        Events = events
        NestedTypes = nestedTypes
        FSharpFields = fsharpFields
        UnionCases = []
    }

and private propertiesPane (properties: PropertyShape list) : FSharpFieldShape list =
    properties
    |> List.collect (fun p -> fsharpFieldEntries "property" p.CustomAttributes p.Mapping p.Name p.PropertyType)

let private computeUnionCases (s: TypeShape) (all: Dictionary<string, TypeShape>) : UnionCaseShape list =
    let nestedNames =
        s.NestedTypes
        |> List.choose (fun n ->
            if n.StartsWith(s.FullName + "+", StringComparison.Ordinal) then Some(n.Substring(s.FullName.Length + 1), n)
            else
                let short = n.Substring(n.LastIndexOfAny([| '+'; '.' |]) + 1)
                Some(short, n))
    let tagCases : (int * string) list option =
        nestedNames
        |> List.tryFind (fun (shortName, _) -> shortName = "Tags")
        |> Option.bind (fun (_, fullName) -> all.TryGetValue fullName |> function | true, ts -> Some ts | _ -> None)
        |> Option.map (fun tags ->
            tags.Fields
            |> List.filter (fun f -> f.IsStatic && f.IsLiteral)
            |> List.choose (fun f ->
                match f.Constant with
                | Some (JInt v) -> Some(int v, f.Name)
                | _ -> None)
            |> List.sortBy fst)
        |> Option.filter (fun xs -> not xs.IsEmpty)
    let casesFromMethods =
        s.Methods
        |> List.choose (fun m ->
            match m.Mapping with
            | Some mapping when mapping.SourceConstruct = "UnionCase" ->
                let nm =
                    if m.Name.StartsWith("get_", StringComparison.Ordinal) then m.Name.Substring(4)
                    elif m.Name.StartsWith("New", StringComparison.Ordinal) then m.Name.Substring(3)
                    else m.Name
                Some(mapping.SequenceNumber, nm, Some m)
            | _ -> None)
        |> List.distinctBy (fun (i, _, _) -> i)
        |> List.sortBy (fun (i, _, _) -> i)
    let entries : (int * string * MethodShape option) list =
        match tagCases, casesFromMethods with
        | Some tags, methods ->
            // Prefer Tags names; attach matching maker method if found.
            tags
            |> List.map (fun (idx, name) ->
                let maker =
                    methods
                    |> List.tryFind (fun (_, n, _) -> n = name)
                    |> Option.bind (fun (_, _, m) -> m)
                idx, name, maker)
        | None, methods ->
            methods
    entries
    |> List.map (fun (idx, caseName, makerOpt) ->
        let nestedFullName =
            nestedNames
            |> List.tryFind (fun (shortName, _) -> shortName = caseName)
            |> Option.map snd
        let nestedShape =
            nestedFullName
            |> Option.bind (fun n -> all.TryGetValue n |> function | true, ts -> Some ts | _ -> None)
        let nestedFields =
            match nestedShape with
            | Some ns ->
                let withVariant = ns.FSharpFields |> List.filter (fun f -> f.VariantNumber = idx)
                if withVariant.IsEmpty then ns.FSharpFields else withVariant
            | None -> []
        let rootFields =
            s.FSharpFields |> List.filter (fun f -> f.VariantNumber = idx)
        let fields =
            (rootFields @ nestedFields)
            |> List.distinctBy (fun f -> f.OwnerKind, f.Name, f.SequenceNumber)
            |> List.sortBy (fun f -> f.SequenceNumber, f.Name, f.OwnerKind)
        let attrs, mapping =
            match makerOpt with
            | Some m -> m.CustomAttributes, m.Mapping
            | None -> [], (s.Methods |> List.tryPick (fun m -> match m.Mapping with Some mp when mp.SourceConstruct = "UnionCase" && mp.SequenceNumber = idx -> Some mp | _ -> None))
        { Name = caseName
          SequenceNumber = idx
          NestedType = nestedFullName
          MakerMember = makerOpt |> Option.map (fun m -> m.Name)
          Fields = fields
          CustomAttributes = attrs
          Mapping = mapping }
        : UnionCaseShape)
    |> List.sortBy (fun c -> c.SequenceNumber, c.Name)

let private loadTypeShapes (types: Type list) : TypeShape list * string list =
    let errors = ResizeArray<string>()
    let raw =
        types
        |> List.choose (fun t ->
            try Some (parseRawType t)
            with ex ->
                errors.Add(sprintf "failed to inspect type %s: %s" (safe (fun () -> typeName t) "<unknown>") ex.Message)
                None)
        |> List.sortBy (fun s -> s.FullName)
    let dict = Dictionary<string, TypeShape>(StringComparer.Ordinal)
    for s in raw do
        if not (dict.ContainsKey s.FullName) then dict.[s.FullName] <- s
    let shapes =
        raw
        |> List.map (fun s ->
            if s.FSharpKind = Some "union" then
                { s with UnionCases = computeUnionCases s dict }
            else s)
        |> List.sortBy (fun s -> s.FullName)
    shapes, List.ofSeq errors

let loadAssemblyShape (target: string) (extraPaths: string list) (coreOverride: string option) : AssemblyShape =
    let targetFull = Path.GetFullPath target
    if not (File.Exists targetFull) then failwithf "assembly not found: %s" target
    let candidateFiles = ResizeArray<string>()
    let addDir (dir: string) =
        if not (String.IsNullOrEmpty dir) && Directory.Exists dir then
            Directory.GetFiles(dir, "*.dll")
            |> Array.sortWith (fun a b -> String.CompareOrdinal(Path.GetFileName a, Path.GetFileName b))
            |> Array.iter candidateFiles.Add
            Directory.GetFiles(dir, "*.exe")
            |> Array.sortWith (fun a b -> String.CompareOrdinal(Path.GetFileName a, Path.GetFileName b))
            |> Array.iter candidateFiles.Add
    let addPath (p: string) =
        let full = Path.GetFullPath p
        if Directory.Exists full then addDir full
        elif File.Exists full then candidateFiles.Add full
        else failwithf "reference path not found: %s" p
    candidateFiles.Add targetFull
    addDir (Path.GetDirectoryName targetFull)
    for p in extraPaths do addPath p
    addDir AppContext.BaseDirectory
    addDir (System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory())
    match findFrameworkRefDir () with
    | Some dir -> addDir dir
    | None -> ()
    // Resolve one file per simple assembly name, in priority order.
    let seen = HashSet<string>(StringComparer.OrdinalIgnoreCase)
    let paths = ResizeArray<string>()
    for p in candidateFiles do
        if File.Exists p then
            let nameOpt =
                try Some (AssemblyName.GetAssemblyName(p).Name)
                with _ -> if String.Equals(p, targetFull, StringComparison.Ordinal) then Some (Path.GetFileNameWithoutExtension p) else None
            match nameOpt with
            | Some n when not (String.IsNullOrEmpty n) && seen.Add n -> paths.Add p
            | _ -> ()
    if paths.Count = 0 then paths.Add targetFull
    let coreName =
        match coreOverride with
        | Some c -> c
        | None -> if seen.Contains "System.Private.CoreLib" then "System.Private.CoreLib" else "mscorlib"
    let resolver = PathAssemblyResolver(paths)
    use mlc = new MetadataLoadContext(resolver, coreName)
    let asm = mlc.LoadFromAssemblyPath(targetFull)
    let loaderErrors = ResizeArray<string>()
    let types =
        try
            asm.GetTypes() |> Array.toList
        with
        | :? ReflectionTypeLoadException as ex ->
            for le in ex.LoaderExceptions do
                if not (isNull le) then loaderErrors.Add(le.Message)
            ex.Types |> Array.filter (fun t -> not (isNull t)) |> Array.toList
        | ex ->
            loaderErrors.Add(ex.Message)
            []
    let assemblyAttrs, _, _ = attrsOfAssembly asm
    let asmName, asmVersion =
        try
            let an = asm.GetName()
            (an.Name, an.Version |> Option.ofObj |> Option.map string)
        with _ ->
            (Path.GetFileNameWithoutExtension targetFull, None)
    let shapes, shapeErrors = loadTypeShapes types
    {
        Path = targetFull
        Name = asmName
        Version = asmVersion
        CustomAttributes = assemblyAttrs
        Types = shapes
        LoaderErrors =
            Seq.append loaderErrors shapeErrors
            |> Seq.distinct
            |> Seq.sortWith (fun a b -> String.CompareOrdinal(a, b))
            |> Seq.toList
    }

// ---------------------------------------------------------------------------
// JSON and text serialization
// ---------------------------------------------------------------------------

let mappingToJ (m: Mapping) : J =
    JObject [
        "kind", JInt (int64 m.Kind)
        "kindName", JString m.KindName
        "sourceConstruct", JString m.SourceConstruct
        "nonPublic", JBool m.NonPublic
        "sequenceNumber", JInt (int64 m.SequenceNumber)
        "variantNumber", JInt (int64 m.VariantNumber)
        "resourceName", (match m.ResourceName with Some r -> JString r | None -> JNull)
        "typeDefinitions", JArray (m.TypeDefinitions |> List.map JString)
    ]

let reprToJ (r: Repr) : J =
    JObject [
        "flags", JInt (int64 r.Flags)
        "names", JArray (r.Names |> List.map JString)
    ]

let genericParamToJ (g: GenericParamShape) : J =
    JObject [
        "name", JString g.Name
        "position", JInt (int64 g.Position)
        "attributes", JInt (int64 g.Attributes)
        "attributeNames", JArray (g.AttributeNames |> List.map JString)
        "constraints", JArray (g.Constraints |> List.map JString)
        "customAttributes", JArray (g.CustomAttributes |> List.map attrToJ)
    ]

let paramToJ (p: ParamShape) : J =
    JObject [
        yield "name", (match p.Name with Some n -> JString n | None -> JNull)
        yield "type", JString p.Type
        yield "isOut", JBool p.IsOut
        yield "isIn", JBool p.IsIn
        yield "isOptional", JBool p.IsOptional
        yield "hasDefaultValue", JBool p.HasDefaultValue
        match p.DefaultValue with Some v -> yield "defaultValue", v | None -> ()
        yield "customAttributes", JArray (p.CustomAttributes |> List.map attrToJ)
    ]

let fieldToJ (f: FieldShape) : J =
    JObject [
        yield "name", JString f.Name
        yield "fieldType", JString f.FieldType
        yield "visibility", JString f.Visibility
        yield "isStatic", JBool f.IsStatic
        yield "isInitOnly", JBool f.IsInitOnly
        yield "isLiteral", JBool f.IsLiteral
        yield "isNotSerialized", JBool f.IsNotSerialized
        yield "isSpecialName", JBool f.IsSpecialName
        match f.Constant with Some v -> yield "constant", v | None -> ()
        yield "customAttributes", JArray (f.CustomAttributes |> List.map attrToJ)
        yield "compilationMapping", (match f.Mapping with Some m -> mappingToJ m | None -> JNull)
        yield "compilationRepresentation", (match f.Repr with Some r -> reprToJ r | None -> JNull)
    ]

let propertyToJ (p: PropertyShape) : J =
    JObject [
        "name", JString p.Name
        "propertyType", JString p.PropertyType
        "visibility", JString p.Visibility
        "isStatic", JBool p.IsStatic
        "isIndexer", JBool p.IsIndexer
        "getter", (match p.Getter with Some g -> JString g | None -> JNull)
        "setter", (match p.Setter with Some s -> JString s | None -> JNull)
        "indexParameters", JArray (p.IndexParameters |> List.map paramToJ)
        "customAttributes", JArray (p.CustomAttributes |> List.map attrToJ)
        "compilationMapping", (match p.Mapping with Some m -> mappingToJ m | None -> JNull)
        "compilationRepresentation", (match p.Repr with Some r -> reprToJ r | None -> JNull)
    ]

let methodToJ (m: MethodShape) : J =
    JObject [
        "name", JString m.Name
        "returnType", JString m.ReturnType
        "visibility", JString m.Visibility
        "isStatic", JBool m.IsStatic
        "isAbstract", JBool m.IsAbstract
        "isVirtual", JBool m.IsVirtual
        "isFinal", JBool m.IsFinal
        "isSpecialName", JBool m.IsSpecialName
        "isConstructor", JBool m.IsConstructor
        "isHideBySig", JBool m.IsHideBySig
        "genericParameters", JArray (m.GenericParameters |> List.map genericParamToJ)
        "parameters", JArray (m.Parameters |> List.map paramToJ)
        "returnCustomAttributes", JArray (m.ReturnCustomAttributes |> List.map attrToJ)
        "customAttributes", JArray (m.CustomAttributes |> List.map attrToJ)
        "compilationMapping", (match m.Mapping with Some mp -> mappingToJ mp | None -> JNull)
        "compilationRepresentation", (match m.Repr with Some r -> reprToJ r | None -> JNull)
    ]

let eventToJ (e: EventShape) : J =
    JObject [
        "name", JString e.Name
        "eventHandlerType", JString e.EventHandlerType
        "visibility", JString e.Visibility
        "isStatic", JBool e.IsStatic
        "addMethod", (match e.AddMethod with Some m -> JString m | None -> JNull)
        "removeMethod", (match e.RemoveMethod with Some m -> JString m | None -> JNull)
        "customAttributes", JArray (e.CustomAttributes |> List.map attrToJ)
        "compilationMapping", (match e.Mapping with Some m -> mappingToJ m | None -> JNull)
    ]

let fsharpFieldToJ (f: FSharpFieldShape) : J =
    JObject [
        "name", JString f.Name
        "type", JString f.Type
        "sequenceNumber", JInt (int64 f.SequenceNumber)
        "variantNumber", JInt (int64 f.VariantNumber)
        "ownerKind", JString f.OwnerKind
        "customAttributes", JArray (f.CustomAttributes |> List.map attrToJ)
        "compilationMapping", mappingToJ f.Mapping
    ]

let unionCaseToJ (c: UnionCaseShape) : J =
    JObject [
        "name", JString c.Name
        "sequenceNumber", JInt (int64 c.SequenceNumber)
        "nestedType", (match c.NestedType with Some n -> JString n | None -> JNull)
        "makerMember", (match c.MakerMember with Some n -> JString n | None -> JNull)
        "fields", JArray (c.Fields |> List.map fsharpFieldToJ)
        "customAttributes", JArray (c.CustomAttributes |> List.map attrToJ)
        "compilationMapping", (match c.Mapping with Some m -> mappingToJ m | None -> JNull)
    ]

let typeToJ (t: TypeShape) : J =
    JObject [
        "fullName", JString t.FullName
        "namespace", (match t.Namespace with Some n -> JString n | None -> JNull)
        "name", JString t.Name
        "visibility", JString t.Visibility
        "kind", JString t.Kind
        "fsharpKind", (match t.FSharpKind with Some k -> JString k | None -> JNull)
        "isAbstract", JBool t.IsAbstract
        "isSealed", JBool t.IsSealed
        "isGenericTypeDefinition", JBool t.IsGenericTypeDefinition
        "isNested", JBool t.IsNested
        "declaringType", (match t.DeclaringType with Some d -> JString d | None -> JNull)
        "baseType", (match t.BaseType with Some b -> JString b | None -> JNull)
        "interfaces", JArray (t.Interfaces |> List.map JString)
        "genericParameters", JArray (t.GenericParameters |> List.map genericParamToJ)
        "customAttributes", JArray (t.CustomAttributes |> List.map attrToJ)
        "compilationMapping", (match t.Mapping with Some m -> mappingToJ m | None -> JNull)
        "compilationRepresentation", (match t.Repr with Some r -> reprToJ r | None -> JNull)
        "fields", JArray (t.Fields |> List.map fieldToJ)
        "properties", JArray (t.Properties |> List.map propertyToJ)
        "methods", JArray (t.Methods |> List.map methodToJ)
        "events", JArray (t.Events |> List.map eventToJ)
        "nestedTypes", JArray (t.NestedTypes |> List.map JString)
        "fsharpFields", JArray (t.FSharpFields |> List.map fsharpFieldToJ)
        "unionCases", JArray (t.UnionCases |> List.map unionCaseToJ)
    ]

let assemblyToJ (s: AssemblyShape) : J =
    JObject [
        "path", JString s.Path
        "name", JString s.Name
        "version", (match s.Version with Some v -> JString v | None -> JNull)
        "customAttributes", JArray (s.CustomAttributes |> List.map attrToJ)
        "types", JArray (s.Types |> List.map typeToJ)
        "loaderErrors", JArray (s.LoaderErrors |> List.map JString)
    ]

let private mappingToText (m: Mapping) =
    let rn = match m.ResourceName with Some r -> sprintf " resourceName=%s" r | None -> ""
    let td = if m.TypeDefinitions.IsEmpty then "" else sprintf " typeDefinitions=[%s]" (String.concat ", " m.TypeDefinitions)
    sprintf "kind=%s(%d) nonPublic=%b sequence=%d variant=%d%s%s" m.KindName m.Kind m.NonPublic m.SequenceNumber m.VariantNumber rn td

let private attrsInline (attrs: Attr list) =
    if attrs.IsEmpty then ""
    else " attrs=[" + (attrs |> List.map attrToText |> String.concat "; ") + "]"

let private paramsText (ps: ParamShape list) =
    ps
    |> List.map (fun p ->
        let name = defaultArg p.Name "_"
        let mods =
            [
                if p.IsOut then "out"
                if p.IsIn then "in"
                if p.IsOptional then "optional"
                if p.HasDefaultValue then "default=" + (match p.DefaultValue with Some v -> renderCompact v | None -> "null")
            ]
        let modsText = if mods.IsEmpty then "" else String.concat " " mods + " "
        modsText + p.Type + " " + name)
    |> String.concat ", "

let private genericParamsText (gps: GenericParamShape list) =
    if gps.IsEmpty then ""
    else
        "<" + (gps |> List.map (fun g ->
            let cons = if g.Constraints.IsEmpty then "" else " : " + String.concat " & " g.Constraints
            sprintf "%s%s [%s]" g.Name cons (String.concat "|" g.AttributeNames)) |> String.concat ", ") + ">"

let private attrArgText (a: AttrArg) =
    let prefix =
        match a.Name, a.MemberKind with
        | Some n, Some k -> sprintf "%s %s=" k n
        | Some n, None -> sprintf "%s=" n
        | None, _ -> ""
    prefix + renderCompact a.Value

let private attrToText2 (a: Attr) =
    let args = a.Args |> List.map attrArgText
    let named = a.NamedArgs |> List.map (fun x -> sprintf "%s%s" (attrArgText x) "")
    let all = args @ named
    a.TypeName + "(" + String.concat ", " all + ")"

let private attrText (a: Attr) = attrToText2 a

let assemblyToText (s: AssemblyShape) : string =
    let sb = System.Text.StringBuilder()
    let line (str: string) = sb.Append(str).Append('\n') |> ignore
    line (sprintf "assembly %s version=%s path=%s" s.Name (defaultArg s.Version "unknown") s.Path)
    for a in s.CustomAttributes do
        line (sprintf "  attribute %s" (attrText a))
    for e in s.LoaderErrors do
        line (sprintf "  loaderError %s" e)
    for t in s.Types do
        let fsharpKind = match t.FSharpKind with Some k -> " fsharpKind=" + k | None -> ""
        let baseText = match t.BaseType with Some b -> " base=" + b | None -> ""
        line (sprintf "type %s [%s %s]%s%s abstract=%b sealed=%b nested=%b" t.FullName t.Visibility t.Kind fsharpKind baseText t.IsAbstract t.IsSealed t.IsNested)
        match t.DeclaringType with
        | Some d -> line (sprintf "  declaringType %s" d)
        | None -> ()
        for i in t.Interfaces do
            line (sprintf "  interface %s" i)
        for a in t.CustomAttributes do
            line (sprintf "  attribute %s" (attrText a))
        match t.Mapping with
        | Some m -> line (sprintf "  compilationMapping %s" (mappingToText m))
        | None -> ()
        match t.Repr with
        | Some r -> line (sprintf "  compilationRepresentation flags=%d names=[%s]" r.Flags (String.concat "|" r.Names))
        | None -> ()
        for g in t.GenericParameters do
            let cons = if g.Constraints.IsEmpty then "" else " constraints=[" + String.concat ", " g.Constraints + "]"
            line (sprintf "  genericParam #%d %s attributes=%d [%s]%s%s" g.Position g.Name g.Attributes (String.concat "|" g.AttributeNames) cons (attrsInline g.CustomAttributes))
        for n in t.NestedTypes do
            line (sprintf "  nestedType %s" n)
        for f in t.FSharpFields do
            line (sprintf "  fsharpField variant=%d seq=%d owner=%s %s: %s attrs=[%s] mapping={%s}"
                f.VariantNumber f.SequenceNumber f.OwnerKind f.Name f.Type
                (f.CustomAttributes |> List.map attrText |> String.concat "; ")
                (mappingToText f.Mapping))
        for c in t.UnionCases do
            let fields = c.Fields |> List.map (fun f -> sprintf "%s: %s" f.Name f.Type) |> String.concat ", "
            let nested = match c.NestedType with Some n -> " nestedType=" + n | None -> ""
            let maker = match c.MakerMember with Some m -> " maker=" + m | None -> ""
            let mapping = match c.Mapping with Some m -> " mapping={" + mappingToText m + "}" | None -> ""
            line (sprintf "  unionCase #%d %s fields=[%s]%s%s%s%s" c.SequenceNumber c.Name fields nested maker (attrsInline c.CustomAttributes) mapping)
        for f in t.Fields do
            let mods =
                [
                    f.Visibility
                    if f.IsStatic then "static"
                    if f.IsInitOnly then "initonly"
                    if f.IsLiteral then "literal"
                    if f.IsNotSerialized then "notserialized"
                    if f.IsSpecialName then "specialname"
                ] |> String.concat " "
            let constText = match f.Constant with Some v -> " = " + renderCompact v | None -> ""
            line (sprintf "  field %s %s %s%s%s" mods f.FieldType f.Name constText (attrsInline f.CustomAttributes))
            match f.Mapping with Some m -> line (sprintf "    compilationMapping %s" (mappingToText m)) | None -> ()
            match f.Repr with Some r -> line (sprintf "    compilationRepresentation flags=%d names=[%s]" r.Flags (String.concat "|" r.Names)) | None -> ()
        for p in t.Properties do
            let mods = p.Visibility + (if p.IsStatic then " static" else "")
            let accessors =
                [
                    match p.Getter with Some g -> "getter=" + g | None -> ()
                    match p.Setter with Some s -> "setter=" + s | None -> ()
                ] |> String.concat " "
            let idx = if p.IndexParameters.IsEmpty then "" else " indexParams=[" + paramsText p.IndexParameters + "]"
            line (sprintf "  property %s %s %s%s %s%s" mods p.PropertyType p.Name accessors idx (attrsInline p.CustomAttributes))
            match p.Mapping with Some m -> line (sprintf "    compilationMapping %s" (mappingToText m)) | None -> ()
            match p.Repr with Some r -> line (sprintf "    compilationRepresentation flags=%d names=[%s]" r.Flags (String.concat "|" r.Names)) | None -> ()
        for m in t.Methods do
            let mods =
                [
                    m.Visibility
                    if m.IsStatic then "static"
                    if m.IsAbstract then "abstract"
                    if m.IsVirtual then "virtual"
                    if m.IsFinal then "final"
                    if m.IsSpecialName then "specialname"
                    if m.IsConstructor then "constructor"
                ] |> String.concat " "
            let retAttrs = attrsInline m.ReturnCustomAttributes
            line (sprintf "  method %s %s%s %s%s(%s)%s" mods m.ReturnType (genericParamsText m.GenericParameters) m.Name retAttrs (paramsText m.Parameters) (attrsInline m.CustomAttributes))
            match m.Mapping with Some mp -> line (sprintf "    compilationMapping %s" (mappingToText mp)) | None -> ()
            match m.Repr with Some r -> line (sprintf "    compilationRepresentation flags=%d names=[%s]" r.Flags (String.concat "|" r.Names)) | None -> ()
        for e in t.Events do
            let mods = e.Visibility + (if e.IsStatic then " static" else "")
            let acc =
                [
                    match e.AddMethod with Some a -> "add=" + a | None -> ()
                    match e.RemoveMethod with Some r -> "remove=" + r | None -> ()
                ] |> String.concat " "
            line (sprintf "  event %s %s %s %s%s" mods e.EventHandlerType e.Name acc (attrsInline e.CustomAttributes))
            match e.Mapping with Some m -> line (sprintf "    compilationMapping %s" (mappingToText m)) | None -> ()
    sb.ToString()
