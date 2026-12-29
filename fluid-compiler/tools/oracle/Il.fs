module Oracle.Il

open System
open System.Collections
open System.Globalization
open System.IO
open System.Reflection
open Microsoft.FSharp.Reflection
open FSharp.Compiler.AbstractIL.ILBinaryReader
open Oracle.Json

// ---------------------------------------------------------------------------
// Reflection helpers
//
// FCS keeps a fair amount of the AbstractIL surface internal (collections,
// resource locations, P/Invoke data, security declarations, ...), so we drive
// metadata-only reads through reflection helpers.  The oracle is built against
// this exact FCS assembly, so binding by member name is intentional.
// ---------------------------------------------------------------------------

let private allFlags =
    BindingFlags.Public ||| BindingFlags.NonPublic ||| BindingFlags.Instance ||| BindingFlags.Static

let private unionFlags = BindingFlags.Public ||| BindingFlags.NonPublic

let private findProp (t: Type) (name: string) : PropertyInfo =
    let rec loop (t: Type) =
        if isNull t then null
        else
            let p = t.GetProperty(name, allFlags)
            if not (isNull p) then p else loop t.BaseType
    loop t

let private getProp (o: obj) (name: string) : obj =
    if isNull o then
        failwithf "cannot read property '%s' from null" name
    let t = o.GetType()
    let p = findProp t name
    if isNull p then
        failwithf "property '%s' not found on %s" name t.FullName
    p.GetValue(o, null)

let private getField (o: obj) (name: string) : obj =
    if isNull o then
        failwithf "cannot read field '%s' from null" name
    let t = o.GetType()
    let rec loop (t: Type) =
        if isNull t then null
        else
            let f = t.GetField(name, allFlags)
            if not (isNull f) then f else loop t.BaseType
    let f = loop t
    if isNull f then
        failwithf "field '%s' not found on %s" name t.FullName
    f.GetValue(o)

let private findMethod (t: Type) (name: string) : MethodInfo =
    let rec loop (t: Type) =
        if isNull t then null
        else
            let m = t.GetMethod(name, allFlags)
            if not (isNull m) then m else loop t.BaseType
    loop t

let private invokeMethod (o: obj) (name: string) : obj =
    let m = findMethod (o.GetType()) name
    if isNull m then
        failwithf "method '%s' not found on %s" name (o.GetType().FullName)
    m.Invoke(o, [||])

let private forceLazy (o: obj) : obj =
    if isNull o then null
    else getProp o "Value"

let private unionOf (o: obj) : string * obj[] =
    let uci, fields = FSharpValue.GetUnionFields(o, o.GetType(), unionFlags)
    uci.Name, fields

let private seqOfObj (o: obj) : obj list =
    match o with
    | null -> []
    | :? IEnumerable as e -> [ for x in e -> x ]
    | _ -> failwithf "expected enumerable, got %s" (o.GetType().FullName)

let private asListObj (o: obj) : obj list =
    if isNull o then []
    else
        let t = o.GetType()
        let asList = findMethod t "AsList"
        let asArray = findMethod t "AsArray"
        let m =
            if not (isNull asList) then asList
            elif not (isNull asArray) then asArray
            else null
        if isNull m then seqOfObj o
        else seqOfObj (m.Invoke(o, [||]))

let private optJ (o: obj) (f: obj -> J) : J =
    if isNull o then JNull
    else f (getProp o "Value")

let private asString (o: obj) : string = o :?> string

let private asBool (o: obj) : bool = o :?> bool

let private asI64 (o: obj) : int64 =
    match o with
    | :? char as c -> int64 (int c)
    | _ -> Convert.ToInt64(o, CultureInfo.InvariantCulture)

let private asI32 (o: obj) : int32 = int (asI64 o)

let private asU32 (o: obj) : uint32 =
    let i = asI64 o
    uint32 (i &&& 0xFFFFFFFFL)

let private asU64 (o: obj) : uint64 =
    match o with
    | :? uint64 as u -> u
    | _ -> Convert.ToUInt64(o, CultureInfo.InvariantCulture)

let private asSingle (o: obj) : single =
    match o with
    | :? single as f -> f
    | :? double as d -> single d
    | _ -> Convert.ToSingle(o, CultureInfo.InvariantCulture)

