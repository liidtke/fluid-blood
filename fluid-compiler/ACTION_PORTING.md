# Porting parser semantic actions (M2)

You are porting semantic actions from the reference grammar `../fsharp/src/Compiler/pars.fsy`
into a Blood file `syntax/parser_actions_gNN.blood` in your isolated copy of the workspace.

Your assigned productions are listed in `CATALOG_gNN.txt` (production number, LHS, RHS, source
line span, and exact F# action text). Reference source lines are in
`../fsharp/src/Compiler/pars.fsy` relative to the project parent; if absent in your copy ask the
coordinator / use the action text in the CATALOG.

## Deliverable

`syntax/parser_actions_gNN.blood` must contain exactly:

```blood
namespace syntax

pub fn reduce_gNN(prod: u32, mut ctx: ReduceCtx, mut env: ParseEnv) -> ParseValue fails { ParseAbort } {
    match prod {
        <prodNumber>u32 => {
            // port of action for this production; final expression must be ParseValue
        }
        ...
        _ => { assert false }
    }
}
```

* One arm per production number in your CATALOG (all must be present, exact `prod` numbers).
* Actions that return nothing (`{}` in F#) return `pv_unit()` (or `ParseValue.Unit`).
* Actions that abort (`raiseParseErrorAt`) use `?` (the function already has `fails { ParseAbort }`).
* Only edit your own `syntax/parser_actions_gNN.blood` file in your copy. Put private helpers with
  a `gNN_` prefix in the same file. Do **not** modify shared files (`ast.blood`, `parser_fns.blood`,
  `parser_support.blood`, `parser_value.blood`, etc.). If a shared helper is missing, implement a
  local prefixed equivalent and report it.
* Verify with `blood --db ./blood_db check --all-errors syntax/parser_actions_gNN.blood` from the
  copy root. It must finish `ok: check`. Warnings are okay but errors must be zero. Keep compile
  time reasonable (do not create huge single functions; one match arm per production is fine,
  but factor repeated logic into helpers).

## Core translation rules (Blood vs F#)

Blood is Rust-like with `let` mutable locals and ownership. Read the existing `syntax/*.blood`
files for style. Key rules that repeatedly bite:

1. **No `let mut`**: locals are mutable by default (`let x = ...`, later `x = ...`).
2. **Parameters**: `p: T` is a read borrow; `move p: T` is owned/consumable; `mut p: T` is a
   mutable borrow (caller writes `mut p` at call site). Function values in arguments use
   `f: T -> R` (capturing closures allowed directly at call site; never store/return closure
   literals: Blood rejects capturing stored closures).
3. **Moving out of a value**: use `match move x { ... }`. **Critical:** in a `match move x` arm,
   every field pattern must be a plain binder or `..` (e.g. `SynExpr.App { flag, is_infix, func_expr, arg_expr, range }`).
   Do NOT use nested patterns, tuple patterns, or constructor/literal patterns on owned fields
   (e.g. `func_expr: SynExpr.Ident { .. }`, `flag: .Atomic`, `is_optional: false`, `typar_decls: .None`,
   `accessibility: .None`) inside that match: Blood then treats all bound fields as borrowed views
   and you get `view_escapes`. Instead bind `func_expr: f`, `flag: flag`, etc., then test/check with
   `if flag is .Atomic { ... }` or `match move f { ... }` in a separate nested match. Nested matches
   on *moved* fields are required; bind one level at a time.
   * For read-only matches (e.g. computing a range) nested patterns are fine, as long as you do not
     move results out.
   * `let (a, b) = tuple` works. Matching a tuple directly needs parentheses:
     `match (a, b) { (.Some(x), .Some(y)) => ... }` (and parenthesize tuple patterns in arms).
4. **Vectors replace F# lists.** `for x in vec { ... }` gives read views of elements; use
   `for x in move vec { ... }` to move owned elements into a new Vec / call a `move` parameter.
   `vec[i]` is a read view; `.clone()` gives an owned copy. Useful Vec ops: `Vec.new<T>()`,
   `Vec.with_capacity<T>(n)`, `.push(...)`, `.len()`, `.try_pop()` (returns Option, unlike
   `.pop()` which fails with `std.NotFound`), `.try_remove(i)` (returns Option, unlike `.remove`),
   `.reverse()` (`std.Vec.reverse(mut v)`), `.clone()`. Avoid `std.Vec.take` unless needed
   (requires `T: Default + Storable`).
5. **Strings**: mutable `let s = ""`; `s.push(x)` (str append), interpolate with `"${x}"`,
   slice `s[a..b]` (bytes). `std.text.join(vecOfStr, sep)` joins a `Vec<str>`. `String.concat` in
   reference actions = `std.text.join`; `isNil xs` = `xs.len() == 0` (helpers `is_nil`,
   `is_singleton`, `is_nil_or_singleton` exist in `parser_support.blood`).
6. **Options**: `.Some(v)`, `.None`, `is_some()`, `is_none()`. Match options with `match o { .Some(x) => ..., .None => ... }`.
   `Option.map`, `Option.defaultValue`, `Option.bind`, `Option.orElse` are not methods here;
   translate with `match`. `.None` usually needs a type annotation on the `let`.
7. **Loops**: `while cond { ... }`, `for i in 0u64..n` (half-open), `break` works inside loops.
   `loop { ... break ... }` exists. `if cond { ... } else { ... }` is an expression.
8. **Tuples**: `let (a, b) = x`; construct `(a, b)`. No `fst`/`snd` functions; destructure.
9. **Rust-like enums/structs**: construct with `Enum.Variant { field: value, ... }` (one field per
   line, comma optional in struct literals in this codebase). The AST is in `syntax/ast.blood` and
   trivia types in `syntax/ast_trivia.blood`. Use exact snake_case field names from there. F# record
   update `{ r with X = v }` becomes reconstructing all fields.
10. **No implicit discard of non-Copy owned values** (e.g. AST/Vec/str/AstRef). Every owned value
    must be moved/returned/consumed on every path. When a match arm ends without using a moved
    sub-value, either move it somewhere or keep it in the result; avoid binding fields you do not
    use in `match move` arms (use `..`).
11. **Error handling**: action functions have `fails { ParseAbort }`. Helpers that can raise are
    marked `fails { ParseAbort }`; propagate with `?`. `raise_parse_error_at<T>` is generic and
    diverges via `fail`; in an expression position write `raise_parse_error_at(mut env, m, msg)?`
    (or `let _: () = ...?;` as a statement).
12. **Type annotations**: annotate ambiguous `.None`/`.Some` or empty `Vec` types. `0u64` etc use
    suffixes; `i32` for ranges/line/col; `u64` for lengths/indices/ParseValue lists.
13. **Closures in action code**: only pass capturing closures directly to calls with parameter
    types written `f: T -> R` (e.g. `union_range_with_list_by(m, xs, { a => a.range })`). Do not
    bind them to locals or return/store them. Prefer explicit loops for complex lambdas.

## Reading RHS values and positions (`ReduceCtx`)

`ctx` is a mutable borrow. `ctx.arg(i)` **takes** the value in slot `i` (1-based `$i`) and leaves the
slot unusable, so call it once per `$i`. Use the typed helpers (all consume the slot):

`ctx.arg_bool/i8/i16/i32/i64/u8/u16/u32/u64/f32/f64/char/decimal/str`,
`arg_i8_bad(i)->(i8,bool)`, ... `arg_str_pair(i)->(str,str)`, `arg_str_bool(i)->(str,bool)`,
`arg_range(i)`, `arg_expr(i)`, `arg_pat(i)`, `arg_type(i)`, `arg_ident(i)`, `arg_long_ident(i)`,
`arg_typar(i)`, `arg_typar_decls(i)`, `arg_val_typar_decls(i)`, `arg_access(i)`, `arg_arg_pats(i)`,
`arg_binding(i)`, `arg_attribute_list(i)` (takes ONE `SynAttributeList`! for lists use
`arg_any_list` + `as_attribute_list` / or a list helper), `arg_component_info(i)`, `arg_val_info(i)`,
`arg_val_data(i)`, `arg_opt_raw(i)->POpt`, `arg_opt_bool/str/range/expr/pat/type(i)`,
`arg_plist(i)->PList`, `arg_expr_list(i)->Vec<SynExpr>`, `arg_pat_list(i)`,
`arg_type_list(i)`, `arg_range_list(i)`.
Generic ones added for any case: `ctx.arg_fn(i)->ParseFn`, `ctx.arg_tuple(i)->Vec<ParseValue>`,
`ctx.arg_any_list(i)->Vec<ParseValue>`, `ctx.arg_opt_any(i)->POpt`,
`ctx.arg_member_flags_builder_and_leading(i)->MemberFlagsBuilderAndLeading`. For any other AST type
call `ctx.arg(i)` and the matching `as_*` extractor from `parser_value.blood` (e.g.
`as_member_defn`, `as_syn_ident`, `as_syn_const`, `as_syn_measure`, `as_syn_rational_const`,
`as_record_binding`, `as_syn_typar_decl`, `as_syn_tuple_type_segment`, `as_match_clause`,
`as_name_pat_pair_field`, `as_syn_field_or_spread`, `as_union_case_kind`, `as_type_defn_kind`,
`as_syn_expr_record_field`, `as_syn_expr_record_field_or_spread`,
`as_syn_expr_anon_record_field`, `as_syn_expr_anon_record_field_or_spread`,
`as_syn_expr_spread`, `as_syn_type_spread`, `as_interpolated_string_part`,
`as_simple_pat`, `as_val_sig_access`, `as_open_decl_target`, `as_exception_sig`,
`as_static_optimization_constraint`, `as_leading_keyword`, `as_type_defn_leading_keyword`,
`as_interface_impl`, `as_union_case`, `as_enum_case`, `as_union_type_case`, etc. Look at
`parser_value.blood` for the complete list; if an AST type has no wrapper, report it.

Positions/ranges:
* `rhs parseState i` -> `ctx.rhs_range(i)`
* `rhs2 parseState i j` -> `ctx.rhs2_range(i, j)`
* `lhs parseState` -> `ctx.lhs_range()`
* `parseState.ResultStartPosition` -> `ctx.result_start_position()` (returns `ParsePos` with
  `file_index/line/column`; `mk_syn_range(p1,p2)` converts to `util.Range`)
* `(lhs parseState).Start` (a `pos`) -> `util.mk_pos(ctx.result_start_position().line, ctx.result_start_position().column)`
* Range helpers: `util.union_ranges(a,b)`, `util.with_start(pos, r)` (`withStart`),
  `util.with_end(pos, r)` (`withEnd`), `util.shift_start(line_delta, column_delta, r)`
  (`shiftStart`), `util.Range.start(r)`/`.end(r)` (positions), `util.Range.start_range(r)`,
  `util.Range.end_range(r)`, `util.Range.start_line(r)`, `util.Range.end_line(r)`,
  `util.Range.start_column(r)`, `util.Range.end_column(r)`, `util.Range.file_index(r)`,
  `range0()` (syntax zero range), `util.mk_file_index_range(file_index, startPos, endPos)`.
* `mkSynRange p1 p2` -> `mk_syn_range(p1, p2)`.

## Error / diagnostic helpers

* `errorR(Error(msg, m))` -> `report_error_r(mut env, m, msg)` where `msg` is a
  `(u32, str)` from `util.fscomp.*`.
* `reportParseErrorAt m msg` -> `report_parse_error_at(mut env, m, msg)`.
* `raiseParseErrorAt m msg` -> `raise_parse_error_at(mut env, m, msg)?` (generic; use in an
  expression position expecting a value, or `let _: () = ...?;`).
* `warning(Error(msg, m))` -> `warning_r(mut env, m, msg)`.
* `errorR(Deprecated(RichText.mkText msg, m))` / `deprecatedWithError (RichText.mkText msg) m` ->
  `deprecated_error_r(mut env, m, msg)` where `msg: str`.
* `errorR(IndentationProblem(msg, m))` -> `indentation_problem_r(mut env, m, msg)`.
* `libraryOnlyError m` / `libraryOnlyWarning m` -> `library_only_error_r(mut env, m)` /
  `library_only_warning_r(mut env, m)`.
* Parse error messages use generated `util.fscomp.<snake_case>` functions; e.g.
  `FSComp.SR.parsUnfinishedExpression s` -> `util.fscomp.pars_unfinished_expression(s)`;
  `FSComp.SR.lexOutsideThirtyTwoBitSigned()` -> `util.fscomp.lex_outside_thirty_two_bit_signed()`.
  Most return `(u32, str)`; those used only in `Deprecated(RichText.mkText ...)` return `str`.
  Verify in `util/fscomp.blood`.
* `parseState.LexBuffer.ReportLibraryOnlyFeatures` -> `env.report_library_only_features`.
* `parseState.LexBuffer.LanguageVersion` -> `env.lang_version`.
* `parseState.LexBuffer.CheckLanguageFeatureAndRecover LanguageFeature.X range` ->
  `env_check_language_feature_and_recover(mut env, "X", range)` (currently no-op for
  AllowTypedLetUseAndBang; versions deferred).
* `(getSynArgNameGenerator parseState.LexBuffer).Reset()` ->
  `SynArgNameGenerator.reset(mut env.store.arg_name_generator)`. Passing the generator to a helper:
  `mk_syn_fun_match_lambdas(mut env.store.arg_name_generator, ...)`.
* XML docs: `grabXmlDoc(parseState, attrs, i)` ->
  `grab_xml_doc_at_range_start(mut env, attrs, ctx.rhs_range(i))` (it inspects the range start; for
  nonempty attrs uses `attrs[0].range`); `grabXmlDocAtRangeStart(parseState, attrs, range)` ->
  `grab_xml_doc_at_range_start(mut env, attrs, range)`. `doc.MarkAsInvalid()` ->
  `mark_xml_doc_invalid(mut env, doc)`.

## ParseValue encoding contract (must match across all groups)

Semantic values flow through `ParseValue`. Use these exact encodings:

* AST types listed in `parser_value.blood`: `pv_expr`, `pv_pat`, `pv_type`, `pv_ident`,
  `pv_long_ident`, `pv_typar`, `pv_typar_decls`, `pv_val_typar_decls`, `pv_access`, `pv_arg_pats`,
  `pv_binding`, `pv_binding_return_info`, `pv_attribute`, `pv_attribute_list`, `pv_component_info`,
  `pv_val_info`, `pv_val_data`, `pv_val_sig`, `pv_arg_info`, `pv_return_info`, `pv_field`,
  `pv_enum_case`, `pv_union_case`, `pv_union_type_case`, `pv_member_defn`, `pv_member_sig`,
  `pv_type_defn`, `pv_type_defn_sig`, `pv_type_defn_repr`, `pv_type_defn_sig_repr`,
  `pv_type_defn_simple_repr`, `pv_type_constraint`, `pv_exception_defn`,
  `pv_exception_defn_repr`, `pv_module_decl`, `pv_module_sig_decl`, `pv_module_or_namespace`,
  `pv_module_or_namespace_sig`, `pv_parsed_impl_file_fragment`, `pv_parsed_sig_file_fragment`,
  `pv_parsed_impl_file`, `pv_parsed_sig_file`, `pv_parsed_script_interaction`,
  `pv_hash_directive`, `pv_hash_directive_arg`, `pv_member_flags`, `pv_member_kind`.
* Extra AST/helper types (`ParseAstExtra`): `pv_syn_ident`, `pv_syn_const`, `pv_syn_measure`,
  `pv_syn_rational_const`, `pv_record_binding`, `pv_syn_typar_decl`, `pv_syn_tuple_type_segment`,
  `pv_syn_expr_record_field`, `pv_syn_expr_record_field_or_spread`,
  `pv_syn_expr_anon_record_field`, `pv_syn_expr_anon_record_field_or_spread`,
  `pv_syn_expr_spread`, `pv_syn_type_spread`, `pv_interpolated_string_part`,
  `pv_match_clause`, `pv_name_pat_pair_field`, `pv_syn_field_or_spread`, `pv_union_case_kind`,
  `pv_type_defn_kind`, `pv_simple_pat`, `pv_val_sig_access`, `pv_open_decl_target`,
  `pv_exception_sig`, `pv_static_optimization_constraint`, `pv_leading_keyword`,
  `pv_type_defn_leading_keyword`, `pv_interface_impl`. (Matching `as_*` functions exist.)
* Primitives: `pv_unit()`, `pv_bool`, `pv_i8/i16/i32/i64`, `pv_u8/u16/u32/u64`, `pv_f32/f64`,
  `pv_char(u16)`, `pv_decimal`, `pv_str`, `pv_range`, `pv_string_kind`, `pv_byte_string_kind`,
  `pv_cont` (takes owned `LexContinuation`), `pv_bytes`, `pv_i8_bad...`, `pv_str_pair`,
  `pv_str_bool`, `pv_none()`, `pv_some(ParseValue)`, `pv_opt_range(Option<Range>)`,
  `pv_opt_expr(Option<SynExpr>)`.
* Lists: every F# list is a `ParseValue.List` of encoded element values. Construct with
  `pv_any_list(Vec<ParseValue>)` or the typed `pv_expr_list`, `pv_pat_list`, `pv_type_list`,
  `pv_range_list`, `pv_ident_list`, `pv_member_sig_list`, `pv_member_defn_list`,
  `pv_type_defn_sig_list`, `pv_type_defn_list`, `pv_module_decl_list`,
  `pv_module_sig_decl_list`, `pv_attr_list_vec`, `pv_field_list`, `pv_field_or_spread_list`,
  `pv_union_type_case_list`, `pv_name_pat_pair_list`, `pv_record_field_or_spread_list`,
  `pv_anon_record_field_or_spread_list`, `pv_interp_string_part_list`, `pv_match_clause_list`,
  `pv_str_list`, `pv_bool_list`. Extract with `ctx.arg_any_list(i)->Vec<ParseValue>` and convert
  each with the matching `as_*`, or typed `ctx.arg_expr_list(i)`, `as_ident_list`, etc. Note
  `ParseValue.List` is only for F# lists; `PList` inside is implementation detail. For an empty list
  of AST values, `pv_any_list(Vec.new<ParseValue>())` (or typed helper) is fine, but when consuming
  actions construct the element wrapper explicitly.
* Options: `pv_none()` / `pv_some(pv_x(...))`. Extract with `ctx.arg_opt_raw(i)` ->
  `POpt.None` / `POpt.Some(v)`; or `ctx.arg_opt_range/expr/pat/type/str/bool(i)`; or
  `as_opt(v)`.
* Tuples: construct with `pv_tuple2..pv_tuple8` or `pv_tuple_of_vec(Vec<ParseValue>)` with
  components encoded per above. Extract: `let parts = ctx.arg_tuple(i);` then
  `let a = as_expr(pv_take_tuple(mut parts, 0u64));` etc (`pv_take_tuple` consumes an indexed
  component from the `Vec<ParseValue>`). Specialized `arg_str_pair`, `arg_str_bool`,
  `arg_i32_bad`, ... exist.
* Choices (`Choice1Of2`/`Choice2Of2` used in `unionTypeRepr`/`firstUnionCaseDecl`): use the existing
  `pv_union_type_case(SynUnionTypeCase.Enum/Union)` and `as_union_type_case`; lists via
  `pv_union_type_case_list`/`as_union_type_case_list`.
* Functions/closures: **must** be represented with the defunctionalized `ParseFn` values in
  `syntax/parser_fns.blood` via `pv_fn(...)`. Do not write closure literals that capture and store
  them. See next section.

## Token payloads (common in productions near the top / `pars.fsy` declarations)

The lexer/filter token stream (`syntax/parser_tokens.blood`) encodes token payloads as follows
(see the declarations at top of `pars.fsy` for the F# type):

| Token | Payload in F# | ParseValue encoding |
|---|---|---|
| `IDENT`, `HASH_IDENT`, `PERCENT_OP`, `BINDER`, operators | string | `pv_str` -> `ctx.arg_str` |
| `KEYWORD_STRING` | `string * string` | `pv_str_pair` -> `ctx.arg_str_pair` |
| `INT8/INT16/INT32/INT64/NATIVEINT` | `int * bool` (bad_max) | `pv_iX_bad` -> `ctx.arg_i32_bad` etc |
| `UINT8..UNATIVEINT` | numeric | `ctx.arg_u32` etc |
| `IEEE32/IEEE64` | float | `ctx.arg_f32`/`arg_f64` |
| `CHAR` | char (UTF-16) | `ctx.arg_char` -> `u16` |
| `DECIMAL` | Decimal | `ctx.arg_decimal` |
| `BIGNUM` | `string * string` | `pv_str_pair` -> `ctx.arg_str_pair` |
| `LET`, `YIELD`, `YIELD_BANG`, `AND_BANG`, `OAND_BANG`, `OLET`, `LESS`, `GREATER` | bool | `pv_bool` -> `ctx.arg_bool` |
| `OBINDER` | string | `pv_str` |
| `ODECLEND` | `range * bool` | `pv_tuple2(pv_range, pv_bool)`; extract tuple + `as_range`/`as_bool` |
| `OBLOCKEND`, `ORIGHT_BLOCK_END` | range | `pv_range` -> `ctx.arg_range` |
| `STRING` / `INTERP_STRING_BEGIN_END` / `BEGIN_PART` | `string * SynStringKind * LexContinuation` | `pv_tuple3` -> unpack with `ctx.arg_tuple`, `as_str`, `as_string_kind`, `as_cont` |
| `INTERP_STRING_PART`, `INTERP_STRING_END` | `string * LexContinuation` | `pv_tuple2` -> `as_str`, `as_cont` |
| `BYTEARRAY` | `byte[] * SynByteStringKind * LexContinuation` | `pv_tuple3` -> `as_bytes`, `as_byte_string_kind`, `as_cont` |
| `LQUOTE`/`RQUOTE`/`RQUOTE_DOT`/`RQUOTE_BAR_RBRACE` | `string * bool` | `pv_str_bool` -> `ctx.arg_str_bool` |
| `EOF` | `LexContinuation` | `pv_cont` -> `as_cont` |
| keywords/no payload | unit | `pv_unit` (ignore `$i` or `as_unit` not needed) |

Synthetic lexfilter "coming soon"/`IS_HERE` tokens (`TYPE_COMING_SOON`, `OBLOCKEND_COMING_SOON`,
`BAR_JUST_BEFORE_NULL`, etc.) have `pv_unit` payloads. `parser_tokens.blood` maps them.

## Defunctionalized closures (`ParseFn`)

All semantic functions are values of `ParseFn` (see `syntax/parser_fns.blood`). Construct a closure
value in an action as `pv_fn(ParseFn.Variant(AstRef.new(CapVariant { field: value, ... })))`; fields
of `Cap*` structs are `pub` with exact names in `parser_fns.blood` / `parse_getset.blood`. Nested
closures captured by another closure are stored in `ParseValue` fields as `pv_fn(...)`; at apply
time, extract with `as_fn(pv)`. Apply helpers take `mut env` where diagnostics are needed and
return the semantic result; they are marked `fails { ParseAbort }` when they can raise/report
through `?`. Follow the exact helper call shapes:

* **fileModuleSpec / fileModuleImpl**
  * `ParseFn.FileSigNamed(AstRef<CapFileSigNamed>)` / `FileSigAnon`; `FileImplNamed` / `FileImplAnon`.
  * Cap fields as defined in `parser_fns.blood`. Values: `FileSigNamed { m2, path2, vis, attribs2,
    decls, xml_doc, attrs, m, m_module, is_rec2 }`, `FileSigAnon { decls, m, lhs_start }` (lhs_start
    is `util.Position`: `util.mk_pos(ctx.result_start_position().line, ctx.result_start_position().column)`),
    and impl equivalents with `Vec<SynModuleDecl>`.
  * Applying: `apply_file_sig(mut env, fn, mNamespaceOpt, isRec, path, xml) -> ParsedSigFileFragment`;
    `apply_file_impl(...) -> ParsedImplFileFragment`.
* **tyconSpfn / tyconSpfnRhsBlock / tyconSpfnRhs**
  * `Spfn75 { block: ParseValue, m_lhs, name_info, m_equals }` (prod 75);
    `Spfn76 { component_info, m_with_kwd, members, m }` (prod 76).
    Apply: `apply_tycon_spfn(mut env, fn, leadingKeyword, move name_info)? -> SynTypeDefnSig`.
  * `SpfnRhsBlock77 { m, rhs_fn: ParseValue, members4, opt_class1, opt_class2 }` (prod 77);
    `SpfnRhsBlock78 { m, rhs_fn, opt_class }` (prod 78). `opt_class*` tuples are
    `(Option<Range>, Vec<SynMemberSig>)` encoded as `ParseValue` via `pv_tuple2(pv_opt_range, pv_member_sig_list)`;
    convert to typed tuple when constructing the cap? **Cap fields have concrete Blood types**, so
    when constructing a closure you must extract the RHS values with `ctx.arg_*` / `as_*` and pass
    typed fields (e.g. `opt_class1` is a Blood tuple `(Option<Range>, Vec<SynMemberSig>)`). Do not
    put raw `ParseValue` in typed cap fields except where the field type is `ParseValue`
    (documented in `parser_fns.blood`, e.g. `rhs_fn`, `block`, `inner`, nested closures).
    Apply: `apply_tycon_spfn_rhs_block(mut env, fn, leading, mLhs, move nameInfo, mEquals)?`.
  * `SpfnRhs79 { simple_repr, repr_range }`, `SpfnRhs80 { needs_check, kind, decls,
    object_model_range }`, `SpfnRhs81 { m, ty, arity, invoke }`.
    Apply: `apply_tycon_spfn_rhs(mut env, fn, leading, nameRange, move nameInfo, mEquals,
    move augmentation)?`. Note `repr_range` = `SynTypeDefnSimpleRepr.range(simple_repr)` captured
    before move.
  * Constructing prod 77/78/79/80/81 needs `pv_fn(ParseFn.SpfnRhs... (AstRef.new(Cap..." ~ salted")))
    etc; the cap fields with `Option<...>`/tuples are typed Blood values, construct them from RHS via
    `ctx.arg_opt_range`, etc. (In prod 77 `$4` classSpfnMembers is `Vec<SynMemberSig>`:
    `ctx.arg(i)` then `as_member_sig_list`; `$5` opt_classSpfn is `(Option<Range>, Vec<SynMemberSig>)`.)
* **tyconDefn / tyconDefnRhsBlock / tyconDefnRhs**
  * `TyconDefn197 { component_info, m }`; `TyconDefn198 { component_info, m_with_kwd, class_defns,
    m }`; `TyconDefn199 { component_info, tc_def_repr, members, member_ctor_pattern, m_whole,
    m_equals, m_with }`; `TyconDefn200 { component_info, m_name, members, m_whole }`.
    Apply: `apply_tycon_defn(mut env, fn, leading)? -> SynTypeDefn`.
  * `TyconDefnRhsBlock201 { m, rhs_fn, members4, opt_class1, opt_class2 }`;
    `...202 { ..., opt_class1, m, rhs_fn, members4 }`; `TyconDefnRhsBlock203` (unit variant, no
    cap); `...204 { rhs_fn, m_with, opt_class }`.
    Apply: `apply_tycon_defn_rhs_block(mut env, fn, nameRange)? -> (SynTypeDefnRepr, Option<Range>, Vec<SynMemberDefn>)`.
  * `TyconDefnRhs205 { simple_repr, m }`; `...206 { needs_check, kind, decls, m }`;
    `...207 { m, ty, arity }`.
    Apply: `apply_tycon_defn_rhs(mut env, fn, nameRange, move augmentation)? -> (SynTypeDefnRepr, Vec<SynMemberDefn>)`.
  * Note prod 199/200 bodies do significant work *before* returning the closure; port that work in
    the action itself (calling `$8 nameRange` = `apply_tycon_defn_rhs_block(mut env, as_fn(ctx.arg_fn(8)), nameRange)?`),
    then store computed typed values in Cap.
* **memberCore** (prod 227/228/229; prod 230 returns a list directly via `mk_syn_member_defn_get_set`):
  `MemberCoreWithBody { inline_range, binding_pat, m_bind_lhs, opt_return_type, rhs, m_rhs,
  m_equals }`, `MemberCoreNoBody { inline_range, binding_pat, m_bind_lhs, opt_return_type, expr,
  m_end }`. `opt_return_type` typed `Option<(Option<Range>, SynReturnInfo)>`.
  Apply: `apply_member_core(mut env, fn, vis, flagsAndLeading, move attrs, rangeStart)? -> Vec<SynMemberDefn>`.
* **valDefnDecl / autoPropsDefnDecl / fieldDecl**:
  `ValDefn { m_val, opt_mutable, opt_access, id, ty }`; apply
  `apply_val_defn_decl(mut env, fn, rangeStart, move attribs, mStaticOpt) -> Vec<SynMemberDefn>`.
  `AutoPropDefn { m_val, opt_access, id, typ, m_equals, expr, m_with, get_set, get_set_opt,
  getter_access, setter_access }`; `id` is `Option<Ident>`; apply
  `apply_auto_prop_defn(mut env, fn, move attribs, flags, rangeStart) -> Vec<SynMemberDefn>`.
  `FieldDecl { id_opt, typ_opt, is_mutable, vis }`; apply
  `apply_field_decl(mut env, fn, move attribs, mStatic, rangeStart, leadingKeyword) -> SynField`.
  (Note `fieldDecl` action returns a function; its caller applies it with `attrs mStatic
  rangeStart leadingKeyword`, i.e. `apply_field_decl(...)`; the four productions map to the same
  cap variant.)
* **attrUnionCaseDecl(s)**:
  `UnionCaseDeclUnion { attributes, access, id: Option<SynIdent>, kind, m_of, m_decl: Option<Range> }`
  (id/m_decl None where the reference computes them from the `mBar` argument at apply time);
  `UnionCaseDeclEnum { attributes, id, expr, m_equals, m_decl }`.
  Apply: `apply_attr_union_case_decl(mut env, fn, move xmlDoc, mBar) -> SynUnionTypeCase`
  (returns `SynUnionTypeCase.Enum/Union`).
  `UnionCaseDeclsCons { head: ParseValue, bar: (PreXmlDoc, Range), tail: ParseValue }` (head/tail are
  `pv_fn(...)`); `UnionCaseDeclsSingle { head: ParseValue }`.
  Apply: `apply_attr_union_case_decls(mut env, fn, move xmlDoc, mBar) -> Vec<SynUnionTypeCase>`.
  `barAndgrabXmlDoc` returns tuple `(PreXmlDoc, Range)` encoded with `pv_tuple2` at semantic level;
  when storing in cap extract typed `(PreXmlDoc, Range)`.
* **atomicExprQualification**:
  `AtomicQualDot { ident: SynIdent }`; `AtomicQualMissing { report_range: Option<Range>,
  is_global: bool }` (for prod 850 GLOBAL pass `report_range: .Some(<? apex report range>)`; the
  reference uses `rhs parseState 3`, which is out of range for this 1-symbol rule; use a safe
  fallback `ctx.lhs_range()` if `ctx.arg_starts.len()<3` — note in `ReduceCtx` you can check
  `ctx.arg_starts.len()`, otherwise use `ctx.rhs_range(1)`; this is a rare error path); prod 851
  empty and 852 recover use `report_range: .None, is_global: false`;
  `AtomicQualUnionCaseField { field_num, lhs_range }` (`lhs_range = ctx.lhs_range()` captured at
  reduce); `AtomicQualParen { paren_expr, lpr, rpr, lhs_range }`;
  `AtomicQualBrack { index_expr }`; `AtomicQualBrackRecover { index_expr }`;
  `AtomicQualBrackError { m_arg }`; `AtomicQualBrackRecover2 { m_arg }`.
  Apply: `apply_atomic_qualification(mut env, fn, e, mLhs, mDot) -> SynExpr` for 849-858.
  Actions 849/850/851/852/853/854/855/857/858 return closures directly; 856 reports at reduce time
  then returns closure.
* **ifExprCases**: `IfExprCases { expr_then, m_then, m_else, else_expr }` where `m_else:
  Option<Range>`, `else_expr: Option<SynExpr>`; apply
  `apply_if_expr_cases(fn, exprGuard, mIf, isElif) -> SynExpr`.
* **whileExprCore**: one variant `WhileExprCore(AstRef<CapWhileExprCore>)` with cap
  `{ kind: u8, guard: Option<SynExpr>, body: Option<SynExpr>, m_aux: util.Range, m_done:
  util.Range, recover_bool: bool }`. Map prods:
  * 759: kind 0, guard Some($1), body Some($3), m_done=$4(range), m_aux=range0(), recover_bool false.
  * 760: kind 1, guard Some($1), body Some($3), recover_bool=$4. (m_done/m_aux range0)
  * 761: kind 2, guard Some($1), m_aux=rhs_range(3), m_done=$4. (body None)
  * 762: kind 3, guard Some($1), recover_bool=$2.
  * 763: kind 4, recover_bool=$1.
  * 764: kind 5, m_aux=rhs_range(1), m_done=$2.
  Apply: `apply_while_expr_core(mut env, fn, mKeyword) -> (DebugPointAtWhile, SynExpr,
  SynExpr, Range)`.
* **patternClauses**:
  Actions call `mk_match_clauses(...)` or `mk_match_clauses_recover_missing_result(...)`, both
  return `ParseValue` (a `PatternClausesBase` closure). Parameters:
  `mk_match_clauses(pat, mWhen, guard, mArrow, resultExpr, mNextBar, nextClauses:
  Option<ParseFn>, mLastOuter) -> ParseValue`.
  `mk_match_clauses_recover_missing_result(pat, mWhen, guard, debugStr, mExpr: Option<Range>,
  mNextBar, nextClauses, mLastOuter) -> ParseValue`.
  For prod 779's inner `fun mNextBar -> ...` closure passed as `nextClauses`, construct
  `pv_fn(ParseFn.PatternClausesWrapBar(AstRef.new(CapPatternClausesWrapBar { inner: pv_fn(...$5),
  m_bar1, m_bar2 })))` where `$5` is patternClauses closure -> pass as `Some(as_fn(...))`.
  Applying patternClauses closures (when a rule does `$2 Some ...` or `$5 mBar`):
  `apply_pattern_clauses(mut env, fn, mBarArg) -> (Vec<SynMatchClause>, Range)`.
  Note mk_match_clauses takes typed args; `$1` patternAndGuard is semantic tuple
  `(SynPat, Option<Range>, Option<SynExpr>)` -> unpack with `ctx.arg_tuple`; `$2` patternResult is
  `(Option<Range>, SynExpr)` -> unpack.
* **listExprElements / arrayExprElements**: `ListExprElem { expr: Option<SynExpr>, is_array: bool }`;
  apply `apply_list_expr_elem(fn, mLhs) -> SynExpr` (returns `ArrayOrListComputed` or empty
  `ArrayOrList`). Element values are `fn` (not pair).
* **braceExprBody / objExpr / computationExpr**:
  * `RecordExprFromRange { base_info, copy_info, record_fields }` (typed fields in
    `parser_fns.blood`); `apply_record_expr_from_range(fn, m) -> SynExpr`.
  * `ObjExprFromRange { obj_type, arg_options, with_keyword, bindings, members, extra_impls,
    new_expr_range }`; `apply_obj_expr_from_range(fn, m) -> SynExpr`. `objExprBaseCall` returns
    `(SynType, Option<(SynExpr, Option<Ident>)>)`; unpack it.
  * `ComputationExprFromRange { expr }`; apply with `apply_expr_from_range(fn, m) -> SynExpr`.
  * braceExprBody `recdExpr` pair is `(range, fn)` semantic value: encode as
    `pv_tuple2(pv_range(lhs), pv_fn(ParseFn.RecordExprFromRange(...)))`; objExpr already returns a
    pair from actions 963-965: encode `pv_tuple2(pv_range(fullRange), pv_fn(ParseFn.ObjExprFromRange(...)))`;
    computationExpr prod 912 returns `pv_tuple2(pv_range(expr.range()), pv_fn(ParseFn.ComputationExprFromRange(...)))`.
    braceExpr rules 899-904 take that pair, destructure `(m, r)` via `ctx.arg_tuple`, and call
    `apply_expr_from_range(as_fn(r), range)`.
* **braceBarExprCore**: `BraceBarAnon { copy_info, fields, m_left, m_right }` (copy_info typed
  `Option<(SynExpr, (Range, Option<Position>))>`, fields `Vec<SynExprAnonRecordFieldOrSpread>`);
  `BraceBarArb { m_left, m_right }`; `BraceBarEmpty { m_left, m_right }`.
  Apply `apply_brace_bar_expr(fn, mStructOpt) -> SynExpr` (mStructOpt is `Option<Range>`).
  For 981/982 use `BraceBarAnon` with `m_right` = right brace range (981) or recdExprCore range
  (982); 983 `BraceBarArb`; 984/985 `BraceBarEmpty` with m_right = m_left (984) or bar_rbrace
  range (985) (the helper computes union appropriately). `flds` in 981/982 are built from
  `SynExprRecordFieldOrSpread` into `SynExprAnonRecordFieldOrSpread` in the action itself, as in
  reference.
* **parenPatternBody**: `ParenPatternBody { pat: Option<SynPat> }` (prod 574 Some, prod 575 None);
  apply `apply_paren_pattern_body(fn, m) -> SynPat`.
* **typedSequentialExprBlockR / parenExprBody / inlineAssemblyExpr**:
  All are `range -> SynExpr` values. Use:
  * `TypedBlockRExpr { expr: Option<SynExpr> }` (613/614 Some; 615 None -> arb). Also usable for
    parenExprBody prod 893 `fun _ -> expr`: `TypedBlockRExpr { expr: .Some(expr) }` because
    `apply_expr_from_range` returns expr unchanged for Some.
  * `TraitCallFromRange { typars, member_sig, expr }` (prod 892).
  * `InlineAssemblyExpr { type_args, args, ret_ty }` (prod 920; note libraryOnlyWarning report
    happens in the action at reduce time; `il_code` is `ILObject.Opaque`; action 920 builds
    `type_args`, `args` reversed `List.rev $4`, `ret_ty`).
  Apply with `apply_expr_from_range(fn, m) -> SynExpr`.
  (For prod 920 the reference passes `$3` typeArg list, `List.rev $4` args, `$5` ret types; keep
  exact order/encoding: type args list is `Vec<SynType>` semantic list, args `Vec<SynExpr>`, rets
  `Vec<SynType>`.)
* **localBinding / attr_localBinding / localBindings / BindingSetPreAttrs / binding honors**:
  * `LocalBinding(AstRef<CapLocalBinding>)` with cap `{ mode, inline_range, is_mutable_range,
    binding_pat, m_bind_lhs, opt_return_type, expr: Option<SynExpr>, m_rhs, m_equals:
    Option<Range>, static_optimizations, m_whole }`:
    - prod 463: mode=0, expr=Some(expr), m_rhs=expr.Range, m_equals=Some(rhs5),
      static_optimizations=opts, m_whole=0? Set m_whole=range0 (unused mode0; `apply` computes
      union with attrs from `leading_keyword.range` and `m_rhs`).
      Note localBindingRange returned in tuple is `union_range_with_list_by`? Reference
      `localBindingRange = unionRanges (rhs2 1 5) mRhs`; first tuple component = that range.
    - prod 464: mode=1, expr=None, m_bind_lhs from bindingPattern, m_rhs=rhs_range(5),
      m_equals=Some(rhs_range(5)), m_whole=rhs2_range(1,5), static_optimizations empty.
      Return tuple `(m_whole, pv_fn(LocalBinding(cap)))`.
    - prod 465: mode=2, expr=None, m_rhs = `util.Range.end_range(mWhole)`, m_equals=None,
      m_whole=mWhole computed by action; report error at reduce time if `not $5`.
      Return tuple `(mWhole, pv_fn(...))`.
    Apply helper: `apply_local_binding(mut env, fn, move xmlDoc, move attrs, vis, leadingKeyword) -> SynBinding`.
  * `AttrLocalBinding { local_fn: ParseValue, attrs2: Vec<SynAttributeList> }` where local_fn is
    `pv_fn(LocalBinding(...))`; apply
    `apply_attr_local_binding(mut env, fn, xmlDoc, attrs, vis, leading, isFirst)`.
  * `LocalBindings { first: Option<ParseValue>, more_bindings: Vec<SynBinding> }`; first is
    `Option<pv_fn(AttrLocalBinding)>`; apply
    `apply_local_bindings(mut env, fn, xmlDoc, attrs, vis, leading) -> Vec<SynBinding>`.
    Reference localBindings action:
      `moreLocalBindings` semantic value is a list of pairs `(SynBinding, Range)`; actions
      3353/3361/3363 map to `LocalBindings` with `first` and `more_bindings`.
      For prod 458 (`attr_localBinding moreLocalBindings`): `moreLocalBindings` returns
      `Vec<(SynBinding, Range)>`; compute `moreBindings`/`moreRanges`; if `$1` Some pair:
      return `(Some lastRange, pv_fn(LocalBindings { first: Some(local_fn), more_bindings }))`;
      else `(moreLocalBindingsLastRange, pv_fn(LocalBindings { first: None, more_bindings }))`.
      Note `moreBindings` from `moreLocalBindings` are already bindings; in reference item
      projection `(attrLocalBindingBuilder xmlDoc [] None leadingKeyword false, localBindingRange)`
      (prod 3361) means each `moreLocalBindings` element is a pair `(SynBinding, Range)`: compute
      binding with leadingKeyword = `SynLeadingKeyword.And(rhs parseState 1)` and xmlDoc from
      `grabXmlDoc(parseState, [], 1)`/`2` (use `grab_xml_doc_at_range_start(mut env, Vec.new(), ctx.rhs_range(1))`,
      and if empty grab rhs_range(2)), cache the results in a Vec passed to LocalBindings as
      `more_bindings`; ranges return as tuple with parent.
      Prod 3361 (`moreLocalBindings: AND attr_localBinding moreLocalBindings`) returns a list of
      `(SynBinding, Range)`; implement with multi-element list encoding recursively
      (`pv_any_list` of `pv_tuple2(pv_binding, pv_range)`).
  * `BindingSetPreAttrs`: construct via
    `mk_binding_set_pre_attrs(m, isRec, isUse, move decls_pre_attrs_fn, bindingSetRange)`.
    `decls_pre_attrs` is a `ParseFn` closure with signature `(attrs, vis) -> (freeAttrs,
    binds)`; available variants:
    - `BindingPreAttrsLet { is_rec, local_bindings_fn: ParseValue (pv_fn(LocalBindings)),
      leading_keyword, m_let_kwd }`. Construct for defnBindings/hardwhiteLetBindings prods
      430/433: the reference closure does xmlDoc grab at rhs 1 = mLetKwd, calls
      apply_local_bindings with attrs/vis/leading keyword, reports `parsLetAndForNonRecBindings`
      if `!isRec && binds.len()>1`, returns `( [], binds)`. For `BindingSetPreAttrs` fields:
      m = mLetKwd, is_rec, is_use, binding_set_range computed from lastRange (rhs2 1 2 if none),
      or `hardwhiteLetBindings` bindingSetRange and mWhole; follow reference exactly.
    - `BindingPreAttrsDo { m_do, m_whole, expr: SynExpr }` for doBinding/hardwhiteDoBinding;
      apply returns `(attrs, [mk_syn_do_binding(env, vis, m_do, expr, m_whole)])`.
    - `BindingPreAttrsExtern` for `cPrototype` prod 442: this closure is the `decls_pre_attrs` of
      `BindingSetPreAttrs(bindRange,false,false,$1,bindRange)`. Construct cap fields from action:
      `m_extern`, `rty: SynReturnInfo`, `vis`, `nm`, `args`, `commas`, `nmm = rhs_range(3)`,
      `argsm = rhs_range(6)`, `m_bind_lhs = ctx.lhs_range()`, `rhs_expr` (built exactly as in
      reference using ident("failwith", rhs6) and Const String at rhs8), `m_rhs = ctx.lhs_range()`.
      Apply returns `([], [binding])`.
    - `hardwhiteDefnBindingsTerminator` returns `(reporter, mIn, Option<Range>)` encoded as
      `pv_tuple3(pv_fn(ParseFn.ReporterNoop or ReporterUnmatched), pv_opt_range or pv_none, pv_opt_range or pv_some(pv_range))`.
      `ODECLEND` -> ReporterNoop; recover -> ReporterUnmatched. `mIn` from ODECLEND payload tuple
      `(mToken, isFromInKeyword)`; `mToken` is range payload. The third `mToken` Option range.
      Applying reporter: `apply_reporter(mut env, fn, kwd, m)`.
  * defnBindings / doBinding / hardwhiteLetBindings / hardwhiteDoBinding / classDefnBindings
    actions return tuples:
    - `defnBindings` prod 430 returns `BindingSetPreAttrs` directly (not a tuple? reference action
      returns `BindingSetPreAttrs(...)`, semantic type is BindingSetPreAttrs). Encode as ParseValue?
      `BindingSetPreAttrs` is a struct; semantic value of nonterminal defnBindings is
      BindingSetPreAttrs. **Representation in ParseValue:** we did not add a ParseValue variant for
      BindingSetPreAttrs; store it as a tuple `pv_tuple5(pv_range(m), pv_bool(is_rec),
      pv_bool(is_use), decls_pre_attrs_pv, pv_range(binding_set_range))`? This would be error-prone
      across groups. Better: use a helper encoding? Let's define explicit ParseValue helpers in
      `parser_fns.blood`? We can add `pv_binding_set`? Wait `BindingSetPreAttrs` occurs in:
        * defnBindings (prods 430,431) semantic value
        * doBinding prod432 semantic value
        * hardwhiteLetBindings prod433 semantic value (returns tuple `(BindingSetPreAttrs, Range, Option<Range>)` per reference? Let's check pars.fsy type: hardwhiteLetBindings action returns `BindingSetPreAttrs(...), unionRanges mLetKwd bindingSetRange, mIn`? Earlier action snippet ended `BindingSetPreAttrs(...), (unionRanges mLetKwd bindingSetRange), mIn`. Yes tuple of 3!)
        * hardwhiteDoBinding prod434/435 returns tuple `(BindingSetPreAttrs, SynExpr)`.
        * classDefnBindings prod436-439 returns tuple `(BindingSetPreAttrs, Option<Range>)`.
      Better add ParseAstExtra variant `BindingSetPreAttrs(AstRef<BindingSetPreAttrs>)` with pv/as
      helpers! Then actions store/retrieve easily. Let's add this before subagents.
    - `mk_defn_bindings` takes `BindingSetPreAttrs`; callers unpack via
      `as_binding_set_pre_attrs`. We'll add parser_value extra variant + helpers.
* **BindingSetPreAttrs semantic value**: `BindingSetPreAttrs` is a Blood struct (see end of
  `parser_fns.blood`, fields `m`, `is_rec`, `is_use`, `decls_pre_attrs: ParseValue`,
  `binding_set_range`). It is stored in `ParseValue` with `pv_binding_set_pre_attrs(bs)` and
  extracted with `as_binding_set_pre_attrs(v)` / `ctx.arg_binding_set_pre_attrs(i)`. Construct it
  with `mk_binding_set_pre_attrs(m, is_rec, is_use, move decls_pre_attrs_fn, binding_set_range)`
  (the fourth param is a `ParseFn`, e.g. `ParseFn.BindingPreAttrsLet(...)`), then wrap in
  `pv_binding_set_pre_attrs(...)` when returning it as a semantic value. For `hardwhiteLetBindings`
  the grammar returns a 3-tuple `(BindingSetPreAttrs, Range, Option<Range>)` encoded
  `pv_tuple3(pv_binding_set_pre_attrs(bs), pv_range(m), pv_opt_range(mIn))`; `hardwhiteDoBinding`
  returns `(BindingSetPreAttrs, SynExpr)` encoded `pv_tuple2(pv_binding_set_pre_attrs(bs),
  pv_expr(e))`; `classDefnBindings` returns `(BindingSetPreAttrs, Option<Range>)` encoded
  `pv_tuple2(pv_binding_set_pre_attrs(bs), pv_opt_range(mIn))`.
* **memberFlags / abstractMemberFlags** actions return `(flagsBuilder, leadingKeyword)`: encode as
  `pv_member_flags_builder_and_leading(builder, leading)`; extract via
  `as_member_flags_builder_and_leading` or `ctx.arg_member_flags_builder_and_leading(i)`.
  `memberFlags`:
    STATIC MEMBER -> `MemberFlagsBuilder.Static`, leading `StaticMember { static_range, member_range }`
    STATIC -> Static, `Static { static_range }` (reference comment: both `StaticMemberFlags`,
      leading is `Static(mStatic)`).
    MEMBER -> NonVirtual, `Member { member_range }`
    OVERRIDE -> Override, `Override { override_range }`
    DEFAULT -> Override, `Default { default_range }`
  `abstractMemberFlags`:
    ABSTRACT -> AbstractInstance, `Abstract { abstract_range }`
    ABSTRACT MEMBER -> AbstractInstance, `AbstractMember { abstract_range, member_range }`
    STATIC ABSTRACT -> AbstractStatic, `StaticAbstract { static_range, abstract_range }` (warning tcUsingInterfacesWithStaticAbstractMethods at rhs2 1 2)
    STATIC ABSTRACT MEMBER -> AbstractStatic, `StaticAbstractMember { static_range, abstract_range, member_range }` (same warning)
* **GetSet elements**: `classDefnMemberGetSetElement` prod 226 returns `pv_get_set_element(mOptInline,
  attrs, bindingPat, mBindLhs, optReturnType, mEquals, expr, mExpr)` (element struct
  `GetSetElement`, `optReturnType` is `Option<(Option<Range>, SynReturnInfo)>`). Storage in lists:
  product 224 `classDefnMemberGetSetElements` returns tuple `(Vec<GetSetElement>, Option<Range>)`
  encoded as `pv_tuple2(pv_any_list(element_pvs), pv_opt_range(mAnd))` where each element is
  `pv_get_set_element(...)` (or just list of those pvs; use `pv_any_list`). `classDefnMemberGetSet`
  prods 221-223 return `(mWithKwd, (elements, mAnd))` encoded as
  `pv_tuple2(pv_range(mWith), pv_tuple2(pv_any_list(elements_pvs), pv_opt_range(mAnd)))`.
  When prod 230 calls `mk_syn_member_defn_get_set`, unpack `$4`: outer tuple
  `(mWith, inner)` where inner `(elementsPvs, mAnd)`; convert elements with `as_get_set_element`
  and call:
  `mk_syn_member_defn_get_set(mut env, opt_inline, mWith, elements, mAnd, mWhole, propertyNameBindingPat, optPropertyType, visNoLongerUsed, flagsAndLeading, move attrs, rangeStart)?`
  where `mWhole` is computed as in prod 230: union of rhs_range(2) and each element's mExpr range
  (`(rhs parseState 2, elements) ||> unionRangeWithListBy (fun (_,_,_,_,_,_,m2)->m2)`), and
  `$1` opt_inline is `Option<Range>`, `$2` bindingPattern tuple `(SynPat, Range)` -> propertyNameBindingPat
  = first, `$3` optPropertyType, `$5` flagsAndLeading (from `$3` of classDefnMember? check prod 230
  RHS: `opt_inline bindingPattern opt_topReturnTypeWithTypeConstraints classDefnMemberGetSet`; in
  `classDefnMember` prod235 call `$4 $2 flags $1 rangeStart`; wait prod 230 action shown earlier:
```
let mWith, (elements, mAnd) = $4
...
mkSynMemberDefnGetSet parseState $1 mWith elements mAnd mWhole propertyNameBindingPat optPropertyType
```
Where are vis/flags/attrs/rangeStart? They come from production 230? `memberCore` prod 230's action snippet ended at `mkSynMemberDefnGetSet parseState $1 mWith ... optPropertyType` — I missed rest? Let's re-inspect prod 230 full action; likely tail has `visNoLongerUsed...` etc. We saw earlier output truncated at `optPropertyType` maybe more lines! Need check. Let's inspect catalog/prod 230 full text later; subagent will see it. In our getset helper signature matches full mkSynMemberDefnGetSet; action will pass all args. Good.

## Helper function mapping (ported in `syntax/parser_support.blood`, `syntax_tree_ops.blood`, `syntax/pretty_naming.blood`, `parse_getset.blood`)

F# helper -> Blood port:
```
ident(s, r) / mkSynId(m, s) -> ident(s, r) / mk_syn_id(m, s)
mkSynIdGet(m,n) -> mk_syn_get? no: mk_syn_id_get(m,n)
mkSynLidGet(m,path,n) -> mk_syn_lid_get(m,path,n)
mkSynIdGetWithAlt -> mk_syn_id_get_with_alt(m,id,altInfo)
mkSynSimplePatVar(isOpt,id) -> mk_syn_simple_pat_var(is_opt,id)
mkSynCompGenSimplePatVar -> mk_syn_comp_gen_simple_pat_var(id)
mkSynUnit(m) -> mk_syn_unit(m)
mkSynUnitPat(m) -> mk_syn_unit_pat(m)
mkSynDelay(m,e) -> mk_syn_delay(m,e)
mkSynOperator(opm,oper) -> mk_syn_operator(opm,oper)
mkSynInfix(opm,l,oper,r) -> mk_syn_infix(opm,l,oper,r)
mkSynBifix(m,oper,x1,x2) -> mk_syn_bifix(m,oper,x1,x2)
mkSynTrifix -> mk_syn_trifix(m,oper,x1,x2,x3)
mkSynPrefixPrim(opm,m,oper,x) -> mk_syn_prefix_prim(opm,m,oper,x)
mkSynPrefix(opm,m,oper,x) -> mk_syn_prefix(opm,m,oper,x)
mkSynCaseName(m,n) -> mk_syn_case_name(m,n)
mkSynApp1..5 -> mk_syn_app1..5(f,x...,m)
mkSynDotParenSet/QMarkSet/DotBrackGet -> mk_syn_dot_paren_set, mk_syn_qmark_set, mk_syn_dot_brack_get
mkSynAssign(l,r) -> mk_syn_assign(l,r)
mkSynDot(mDot,m,l,SynIdent(r,trivia)) -> mk_syn_dot(m_dot,m,l,SynIdent.SynIdent { ident:r, trivia:trivia })
mkSynDotMissing -> mk_syn_dot_missing(m_dot,m,expr)
mkSynFunMatchLambdas(gen,isMember,wholem,ps,arrow,e) ->
   mk_syn_fun_match_lambdas(mut env.store.arg_name_generator, is_member, wholem, ps, arrow, e)
mkSynBinding(xmlDoc,headPat)(vis,isInline,isMutable,mBind,spBind,retInfo,rhs,mRhs,staticOpts,attrs,memberFlagsOpt,trivia) ->
   mk_syn_binding(xmlDoc, head_pat, vis, is_inline, is_mutable, m_bind, sp_bind, ret_info, rhs, m_rhs, static_optimizations, attrs, member_flags_opt, trivia)
   (ret_info type is Option<(Option<Range>, SynReturnInfo)>!)
mkSynBindingRhs -> mk_syn_binding_rhs
mkAndBang(mKeyword,pat,returnInfo,rhs,mWhole,mEquals) -> mk_and_bang(...)
mkReflected? no
mkSynDoBinding(vis,mDo,expr,m) -> mk_syn_do_binding(mut env, vis, m_do, expr, m)
mkSynExprDecl(e) -> mk_syn_expr_decl(e)
addAttribs attrs p -> add_attribs(attrs, p)
unionRangeWithPos(r,p) -> union_range_with_pos(r,p)
unionRangeWithListBy (fun x -> ...) m xs / `(m, xs) ||> unionRangeWithListBy f` -> union_range_with_list_by(m, xs, { x => ... })
unionRangeWithXmlDoc doc range -> union_range_with_xml_doc(doc, range)
unionRanges a b -> util.union_ranges(a,b)
withStart pos r -> util.with_start(pos,r)
withEnd pos r -> util.with_end(pos,r)
shiftStart l c r -> util.shift_start(l,c,r)
mkSynAnonField(ty,xmlDoc) -> syn_anon_field(ty,xml_doc)
mkSynNamedField(id,ty,xmlDoc,m) -> syn_named_field(id,ty,xml_doc,m)
mkSynTypeTuple elements -> mk_syn_type_tuple(elements)
mkSynPatVar(vis,id) -> mk_syn_pat_var(vis,id)
mkSynThisPatVar(id) -> mk_syn_this_pat_var(id)
mkSynPatMaybeVar(lid,vis,m) -> mk_syn_pat_maybe_var(lid,vis,m)
exprFromParseError e -> expr_from_parse_error(e)
patFromParseError p -> pat_from_parse_error(p)
arbExpr(debugStr, r) -> arb_expr(debug_str, r)
mkSynTypeTuple -> mk_syn_type_tuple
getTypeFromTuplePath / MultiDimensionArrayType / TypesForTypar / getGetterSetterAccess: not needed by parser actions
```
ParseHelpers / SyntaxTreeOps ports:
```
warningStringOfCoords/Pos -> warning_string_of_coords / warning_string_of_pos
grabXmlDoc(parseState, attrs, i) -> grab_xml_doc_at_range_start(mut env, attrs, ctx.rhs_range(i))
grabXmlDocAtRangeStart(parseState, attrs, range) -> grab_xml_doc_at_range_start(mut env, attrs, range)
checkEndOfFileError t -> check_end_of_file_error(mut env, t)
reportParseErrorAt m s -> report_parse_error_at(mut env, m, s)
raiseParseErrorAt m s -> raise_parse_error_at(mut env, m, s)?
errorR(Error(s,m)) -> report_error_r(mut env, m, s)
warning(Error(s,m)) -> warning_r(mut env, m, s)
mkSynMemberDefnGetSet ... -> mk_syn_member_defn_get_set(mut env, optInline, mWith, move elements, mAnd, mWhole, move propertyNameBindingPat, move optPropertyType, visNoLongerUsed, flags, move attrs, rangeStart)?
adjustHatPrefixToTyparLookup mFull expr -> adjust_hat_prefix_to_typar_lookup(mut env, mFull, expr)?
mkSynTypeTuple -> mk_syn_type_tuple
rebindRanges first fields lastSep -> rebind_ranges(move first, move fields, last_sep)
mkRecdField lid -> mk_recd_field(lid)
mkUnderscoreRecdField m -> mk_underscore_recd_field(m)
prependIdentInLongIdentWithTrivia ident mDot lid -> prepend_ident_in_long_ident_with_trivia(ident, m_dot, lid)
mkDynamicArgExpr e -> mk_dynamic_arg_expr(e)
normalizeTuplePat pats commas -> normalize_tuple_pat(pats, commas)
addEmptyMatchClause mBar1 mBar2 clauses -> add_empty_match_clause(m_bar1, m_bar2, clauses)
mkSynLetBangBinding -> mk_syn_let_bang_binding
mkSynLetBangExpression(mIn,mWhole,body,(pat,retInfo,rhs,andBangs,leadingKeyword,mEquals,isUse)) ->
   mk_syn_let_bang_expression(m_in, m_whole, body, pat, return_info, rhs, and_bangs, leading_keyword, m_equals, is_use)
mkLetExpression(mIn,mWhole,body,bindingSet) -> mk_let_expression(mut env, m_in, m_whole, body, move binding_set)?
mkClassMemberLocalBindings(isStatic, initialRangeOpt, attrs, vis, bs, mIn) ->
   mk_class_member_local_bindings(mut env, is_static, initial_range_opt, move attrs, vis, move bs, m_in)?
mkDefnBindings(mWhole, bs, attrs, vis, attrsm, mIn) ->
   mk_defn_bindings(mut env, m_whole, move bs, move attrs, vis, attrsm, m_in)?
mkDefnBindings (m, bs,...) ...
idOfPat m p -> id_of_pat(mut env, m, p)?
checkForMultipleAugmentations m a1 a2 -> check_for_multiple_augmentations(mut env, m, a1, a2)? (and _sig for SynMemberSig)
rangeOfLongIdent lid -> range_of_long_ident(lid)
appendValToLeadingKeyword mVal lk -> append_val_to_leading_keyword(m_val, lk)
mkSynUnionCase attrs access id kind mOf mDecl (xmlDoc,mBar) ->
   mk_syn_union_case(mut env, attrs, access, id, kind, m_of, m_decl, xml_doc, m_bar)
mkAutoPropDefn mVal access ident typ mEquals expr (mWith,(getSet,getSetOpt,getterAccess,setterAccess)) xmlDoc attribs flags rangeStart ->
   mk_auto_prop_defn(m_val, access, id (Option<Ident>), typ, m_equals, expr, m_with, get_set, get_set_opt, getter_access, setter_access, xml_doc, attribs, flags, range_start)
   (note flags is MemberFlagsBuilderAndLeading; id param is Option<Ident>; for ident pass .Some(id))
mkSynField parseState idOpt t isMutable vis attributes mStatic rangeStart leadingKeyword ->
   mk_syn_field(mut env, id_opt, t, is_mutable, vis, attributes, m_static, range_start, leading_keyword)
mkValField parseState mVal isMutable access idOpt typ rangeStart attribs mStaticOpt ->
   mk_val_field(mut env, m_val, is_mutable, access, id_opt, typ, range_start, attribs, m_static_opt)
leadingKeywordIsAbstract -> leading_keyword_is_abstract
mkAbstractMember parseState attrs accessBeforeKeyword memberFlags accessBeforeId mInline id typeParams typeWithConstraints accessors ->
   see signature in parser_support.blood: mk_abstract_member(mut env, attrs, access_before_keyword, rhs_range(2), member_flags, access_before_id, m_inline, id, type_params, (ty,arity? careful: arg is `typeWithConstraints` tuple 2), range_attrs=rhs_range(1), m_with, get_set, get_set_range_opt, getter_access, setter_access)
   Check exact parser_support.blood signature before calling; it takes `type_with_constraints: (SynType, SynValInfo)` and `accessors` tuple fields separately; adjust as needed locally if signature differs.
mkMatchClauses patternAndGuard patternResult mNextBar nextClauses mLastOuter ->
   mk_match_clauses(pat, m_when, guard, m_arrow, result_expr, m_next_bar, next_clauses, m_last_outer)
mkMatchClausesRecoverMissingResult patternAndGuard debugStr mExpr mNextBar nextClauses mLastOuter ->
   mk_match_clauses_recover_missing_result(pat, m_when, guard, debug_str, m_expr, m_next_bar, next_clauses, m_last_outer)
```
`SynInfo` helpers: `syn_info_unnamed_ret_val()`, `syn_info_empty_syn_arg_info()`, `syn_info_infer_syn_arg_info_from_pat(p)`, `syn_info_empty_syn_val_data()`, `syn_info_unnamed_top_arg()`, `syn_info_self_metadata()`, `syn_info_unit_arg_data()`, `syn_info_infer_syn_arg_info_from_simple_pats(...)`, `syn_info_adjust_args_for_unit_elimination(...)`, `syn_info_adjust_member_args(kind, args)`, `syn_info_infer_syn_return_data(opt)`, `syn_info_infer_lambda_args(ret, expr)`. Member flags constants: `non_virtual_member_flags(k)`, `ctor_member_flags()`, `class_ctor_member_flags()`, `override_member_flags(k)`, `abstract_member_flags(is_instance, k)`, `static_member_flags(k)`, `implement_static_member_flags(k)`, `inferred_typar_decls()`, `no_inferred_typars()`.

PrettyNaming: `CompileOpName` -> `compile_op_name`; `IsValidPrefixOperatorUse` -> `is_valid_prefix_operator_use`; `IsValidPrefixOperatorDefinitionName` -> `is_valid_prefix_operator_definition_name`; `MangledGlobalName` -> `MANGLED_GLOBAL_NAME`; `opNameCons` -> `OP_NAME_CONS`; `IsLogicalOpName` etc map snake case; `String.isLeadingIdentifierCharacterUpperCase` -> `is_leading_identifier_character_upper_case`.

## F# idiom translations

* `x |> f` / `f g` -> `f(x)` / nested calls. `(a,b) ||> f` -> `f(a,b)`. `a |> ignore` -> evaluate a.
* `List.head xs` -> `xs[0u64].clone()` (or `std.Vec.try_remove(0)` if consuming); `List.tail xs` -> Vec slice loop / `std.Vec.slice(xs,1,len)` (requires Clone; returns Vec). For owned Vec use loop over `for i in 1u64..xs.len()`. `List.last xs` -> `xs[xs.len()-1u64].clone()`. `List.rev` -> build reversed Vec loop (or `std.Vec.reverse(mut v)` on owned). `List.map` -> allocate Vec and push. `List.choose` -> loop with match pushing Some. `List.collect` -> nested loops pushing. `List.tryLast` -> `if xs.len()==0 { .None } else { .Some(xs[n-1].clone()) }`. `List.unzip` -> two Vecs loop.
* `not (isNil xs)` -> `xs.len() > 0`.
* `snd $1`/`fst $1` -> destructure tuple first.
* `isNil xs` -> `xs.len()==0`, `isSingleton xs` -> `xs.len()==1`, `isNilOrSingleton xs` -> `xs.len()<=1`.
* `x.Start`, `x.End`, `x.StartRange`, `x.EndRange` on ranges -> `util.Range.start(x)`, `.end(x)`, `.start_range(x)`, `.end_range(x)`. On Ident: `id.id_range`. On AST node: methods e.g. `SynExpr.range(e)`, `SynPat.range(p)`, `SynType.range(t)`, `SynModuleDecl.range(d)`, `SynModuleSigDecl.range(d)`, `SynMemberDefn.range(d)`, `SynMemberSig.range(s)`, `SynBinding...` (look in `ast.blood` for companion functions; sometimes field directly).
* `match x with | A a | A b -> ...` or `| A _ | B _ -> ...` (or-patterns): Blood does not support or-patterns with bindings directly in one arm in general? It supports `| SynExpr.Paren {..} | SynExpr.Const {..} => range` when no bindings (existing code does this). With bindings, duplicate arms or normalize with local helper returning common values. Test small cases in your file with `blood check`.
* `id.ToString()` / `vis.ToString()` -> `SynAccess.to_string(vis)`; `ident.idText` -> `ident.id_text`; `ident.idRange` -> `ident.id_range`; `range.FileName` -> not available in Range (needs FileTable); actions rarely use; for `ELIF` range length computation use `start_line/start_column/end_column`.
* `string n` / `$"..."` -> `"${n}"`.
* For `SynConst` constructors:
  `SynConst.String(text, kind, m)` -> `SynConst.String { text, syn_string_kind: kind, range: m }`
  `SynConst.Bytes(bytes, kind, m)` -> `SynConst.Bytes { bytes, syn_byte_string_kind: kind, range: m }`
  `SynConst.SourceIdentifier(c,v,m)` -> `SynConst.SourceIdentifier { constant: c, value: v, range: m }`
  `SynConst.Measure(c, m, measure, trivia)` -> `SynConst.Measure { constant:c, constant_range:m, syn_measure:measure, trivia }`
  Others are positional enum cases: `SynConst.SByte(i8)`, `SynConst.Byte(u8)`, `Int16(i16)`, `UInt16`, `Int32`, `UInt32`, `Int64`, `UInt64`, `IntPtr(i64)`, `UIntPtr(u64)`, `Single(f32)`, `Double(f64)`, `Char(u16)`, `Decimal(util.Decimal)`, `Bool`, `Unit`, `UInt16s(Vec<u16>)`, `UserNum { value, suffix }`.
* For enums with unnamed positional args (e.g. `SynTypeDefnKind.Delegate(ty, arity)`, `SynTypeDefnLeadingKeyword.Type(range)`, `SynExpr.LetOrUse(record)`, `SynUnionTypeCase.Enum(case)`, `ParsedInput.ImplFile(file)`): in Blood enum variants are declared with named fields? Check `ast.blood`: e.g. `SynTypeDefnKind.Delegate { signature: SynType, signature_info: SynValInfo }`, `SynTypeDefnLeadingKeyword.Type(util.Range)` positional, `SynExpr.LetOrUse(SynLetOrUse)` positional, `ParsedInput.ImplFile(ParsedImplFileInput)` positional. Use exact form from `ast.blood`.
* F# list literals `[]`, `[x]`, `x :: xs`, `[a; b]`, `a @ b` -> build `Vec<T>` via `Vec.new<T>()`, `.push`, `std.Vec.with_capacity`, loops. For ParseValue lists, build `Vec<ParseValue>` and use `pv_any_list`/typed list.
* Record field pun (`{ attrList with Attributes = ... }`) -> reconstruct fields (see `mark_applies_to_getter_setter` in parse_getset.blood for example).
* `as` pattern (e.g., `(SynLongIdent _ as f)`, `SynModuleDecl.Expr(...) as d`): Blood has no pattern aliases. Bind value to a local first (`let f = ...`), test with a match/if, then use the local. This is frequent in actions; e.g., match on a cloned/owned value and capture needed subparts explicitly.
* `try ... with` not needed in action ports (avoid exceptions; use `?`/Option helpers).
* `failwith "huh?"` in reference actions: use `{ assert false }` / `assert false` to trap.
* Reserved words in Blood: `test` needs `r#test`; avoid naming locals reserved (`let`, `in`, etc. mostly okay except `match`? use `m_...` names). If a variable name is a keyword, prefix `v_`.

## Verification / debugging tips

* Check only your file: `blood --db ./blood_db check --all-errors syntax/parser_actions_gNN.blood`.
  If Blood complains about another file, mention it to the coordinator; do not fix shared files.
* If compile hangs on a giant match, split helper logic out of the match arm, avoid deep recursive local code, and make sure you don't define recursive functions over huge enums (recursive AST helper in a group file is okay if on cloned/read data; prefer loops).
* Error diagnostics like `view_escapes`, `use_after_move`, `linear_not_consumed`, `unsupported_type`, `dot_call`:
  * `view_escapes`: you moved a field out of a borrowed view; add `.clone()` at the point where view is kept, or ensure the outer match was `match move` and has only simple binders (no nested patterns) and the variable is an owned `move` parameter/local (not a read function parameter).
  * `use_after_move`: use `.clone()` before first move or reorder to compute derived ranges first.
  * `linear_not_consumed`: a moved-owned value must be consumed on every path; avoid binding fields you don't use (`..`), or place them in the result in all arms. Do not use `let _ = ownedValue` to discard; consume by pushing/returning; if truly unused, assert false path or match wildcard.
  * `.Some`/`.None` "has no expected type": annotate the local or use `Option.Some`/`Option.None` with a type annotation.
  * `type_argument`: a generic call lacks type info; annotate a local or pass an explicit type argument (e.g. `Vec.new<SynExpr>()`).
  * `unhandled_failure`: add `?` and `fails` (your group fn already has it) or handle `std.NotFound`.
* Keep action behavior faithful: exact AST shape/fields, exact ranges and trivia, and exact diagnostics order/ranges/messages. Do not simplify away errors/recovery.
* When done, report which production range your file handles and any gaps/helper issues.