let private asDouble (o: obj) : double =
    match o with
    | :? double as d -> d
    | :? single as f -> double f
    | _ -> Convert.ToDouble(o, CultureInfo.InvariantCulture)

let private asBytes (o: obj) : byte[] = o :?> byte[]

let private tupleItem (o: obj) (i: int) : obj =
    getProp o (sprintf "Item%d" i)

let private u64ToJ (v: uint64) : J =
    if v > uint64 Int64.MaxValue then JString (v.ToString(CultureInfo.InvariantCulture))
    else JInt (int64 v)

let private bytesJ (b: byte[]) : J =
    if isNull b then JNull
    else JArray [ for x in b -> JInt (int64 x) ]

let private singleBitsJ (f: single) : J =
    JInt (int64 (uint32 (BitConverter.SingleToInt32Bits f)))

let private doubleBitsJ (f: double) : J =
    u64ToJ (uint64 (BitConverter.DoubleToInt64Bits f))

let private optIntJ (o: obj) : J =
    if isNull o then JNull
    else JInt (asI64 (getProp o "Value"))

let private optStringJ (o: obj) : J =
    if isNull o then JNull
    else JString (asString (getProp o "Value"))

let private optBytesJ (o: obj) : J =
    if isNull o then JNull
    else bytesJ (getProp o "Value" :?> byte[])

let private enumJ (caseName: string) (fields: (string * J) list) : J =
    JObject [
        "case", JString caseName
        "fields", JObject fields
    ]

let private caseOnly (o: obj) : J =
    let name, fields = unionOf o
    if fields.Length <> 0 then
        failwithf "expected payload-free union case %s, got %d fields" name fields.Length
    enumJ name []

let private metadataIndexOf (o: obj) : int64 =
    asI64 (getProp o "MetadataIndex")

let private sortByMetadataIndex (xs: obj list) : obj list =
    xs |> List.sortBy metadataIndexOf

let private metadataVersionInfoJ (o: obj) : J =
    JObject [
        "major", JInt (asI64 (getProp o "Major"))
        "minor", JInt (asI64 (getProp o "Minor"))
        "build", JInt (asI64 (getProp o "Build"))
        "revision", JInt (asI64 (getProp o "Revision"))
    ]

let private resourceBytes (byteStorage: obj) : byte[] =
    let mem = invokeMethod byteStorage "GetByteMemory"
    invokeMethod mem "ToArray" :?> byte[]

// ---------------------------------------------------------------------------
// AbstractIL -> Blood JSON schema
// ---------------------------------------------------------------------------

let rec private dumpVersionInfo (o: obj) : J = metadataVersionInfoJ o

and private dumpPublicKey (o: obj) : J =
    if asBool (getProp o "IsKey") then
        enumJ "Key" [ "bytes", bytesJ (asBytes (getProp o "Key")) ]
    else
        enumJ "Token" [ "bytes", bytesJ (asBytes (getProp o "KeyToken")) ]

and private dumpAssemblyRef (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "hash", optBytesJ (getProp o "Hash")
        "public_key", optJ (getProp o "PublicKey") dumpPublicKey
        "retargetable", JBool (asBool (getProp o "Retargetable"))
        "version", optJ (getProp o "Version") dumpVersionInfo
        "locale", optStringJ (getProp o "Locale")
    ]

and private dumpModuleRef (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "has_metadata", JBool (asBool (getProp o "HasMetadata"))
        "hash", optBytesJ (getProp o "Hash")
    ]

and private dumpScopeRef (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "Local" -> enumJ "Local" []
    | "Module" -> enumJ "Module" [ "module_ref", dumpModuleRef fields[0] ]
    | "Assembly" -> enumJ "Assembly" [ "assembly_ref", dumpAssemblyRef fields[0] ]
    | "PrimaryAssembly" -> enumJ "PrimaryAssembly" []
    | other -> failwithf "unknown ILScopeRef case: %s" other

and private dumpArgConvention (o: obj) : J = caseOnly o

and private dumpThisConvention (o: obj) : J = caseOnly o

and private dumpCallingConv (o: obj) : J =
    JObject [
        "this_conv", dumpThisConvention (getProp o "ThisConv")
        "arg_conv", dumpArgConvention (getProp o "BasicConv")
    ]

and private dumpArrayShape (o: obj) : J =
    // ILArrayShape is a single-case union wrapping a list of (lower, size) pairs.
    let itemProp = try Some (getProp o "Item") with _ -> None
    let bounds =
        match itemProp with
        | Some v -> seqOfObj v
        | None -> (unionOf o |> snd).[0] |> seqOfObj
    let boundJ (b: obj) : J =
        JObject [
            "lower", optIntJ (tupleItem b 1)
            "size", optIntJ (tupleItem b 2)
        ]
    JObject [
        "bounds", JArray (bounds |> List.map boundJ)
    ]

and private dumpTypeRef (o: obj) : J =
    let enclosing =
        getProp o "Enclosing"
        |> seqOfObj
        |> List.map (asString >> JString)
    JObject [
        "scope", dumpScopeRef (getProp o "Scope")
        "enclosing", JArray enclosing
        "name", JString (asString (getProp o "Name"))
    ]

and private dumpTypeSpec (o: obj) : J =
    JObject [
        "type_ref", dumpTypeRef (getProp o "TypeRef")
        "generic_args", JArray (asListObj (getProp o "GenericArgs") |> List.map dumpType)
    ]

and private dumpCallingSignature (o: obj) : J =
    JObject [
        "calling_conv", dumpCallingConv (getProp o "CallingConv")
        "arg_types", JArray (asListObj (getProp o "ArgTypes") |> List.map dumpType)
        "return_type", dumpType (getProp o "ReturnType")
    ]

and private dumpInterfaceImpl (o: obj) : J =
    JObject [
        "idx", JInt (asI64 (getProp o "Idx"))
        "ty", dumpType (getProp o "Type")
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
    ]

and private dumpMethodRef (o: obj) : J =
    JObject [
        "declaring_type_ref", dumpTypeRef (getProp o "DeclaringTypeRef")
        "calling_conv", dumpCallingConv (getProp o "CallingConv")
        "name", JString (asString (getProp o "Name"))
        "generic_arity", JInt (asI64 (getProp o "GenericArity"))
        "arg_types", JArray (asListObj (getProp o "ArgTypes") |> List.map dumpType)
        "return_type", dumpType (getProp o "ReturnType")
    ]

and private dumpFieldRef (o: obj) : J =
    JObject [
        "declaring_type_ref", dumpTypeRef (getProp o "DeclaringTypeRef")
        "name", JString (asString (getProp o "Name"))
        "ty", dumpType (getProp o "Type")
    ]

and private dumpMethodSpec (o: obj) : J =
    JObject [
        "declaring_type", dumpType (getProp o "DeclaringType")
        "method_ref", dumpMethodRef (getProp o "MethodRef")
        "generic_args", JArray (asListObj (getProp o "GenericArgs") |> List.map dumpType)
    ]

and private dumpFieldSpec (o: obj) : J =
    JObject [
        "field_ref", dumpFieldRef (getProp o "FieldRef")
        "declaring_type", dumpType (getProp o "DeclaringType")
    ]

and private dumpNamedArg (o: obj) : J =
    // ILAttributeNamedArg is a tuple: string * ILType * bool * ILAttribElem
    JObject [
        "name", JString (asString (tupleItem o 1))
        "ty", dumpType (tupleItem o 2)
        "is_property", JBool (asBool (tupleItem o 3))
        "value", dumpAttribElem (tupleItem o 4)
    ]

and private dumpType (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "Void" -> enumJ "Void" []
    | "Array" ->
        enumJ "Array" [
            "shape", dumpArrayShape fields[0]
            "elem", dumpType fields[1]
        ]
    | "Value" -> enumJ "Value" [ "spec", dumpTypeSpec fields[0] ]
    | "Boxed" -> enumJ "Boxed" [ "spec", dumpTypeSpec fields[0] ]
    | "Ptr" -> enumJ "Ptr" [ "ty", dumpType fields[0] ]
    | "Byref" -> enumJ "Byref" [ "ty", dumpType fields[0] ]
    | "FunctionPointer" -> enumJ "FunctionPointer" [ "sig", dumpCallingSignature fields[0] ]
    | "TypeVar" -> enumJ "TypeVar" [ "index", JInt (asI64 fields[0]) ]
    | "Modified" ->
        enumJ "Modified" [
            "required", JBool (asBool fields[0])
            "modifier", dumpTypeRef fields[1]
            "ty", dumpType fields[2]
        ]
    | other -> failwithf "unknown ILType case: %s" other

and private dumpFieldInit (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "String" -> enumJ "String" [ "value", JString (asString fields[0]) ]
    | "Bool" -> enumJ "Bool" [ "value", JBool (asBool fields[0]) ]
    | "Char" -> enumJ "Char" [ "value", JInt (asI64 fields[0]) ]
    | "Int8" -> enumJ "Int8" [ "value", JInt (asI64 fields[0]) ]
    | "Int16" -> enumJ "Int16" [ "value", JInt (asI64 fields[0]) ]
    | "Int32" -> enumJ "Int32" [ "value", JInt (asI64 fields[0]) ]
    | "Int64" -> enumJ "Int64" [ "value", JInt (asI64 fields[0]) ]
    | "UInt8" -> enumJ "UInt8" [ "value", JInt (asI64 fields[0]) ]
    | "UInt16" -> enumJ "UInt16" [ "value", JInt (asI64 fields[0]) ]
    | "UInt32" -> enumJ "UInt32" [ "value", JInt (int64 (asU32 fields[0])) ]
    | "UInt64" -> enumJ "UInt64" [ "value", u64ToJ (asU64 fields[0]) ]
    | "Single" -> enumJ "Single" [ "bits", singleBitsJ (asSingle fields[0]) ]
    | "Double" -> enumJ "Double" [ "bits", doubleBitsJ (asDouble fields[0]) ]
    | "Null" -> enumJ "Null" []
    | other -> failwithf "unknown ILFieldInit case: %s" other

and private dumpMemberAccess (o: obj) : J = caseOnly o

and private dumpAttribElem (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "String" -> enumJ "String" [ "value", optStringJ fields[0] ]
    | "Bool" -> enumJ "Bool" [ "value", JBool (asBool fields[0]) ]
    | "Char" -> enumJ "Char" [ "value", JInt (asI64 fields[0]) ]
    | "SByte" -> enumJ "SByte" [ "value", JInt (asI64 fields[0]) ]
    | "Int16" -> enumJ "Int16" [ "value", JInt (asI64 fields[0]) ]
    | "Int32" -> enumJ "Int32" [ "value", JInt (asI64 fields[0]) ]
    | "Int64" -> enumJ "Int64" [ "value", JInt (asI64 fields[0]) ]
    | "Byte" -> enumJ "Byte" [ "value", JInt (asI64 fields[0]) ]
    | "UInt16" -> enumJ "UInt16" [ "value", JInt (asI64 fields[0]) ]
    | "UInt32" -> enumJ "UInt32" [ "value", JInt (int64 (asU32 fields[0])) ]
    | "UInt64" -> enumJ "UInt64" [ "value", u64ToJ (asU64 fields[0]) ]
    | "Single" -> enumJ "Single" [ "bits", singleBitsJ (asSingle fields[0]) ]
    | "Double" -> enumJ "Double" [ "bits", doubleBitsJ (asDouble fields[0]) ]
    | "Null" -> enumJ "Null" []
    | "Type" -> enumJ "Type" [ "ty", optJ fields[0] dumpType ]
    | "TypeRef" -> enumJ "TypeRef" [ "ty_ref", optJ fields[0] dumpTypeRef ]
    | "Array" ->
        enumJ "Array" [
            "elem_ty", dumpType fields[0]
            "elems", JArray (seqOfObj fields[1] |> List.map dumpAttribElem)
        ]
    | "Enum" ->
        enumJ "Enum" [
            "enum_ty", dumpType fields[0]
            "value", dumpAttribElem fields[1]
        ]
    | other -> failwithf "unknown ILAttribElem case: %s" other

and private dumpAttribute (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "Encoded" ->
        enumJ "Encoded" [
            "method", dumpMethodSpec fields[0]
            "data", bytesJ (asBytes fields[1])
            "elements", JArray (seqOfObj fields[2] |> List.map dumpAttribElem)
        ]
    | "Decoded" ->
        enumJ "Decoded" [
            "method", dumpMethodSpec fields[0]
            "fixed_args", JArray (seqOfObj fields[1] |> List.map dumpAttribElem)
            "named_args", JArray (seqOfObj fields[2] |> List.map dumpNamedArg)
        ]
    | other -> failwithf "unknown ILAttribute case: %s" other

and private dumpParameter (o: obj) : J =
    JObject [
        "name", optStringJ (getProp o "Name")
        "ty", dumpType (getProp o "Type")
        "default", optJ (getProp o "Default") dumpFieldInit
        "marshal", optJ (getProp o "Marshal") dumpNativeType
        "is_in", JBool (asBool (getProp o "IsIn"))
        "is_out", JBool (asBool (getProp o "IsOut"))
        "is_optional", JBool (asBool (getProp o "IsOptional"))
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpReturn (o: obj) : J =
    JObject [
        "marshal", optJ (getProp o "Marshal") dumpNativeType
        "ty", dumpType (getProp o "Type")
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpSecurityAction (o: obj) : J = caseOnly o

and private dumpSecurityDecl (o: obj) : J =
    let _, fields = unionOf o
    JObject [
        "action", dumpSecurityAction fields[0]
        "data", bytesJ (asBytes fields[1])
    ]

and private dumpPInvokeCallingConvention (o: obj) : J = caseOnly o

and private dumpPInvokeCharEncoding (o: obj) : J = caseOnly o

and private dumpPInvokeCharBestFit (o: obj) : J = caseOnly o

and private dumpPInvokeThrowOnUnmappableChar (o: obj) : J = caseOnly o

and private dumpPInvokeMethod (o: obj) : J =
    JObject [
        "where_", dumpModuleRef (getProp o "Where")
        "name", JString (asString (getProp o "Name"))
        "calling_conv", dumpPInvokeCallingConvention (getProp o "CallingConv")
        "char_encoding", dumpPInvokeCharEncoding (getProp o "CharEncoding")
        "no_mangle", JBool (asBool (getProp o "NoMangle"))
        "last_error", JBool (asBool (getProp o "LastError"))
        "throw_on_unmappable_char", dumpPInvokeThrowOnUnmappableChar (getProp o "ThrowOnUnmappableChar")
        "char_best_fit", dumpPInvokeCharBestFit (getProp o "CharBestFit")
    ]

and private dumpOverridesSpec (o: obj) : J =
    let _, fields = unionOf o
    JObject [
        "method_ref", dumpMethodRef fields[0]
        "declaring_type", dumpType fields[1]
    ]

and private dumpMethodBody (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "IL" -> enumJ "IL" []
    | "PInvoke" ->
        let pm = forceLazy fields[0]
        enumJ "PInvoke" [ "value", dumpPInvokeMethod pm ]
    | "Abstract" -> enumJ "Abstract" []
    | "Native" -> enumJ "Native" []
    | "NotAvailable" -> enumJ "NotAvailable" []
    | other -> failwithf "unknown MethodBody case: %s" other

and private dumpGenericParameterDef (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "constraints", JArray (asListObj (getProp o "Constraints") |> List.map dumpType)
        "variance", dumpGenericVariance (getProp o "Variance")
        "has_reference_type_constraint", JBool (asBool (getProp o "HasReferenceTypeConstraint"))
        "has_not_nullable_value_type_constraint", JBool (asBool (getProp o "HasNotNullableValueTypeConstraint"))
        "has_default_constructor_constraint", JBool (asBool (getProp o "HasDefaultConstructorConstraint"))
        "has_allows_ref_struct", JBool (asBool (getProp o "HasAllowsRefStruct"))
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpGenericVariance (o: obj) : J = caseOnly o

and private dumpMethodDef (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "attributes", JInt (int64 (asU32 (getProp o "Attributes")))
        "impl_attributes", JInt (int64 (asU32 (getProp o "ImplAttributes")))
        "calling_conv", dumpCallingConv (getProp o "CallingConv")
        "parameters", JArray (asListObj (getProp o "Parameters") |> List.map dumpParameter)
        "return_", dumpReturn (getProp o "Return")
        "body", dumpMethodBody (getProp o "Body")
        "is_entry_point", JBool (asBool (getProp o "IsEntryPoint"))
        "generic_params", JArray (asListObj (getProp o "GenericParams") |> List.map dumpGenericParameterDef)
        "security_decls", JArray (asListObj (getProp o "SecurityDecls") |> List.map dumpSecurityDecl)
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpFieldDef (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "field_type", dumpType (getProp o "FieldType")
        "attributes", JInt (int64 (asU32 (getProp o "Attributes")))
        "data", optBytesJ (getProp o "Data")
        "literal_value", optJ (getProp o "LiteralValue") dumpFieldInit
        "offset", optIntJ (getProp o "Offset")
        "marshal", optJ (getProp o "Marshal") dumpNativeType
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpEventDef (o: obj) : J =
    JObject [
        "event_type", optJ (getProp o "EventType") dumpType
        "name", JString (asString (getProp o "Name"))
        "attributes", JInt (int64 (asU32 (getProp o "Attributes")))
        "add_method", dumpMethodRef (getProp o "AddMethod")
        "remove_method", dumpMethodRef (getProp o "RemoveMethod")
        "fire_method", optJ (getProp o "FireMethod") dumpMethodRef
        "other_methods", JArray (asListObj (getProp o "OtherMethods") |> List.map dumpMethodRef)
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpPropertyDef (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "attributes", JInt (int64 (asU32 (getProp o "Attributes")))
        "set_method", optJ (getProp o "SetMethod") dumpMethodRef
        "get_method", optJ (getProp o "GetMethod") dumpMethodRef
        "calling_conv", dumpThisConvention (getProp o "CallingConv")
        "property_type", dumpType (getProp o "PropertyType")
        "init", optJ (getProp o "Init") dumpFieldInit
        "args", JArray (asListObj (getProp o "Args") |> List.map dumpType)
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpMethodImplDef (o: obj) : J =
    JObject [
        "overrides", dumpOverridesSpec (getProp o "Overrides")
        "override_by", dumpMethodSpec (getProp o "OverrideBy")
    ]

and private dumpLayoutInfo (o: obj) : J =
    JObject [
        "size", optIntJ (getProp o "Size")
        "pack", optIntJ (getProp o "Pack")
    ]

and private dumpTypeDefLayout (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "Auto" -> enumJ "Auto" []
    | "Sequential" -> enumJ "Sequential" [ "info", dumpLayoutInfo fields[0] ]
    | "Explicit" -> enumJ "Explicit" [ "info", dumpLayoutInfo fields[0] ]
    | "Extended" -> enumJ "Extended" []
    | other -> failwithf "unknown ILTypeDefLayout case: %s" other

and private dumpTypeDef (o: obj) : J =
    let implements =
        forceLazy (getProp o "Implements") |> asListObj
    let extends =
        forceLazy (getProp o "Extends")
    let nestedTypes =
        asListObj (getProp o "NestedTypes") |> sortByMetadataIndex
    JObject [
        "name", JString (asString (getProp o "Name"))
        "attributes", JInt (int64 (asU32 (getProp o "Attributes")))
        "layout", dumpTypeDefLayout (getProp o "Layout")
        "implements", JArray (implements |> List.map dumpInterfaceImpl)
        "generic_params", JArray (asListObj (getProp o "GenericParams") |> List.map dumpGenericParameterDef)
        "extends", optJ extends dumpType
        "methods", JArray (asListObj (getProp o "Methods") |> List.map dumpMethodDef)
        "nested_types", JArray (nestedTypes |> List.map dumpTypeDef)
        "fields", JArray (asListObj (getProp o "Fields") |> List.map dumpFieldDef)
        "method_impls", JArray (asListObj (getProp o "MethodImpls") |> List.map dumpMethodImplDef)
        "events", JArray (asListObj (getProp o "Events") |> List.map dumpEventDef)
        "properties", JArray (asListObj (getProp o "Properties") |> List.map dumpPropertyDef)
        "additional_flags", JInt (int64 (asU32 (getField o "additionalFlags")))
        "security_decls", JArray (asListObj (getProp o "SecurityDecls") |> List.map dumpSecurityDecl)
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpNestedExportedType (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "access", dumpMemberAccess (getProp o "Access")
        "nested", JArray (asListObj (getProp o "Nested") |> List.map dumpNestedExportedType)
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpExportedType (o: obj) : J =
    JObject [
        "scope_ref", dumpScopeRef (getProp o "ScopeRef")
        "name", JString (asString (getProp o "Name"))
        "attributes", JInt (int64 (asU32 (getProp o "Attributes")))
        "nested", JArray (asListObj (getProp o "Nested") |> List.map dumpNestedExportedType)
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpResourceAccess (o: obj) : J = caseOnly o

and private dumpResourceLocation (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "Local" ->
        enumJ "Local" [ "bytes", bytesJ (resourceBytes fields[0]) ]
    | "File" ->
        enumJ "File" [
            "module_ref", dumpModuleRef fields[0]
            "offset", JInt (asI64 fields[1])
        ]
    | "Assembly" ->
        enumJ "Assembly" [ "assembly_ref", dumpAssemblyRef fields[0] ]
    | other -> failwithf "unknown ILResourceLocation case: %s" other

and private dumpResource (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "location", dumpResourceLocation (getProp o "Location")
        "access", dumpResourceAccess (getProp o "Access")
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpAssemblyLongevity (o: obj) : J = caseOnly o

and private dumpAssemblyManifest (o: obj) : J =
    JObject [
        "name", JString (asString (getProp o "Name"))
        "aux_module_hash_algorithm", JInt (asI64 (getProp o "AuxModuleHashAlgorithm"))
        "security_decls", JArray (asListObj (getProp o "SecurityDecls") |> List.map dumpSecurityDecl)
        "public_key", optBytesJ (getProp o "PublicKey")
        "version", optJ (getProp o "Version") dumpVersionInfo
        "locale", optStringJ (getProp o "Locale")
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "assembly_longevity", dumpAssemblyLongevity (getProp o "AssemblyLongevity")
        "disable_jit_optimizations", JBool (asBool (getProp o "DisableJitOptimizations"))
        "jit_tracking", JBool (asBool (getProp o "JitTracking"))
        "ignore_symbol_store_sequence_points", JBool (asBool (getProp o "IgnoreSymbolStoreSequencePoints"))
        "retargetable", JBool (asBool (getProp o "Retargetable"))
        "exported_types", JArray (asListObj (getProp o "ExportedTypes") |> List.map dumpExportedType)
        "entrypoint_elsewhere", optJ (getProp o "EntrypointElsewhere") dumpModuleRef
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

and private dumpNativeResource (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "In" ->
        enumJ "In" [
            "file_name", JString (asString fields[0])
            "linked_resource_base", JInt (asI64 fields[1])
            "linked_resource_start", JInt (asI64 fields[2])
            "linked_resource_length", JInt (asI64 fields[3])
        ]
    | "Out" ->
        enumJ "Out" [ "bytes", bytesJ (asBytes fields[0]) ]
    | other -> failwithf "unknown ILNativeResource case: %s" other

and private dumpPlatform (o: obj) : J = caseOnly o

and private dumpNativeVariant (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "Array" -> enumJ "Array" [ "elem", dumpNativeVariant fields[0] ]
    | "Vector" -> enumJ "Vector" [ "elem", dumpNativeVariant fields[0] ]
    | "Byref" -> enumJ "Byref" [ "elem", dumpNativeVariant fields[0] ]
    | _ -> caseOnly o

and private dumpNativeType (o: obj) : J =
    let caseName, fields = unionOf o
    match caseName with
    | "Empty"
    | "Currency"
    | "LPSTR"
    | "LPWSTR"
    | "LPTSTR"
    | "LPUTF8STR"
    | "ByValStr"
    | "TBSTR"
    | "LPSTRUCT"
    | "Struct"
    | "Void"
    | "Bool"
    | "Int8"
    | "Int16"
    | "Int32"
    | "Int64"
    | "Single"
    | "Double"
    | "Byte"
    | "UInt16"
    | "UInt32"
    | "UInt64"
    | "Int"
    | "UInt"
    | "Method"
    | "AsAny"
    | "BSTR"
    | "IUnknown"
    | "IDispatch"
    | "Interface"
    | "Error"
    | "ANSIBSTR"
    | "VariantBool" -> enumJ caseName []
    | "Custom" ->
        enumJ "Custom" [
            "guid", bytesJ (asBytes fields[0])
            "native_type_name", JString (asString fields[1])
            "cust_marshaller_name", JString (asString fields[2])
            "cookie_string", bytesJ (asBytes fields[3])
        ]
    | "FixedSysString" ->
        enumJ "FixedSysString" [ "size", JInt (asI64 fields[0]) ]
    | "FixedArray" ->
        enumJ "FixedArray" [ "size", JInt (asI64 fields[0]) ]
    | "Array" ->
        let sizeParamIndex =
            optJ fields[1] (fun tup ->
                JArray [
                    JInt (asI64 (tupleItem tup 1))
                    optIntJ (tupleItem tup 2)
                ])
        enumJ "Array" [
            "elem", optJ fields[0] dumpNativeType
            "size_param_index", sizeParamIndex
        ]
    | "SafeArray" ->
        enumJ "SafeArray" [
            "variant", dumpNativeVariant fields[0]
            "user_defined_subtype", optStringJ fields[1]
        ]
    | other -> failwithf "unknown ILNativeType case: %s" other

and private dumpModuleDef (o: obj) : J =
    let subsystemVersion = getProp o "SubsystemVersion"
    let typeDefs =
        asListObj (getProp o "TypeDefs") |> sortByMetadataIndex
    let nativeResources =
        seqOfObj (getProp o "NativeResources")
    JObject [
        "manifest", optJ (getProp o "Manifest") dumpAssemblyManifest
        "name", JString (asString (getProp o "Name"))
        "type_defs", JArray (typeDefs |> List.map dumpTypeDef)
        "subsystem_version", JArray [
            JInt (asI64 (tupleItem subsystemVersion 1))
            JInt (asI64 (tupleItem subsystemVersion 2))
        ]
        "use_high_entropy_va", JBool (asBool (getProp o "UseHighEntropyVA"))
        "subsystem_flags", JInt (asI64 (getProp o "SubSystemFlags"))
        "is_dll", JBool (asBool (getProp o "IsDLL"))
        "is_il_only", JBool (asBool (getProp o "IsILOnly"))
        "platform", optJ (getProp o "Platform") dumpPlatform
        "stack_reserve_size", optIntJ (getProp o "StackReserveSize")
        "is32_bit", JBool (asBool (getProp o "Is32Bit"))
        "is32_bit_preferred", JBool (asBool (getProp o "Is32BitPreferred"))
        "is64_bit", JBool (asBool (getProp o "Is64Bit"))
        "virtual_alignment", JInt (asI64 (getProp o "VirtualAlignment"))
        "physical_alignment", JInt (asI64 (getProp o "PhysicalAlignment"))
        "image_base", JInt (asI64 (getProp o "ImageBase"))
        "metadata_version", JString (asString (getProp o "MetadataVersion"))
        "resources", JArray (asListObj (getProp o "Resources") |> List.map dumpResource)
        "native_resources", JArray (nativeResources |> List.map dumpNativeResource)
        "custom_attrs", JArray (asListObj (getProp o "CustomAttrs") |> List.map dumpAttribute)
        "metadata_index", JInt (asI64 (getProp o "MetadataIndex"))
    ]

// ---------------------------------------------------------------------------
// Entry point
// ---------------------------------------------------------------------------

let dumpAssembly (path: string) : J =
    let full = Path.GetFullPath path
    if not (File.Exists full) then
        failwithf "file not found: %s" path
    let opts : ILReaderOptions = {
        pdbDirPath = None
        reduceMemoryUsage = ReduceMemoryFlag.Yes
        metadataOnly = MetadataOnlyFlag.Yes
        tryGetMetadataSnapshot = fun _ -> None
    }
    use reader = Shim.AssemblyReader.GetILModuleReader(full, opts)
    let moduleDef = box reader.ILModuleDef
    let assemblyRefs = seqOfObj (box reader.ILAssemblyRefs) |> List.map dumpAssemblyRef
    JObject [
        "module", dumpModuleDef moduleDef
        "assembly_refs", JArray assemblyRefs
    ]
