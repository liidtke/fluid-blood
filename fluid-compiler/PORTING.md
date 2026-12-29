# Porting ledger

One row per reference source file in `../fsharp/src/Compiler` (pinned reference `7e0f39dd9e`). 
`Blood file` is the planned port target; `.fsi` rows share the implementation `.blood` file because Blood has no separate signature files. 
Status is updated as files are ported. Generated parser/lexer outputs are tracked under their source file rows.

Spike support files not corresponding to a single reference file:

- `typed/core.blood`: ids, ranges, flags, `CompileError`/`Stop`
- `typed/arena.blood`: `FileArena`, `FrozenFile`, `ImportTable`
- `check/inference_store.blood`: mutable per-task inference store, undo trail, freeze
- `check/stack_probe.blood`: deep-type recursion benchmark
- `syntax/ M2 support files`: `pretty_naming.blood`, `source_text.blood`, `xml_doc.blood`, `lexer*.blood`, `lex_filter.blood`, `ast*.blood`, `parser*.blood`
- `il/ M3 files`: `il_types.blood`, `il_binary.blood`, `il_reader.blood`, `il_dump.blood`, `il_attr_decode.blood`; tools `tools/ildump` (`ildump` CLI + ref-pack differential script) and oracle `il` command
- `util/core M1 files`: `literals.blood` (integer/float/decimal/BigInt semantics), `utf16.blood` (literal UTF-16/columns), `range.blood` (positions/ranges/file table), `diag.blood` (diagnostic model/formatting), `options.blood` + `options_defs.blood` + `options_io.blood` (fsc option parsing and response files), `fscomp.blood` (generated from FSComp.txt), `tools/litgen/litgen.fsx` (.NET vector oracle)
- `typed/ M4 files`: `tt_model.blood` (serialized typed-tree graph model), `tt_state.blood` (pickle reader/writer tables/state), `tt_wire.blood` (compressed integers, strings, AbstractIL codecs and pickled IL instructions), `tt_pickle.blood` (full signature/optimization pickler and unpickler), `tc_globals.blood` (pickle-required globals slice), `fsharp_core_data.blood` (deflate resources and FSharp.Core resource round-trip); `il/il_resource_patch.blood` (PE CLI resource replacement for the M4 gate); tools `tools/typedroundtrip` (`typedroundtrip` CLI + oracle verification script)
- `syntax/ M5 graph files`: `graph_trie.blood` (GraphChecking Types/TrieMapping/DependencyResolution core); tests `graph_trie_tests.blood`
- `check/ M5 files`: `check_basics.blood` (PrelimVal1/pattern env/typar env/CtorInfo/TcEnv data), `graph_schedule.blood` (dependency graph + deterministic scheduler), `tc_syn_type.blood` (SynType annotation conversion), `tc_const.blood` (constant term checking/rational measures/IL field-init conversion), `tc_pat_lite.blood` (pattern binding/type checking foundation), `tc_expr_lite.blood` (minimal expression checking over typed model), `find_unsolved.blood` (unsolved flexible typar traversal), `record_syntax.blood` (copy-and-update bindings/nested update merge); tests `check_basics_tests.blood`, `graph_schedule_tests.blood`, `tc_syn_type_tests.blood`, `tc_const_tests.blood`, `tc_pat_lite_tests.blood`, `tc_expr_lite_tests.blood`, `find_unsolved_tests.blood`, `record_syntax_tests.blood`
- `typed/ M5 files`: `import_core.blood` (IL assembly → typed-tree entity/namespace/generic-parameter/type import, forwarders, `improveType` aliases, nullness-aware type import), `import_attrs.blood` (well-known/nullable attribute helpers), `remap.blood` (type remapping, forall binder copying, constraint/trait/slot-sig remapping, instantiation entry points), `type_ops.blood` (typar/unit stripping, type-abbreviation/measureable/byref reduction, measure exponents, instantiation, type equivalence, type constructors/destructors), `type_ops_extra.blood` (extra constructors, compiled tuple types, erasure, decomposition/predicates, array/tuple/quoted/seq/event helpers), `type_hierarchy.blood` (base-type/immediate-interface lookup over IL/F# metadata), `type_hierarchy_walk.blood` (hierarchy folds/search/import wrappers), `type_freevars.blood` (type/slot/entity free-variable collection and left-to-right ordering), `expr_freevars.blood` (expression/decision-tree free variables), `attr_matching.blood` (IL/F# attribute matching, argument extraction, well-known entity/val/assembly flags), `nullness_analysis.blood` (nullness/default-value/type-test predicates), `entity_props.blood` (entity/typar flag properties), `type_relations.blood` (definite/feasible subsumption and equivalence), `tc_globals_intrinsics.blood` (well-known type/ref snapshot), `param_attribs.blood` (parameter optional/caller/reflected analysis), `fs_member_info.blood` (record-field/union-case info), `name_env.blood` (name-resolution environment), `name_lookup.blood` (arity-aware type/value/member name lookup), `member_lookup_all.blood` (combined IL/F# member lookup), `il_member_lookup.blood` (IL member lookup), `infos_method.blood` (ILTypeInfo/ILMethInfo and metadata parameter/return import), `infos_member.blood` (ILPropInfo/ILEventInfo/PropInfo/EventInfo and method-ref resolution), `infos_field.blood` (ILFieldInfo), `infos_meth.blood` (MethInfo wrappers, signatures/equivalence, prop/event helpers), `attribute_checking.blood` (obsolete/experimental/compiler-message/unseen attribute analysis), `type_helpers.blood` (option/list/ref/lazy/printf-format/nullable/choice helpers), `xml_doc_sigs.blood` (XML doc signature path/type/value/entity encoding), `typar_fixup.blood` (typar renaming/constraint fixup), `typar_solution.blood` (constraint-based typar solution selection); tests `typed/import_tests.blood`, `typed/import_attrs_tests.blood`, `typed/remap_tests.blood`, `typed/type_ops_tests.blood`, `typed/type_ops_extra_tests.blood`, `typed/type_hierarchy_tests.blood`, `typed/type_hierarchy_walk_tests.blood`, `typed/type_freevars_tests.blood`, `typed/expr_freevars_tests.blood`, `typed/attr_matching_tests.blood`, `typed/nullness_analysis_tests.blood`, `typed/entity_props_tests.blood`, `typed/type_relations_tests.blood`, `typed/tc_globals_intrinsics_tests.blood`, `typed/param_attribs_tests.blood`, `typed/fs_member_info_tests.blood`, `typed/name_env_tests.blood`, `typed/name_lookup_tests.blood`, `typed/member_lookup_all_tests.blood`, `typed/il_member_lookup_tests.blood`, `typed/infos_method_tests.blood`, `typed/infos_member_tests.blood`, `typed/infos_field_tests.blood`, `typed/infos_meth_tests.blood`, `typed/attribute_checking_tests.blood`, `typed/infos_meth_tests.blood`, `typed/type_helpers_tests.blood`, `typed/typar_fixup_tests.blood`, `typed/xml_doc_sigs_tests.blood`, `typed/typar_solution_tests.blood`
- `project/ M8 files` (new, no reference port): `xml.blood` (position-preserving XML reader), `model.blood` (locations/errors/properties/items), `expand.blood` (MSBuild property/item/metadata expansion), `conditions.blood` (condition parser/evaluator), `glob.blood` (MSBuild item globs), `eval.blood` (two-pass `.fsproj` MSBuild-subset evaluation + net10.0 SDK defaults + unsupported-element refusal + `Directory.Packages.props`), `solution.blood` (`.sln`/`.slnx` loading and solution project evaluation), `scheduler.blood` (whole-solution DAG/plan), `layout.blood` (`bin/`/`obj/` layout), `outputs.blood` (AssemblyInfo/TargetFrameworkAttribute/runtimeconfig/apphost generation), `config_files.blood` (`global.json`/`NuGet.config` loading), `session.blood` (`prepare_build` session/evaluation/cycle checks/materialization), `deps.blood` (deps.json generation + PE version extraction); `driver/` (`fsb` CLI args/prepare path); tests `project/*_tests.blood` (54), `driver/args_tests.blood` (2), fixtures `project/fixtures/multiproj/` + `project/fixtures/cpm/`, `project/verify_oracle.py` (evaluation + generated artifacts vs dotnet), tool `tools/projdump` (`projdump` CLI)
- `typed/typed_tree_tests.blood`, `check/constraint_solver_tests.blood`: M0.5 tests

Total reference source files tracked: 426. Status counts:
- later (outside v1 fsc path): 75
- not started: 332
- not started (generated by tools/srgen): 1
- not started (generated by tools/yaccgen): 4
- partial (M4): 4
- ported (M4): 2
- partial (M5): 42
- spike (M0.5): public slice: 1
- spike (M0.5): unify/subsumption/undo/recovery slice: 1

| Reference file | Blood file | Status | Tests |
|---|---|---|---|
| `Utilities/NullHelpers.fs` | `util/null_helpers.blood` | not started | — |
| `Utilities/sformat.fsi` | `util/sformat.blood` | not started | — |
| `Utilities/sformat.fs` | `util/sformat.blood` | not started | — |
| `Utilities/sr.fsi` | `util/fscomp.blood (tools/srgen)` | replaced (M1): FSComp generator + generated message functions | util/fscomp_tests.blood, tools/srgen/srgen_tests.blood |
| `Utilities/sr.fs` | `util/fscomp.blood (tools/srgen)` | replaced (M1): FSComp generator + generated message functions | util/fscomp_tests.blood, tools/srgen/srgen_tests.blood |
| `Facilities/RichText.fsi` | `util/rich_text.blood` | not started | — |
| `Facilities/RichText.fs` | `util/rich_text.blood` | not started | — |
| `Utilities/Activity.fsi` | `util/activity.blood` | not started | — |
| `Utilities/Activity.fs` | `util/activity.blood` | not started | — |
| `Utilities/Caches.fsi` | `util/caches.blood` | not started | — |
| `Utilities/Caches.fs` | `util/caches.blood` | not started | — |
| `Utilities/Strings.fsi` | `util/strings.blood` | not started | — |
| `Utilities/Strings.fs` | `util/strings.blood` | not started | — |
| `Utilities/illib.fsi` | `util/illib.blood` | not started | — |
| `Utilities/illib.fs` | `util/illib.blood` | not started | — |
| `Utilities/ResizeArray.fsi` | `util/resize_array.blood` | not started | — |
| `Utilities/ResizeArray.fs` | `util/resize_array.blood` | not started | — |
| `Utilities/HashMultiMap.fsi` | `util/hash_multi_map.blood` | not started | — |
| `Utilities/HashMultiMap.fs` | `util/hash_multi_map.blood` | not started | — |
| `Utilities/EditDistance.fsi` | `util/edit_distance.blood` | not started | — |
| `Utilities/EditDistance.fs` | `util/edit_distance.blood` | not started | — |
| `Utilities/TaggedCollections.fsi` | `util/tagged_collections.blood` | not started | — |
| `Utilities/TaggedCollections.fs` | `util/tagged_collections.blood` | not started | — |
| `Utilities/Cancellable.fsi` | `util/cancellable.blood` | not started | — |
| `Utilities/Cancellable.fs` | `util/cancellable.blood` | not started | — |
| `Utilities/FileSystem.fsi` | `util/file_system.blood` | not started | — |
| `Utilities/FileSystem.fs` | `util/file_system.blood` | not started | — |
| `Utilities/ildiag.fsi` | `util/ildiag.blood` | not started | — |
| `Utilities/ildiag.fs` | `util/ildiag.blood` | not started | — |
| `Utilities/zmap.fsi` | `util/zmap.blood` | not started | — |
| `Utilities/zmap.fs` | `util/zmap.blood` | not started | — |
| `Utilities/zset.fsi` | `util/zset.blood` | not started | — |
| `Utilities/zset.fs` | `util/zset.blood` | not started | — |
| `Utilities/XmlAdapters.fsi` | `util/xml_adapters.blood` | not started | — |
| `Utilities/XmlAdapters.fs` | `util/xml_adapters.blood` | not started | — |
| `Utilities/InternalCollections.fsi` | `util/internal_collections.blood` | not started | — |
| `Utilities/InternalCollections.fs` | `util/internal_collections.blood` | not started | — |
| `Utilities/QueueList.fsi` | `util/queue_list.blood` | not started | — |
| `Utilities/QueueList.fs` | `util/queue_list.blood` | not started | — |
| `Utilities/lib.fsi` | `util/lib.blood` | not started | — |
| `Utilities/lib.fs` | `util/lib.blood` | not started | — |
| `Utilities/DependencyGraph.fs` | `util/dependency_graph.blood` | not started | — |
| `Utilities/LruCache.fsi` | `util/lru_cache.blood` | not started | — |
| `Utilities/LruCache.fs` | `util/lru_cache.blood` | not started | — |
| `Utilities/ImmutableArray.fsi` | `util/immutable_array.blood` | not started | — |
| `Utilities/ImmutableArray.fs` | `util/immutable_array.blood` | not started | — |
| `Utilities/rational.fsi` | `util/rational.blood` | not started | — |
| `Utilities/rational.fs` | `util/rational.blood` | not started | — |
| `Utilities/PathMap.fsi` | `util/path_map.blood` | not started | — |
| `Utilities/PathMap.fs` | `util/path_map.blood` | not started | — |
| `Utilities/RidHelpers.fs` | `util/rid_helpers.blood` | not started | — |
| `Utilities/range.fsi` | `util/range.blood` | ported (M1) | util/range_tests.blood |
| `Utilities/range.fs` | `util/range.blood` | ported (M1) | util/range_tests.blood |
| `Facilities/LanguageFeatures.fsi` | `util/language_features.blood` | not started | — |
| `Facilities/LanguageFeatures.fs` | `util/language_features.blood` | not started | — |
| `Facilities/DiagnosticOptions.fsi` | `util/diag.blood` | partial (M1): options/filtering types | util/diag_tests.blood |
| `Facilities/DiagnosticOptions.fs` | `util/diag.blood` | partial (M1): options/filtering types | util/diag_tests.blood |
| `Facilities/TextLayoutRender.fsi` | `util/text_layout_render.blood` | not started | — |
| `Facilities/TextLayoutRender.fs` | `util/text_layout_render.blood` | not started | — |
| `Facilities/DiagnosticsLogger.fsi` | `util/diag.blood` | partial (M1): diagnostic model/logger slice; service pending | util/diag_tests.blood |
| `Facilities/DiagnosticsLogger.fs` | `util/diag.blood` | partial (M1): diagnostic model/logger slice; service pending | util/diag_tests.blood |
| `Facilities/DiagnosticResolutionHints.fsi` | `util/diagnostic_resolution_hints.blood` | not started | — |
| `Facilities/DiagnosticResolutionHints.fs` | `util/diagnostic_resolution_hints.blood` | not started | — |
| `Facilities/Hashing.fsi` | `util/hashing.blood` | not started | — |
| `Facilities/Hashing.fs` | `util/hashing.blood` | not started | — |
| `Facilities/prim-lexing.fsi` | `syntax/source_text.blood + syntax/token.blood` | partial (M2): SourceText/positions slice | syntax/source_text_tests.blood |
| `Facilities/prim-lexing.fs` | `syntax/source_text.blood + syntax/token.blood` | partial (M2): SourceText/positions slice | syntax/source_text_tests.blood |
| `Facilities/prim-parsing.fsi` | `util/prim_parsing.blood` | not started | — |
| `Facilities/prim-parsing.fs` | `util/prim_parsing.blood` | not started | — |
| `Facilities/ReferenceResolver.fsi` | `util/reference_resolver.blood` | not started | — |
| `Facilities/ReferenceResolver.fs` | `util/reference_resolver.blood` | not started | — |
| `Facilities/SimulatedMSBuildReferenceResolver.fsi` | `util/simulated_ms_build_reference_resolver.blood` | not started | — |
| `Facilities/SimulatedMSBuildReferenceResolver.fs` | `util/simulated_ms_build_reference_resolver.blood` | not started | — |
| `Facilities/CompilerLocation.fsi` | `util/compiler_location.blood` | not started | — |
| `Facilities/CompilerLocation.fs` | `util/compiler_location.blood` | not started | — |
| `Facilities/BuildGraph.fsi` | `util/build_graph.blood` | not started | — |
| `Facilities/BuildGraph.fs` | `util/build_graph.blood` | not started | — |
| `Facilities/AsyncMemoize.fsi` | `util/async_memoize.blood` | not started | — |
| `Facilities/AsyncMemoize.fs` | `util/async_memoize.blood` | not started | — |
| `Utilities/ReadOnlySpan.fsi` | `util/read_only_span.blood` | not started | — |
| `Utilities/ReadOnlySpan.fs` | `util/read_only_span.blood` | not started | — |
| `AbstractIL/il.fsi` | `il/il_types.blood` + `il/il_binary.blood` + `il/il_reader.blood` + `il/il_dump.blood` | partial (M3): IL metadata model (types/members/attrs/signatures/resources), ECMA-335 metadata-only reader, JSON dumper; IL code/writer surfaces deferred | il/il_reader_tests.blood |
| `AbstractIL/il.fs` | `il/il_types.blood` + `il/il_binary.blood` + `il/il_reader.blood` + `il/il_attr_decode.blood` | partial (M3/M5): metadata-facing IL types and type-kind helpers; custom-attribute blob decoder (`decodeILAttribData`, `ILTypeSigParser`, assembly display names); codegen/morph/write helpers deferred | il/il_reader_tests.blood, il/il_attr_decode_tests.blood |
| `AbstractIL/ilx.fsi` | `il/ilx.blood` | not started | — |
| `AbstractIL/ilx.fs` | `il/ilx.blood` | not started | — |
| `AbstractIL/ilascii.fsi` | `il/ilascii.blood` | not started | — |
| `AbstractIL/ilascii.fs` | `il/ilascii.blood` | not started | — |
| `AbstractIL/ilprint.fsi` | `il/ilprint.blood` | not started | — |
| `AbstractIL/ilprint.fs` | `il/ilprint.blood` | not started | — |
| `AbstractIL/ilmorph.fsi` | `il/ilmorph.blood` | not started | — |
| `AbstractIL/ilmorph.fs` | `il/ilmorph.blood` | not started | — |
| `AbstractIL/ilsign.fsi` | `il/ilsign.blood` | not started | — |
| `AbstractIL/ilsign.fs` | `il/ilsign.blood` | not started | — |
| `AbstractIL/ilnativeres.fsi` | `il/ilnativeres.blood` | not started | — |
| `AbstractIL/ilnativeres.fs` | `il/ilnativeres.blood` | not started | — |
| `AbstractIL/ilsupp.fsi` | `il/ilsupp.blood` | not started | — |
| `AbstractIL/ilsupp.fs` | `il/ilsupp.blood` | not started | — |
| `AbstractIL/ilbinary.fsi` | `il/il_binary.blood` | ported (M3): table/tag/signature/native-type constants and metadata table schema | il/il_reader_tests.blood |
| `AbstractIL/ilbinary.fs` | `il/il_binary.blood` | partial (M3): metadata constants/table schema (instruction opcode tables deferred) | il/il_reader_tests.blood |
| `AbstractIL/ilread.fsi` | `il/il_reader.blood` | partial (M3): metadata-only reader (`read_il_module_from_bytes`); method body IL/PDB reading deferred | il/il_reader_tests.blood, tools/ildump |
| `AbstractIL/ilread.fs` | `il/il_reader.blood` | partial (M3): PE/metadata streams/tables/heaps, signatures, custom attributes, constants, marshal, resources, exported types (167/167 ref pack + FSharp.Core dumps match); method body IL/PDB deferred | il/il_reader_tests.blood, tools/ildump |
| `AbstractIL/ilwritepdb.fsi` | `il/ilwritepdb.blood` | not started | — |
| `AbstractIL/ilwritepdb.fs` | `il/ilwritepdb.blood` | not started | — |
| `AbstractIL/EncMethodDebugInformation.fsi` | `il/enc_method_debug_information.blood` | not started | — |
| `AbstractIL/EncMethodDebugInformation.fs` | `il/enc_method_debug_information.blood` | not started | — |
| `AbstractIL/ilwrite.fsi` | `il/ilwrite.blood` | not started | — |
| `AbstractIL/ilwrite.fs` | `il/ilwrite.blood` | not started | — |
| `AbstractIL/ILDeltaHandles.fs` | `il/il_delta_handles.blood` | not started | — |
| `AbstractIL/ILMetadataHeaps.fs` | `il/il_metadata_heaps.blood` | not started | — |
| `AbstractIL/IlxDeltaStreams.fs` | `il/ilx_delta_streams.blood` | not started | — |
| `AbstractIL/DeltaMetadataEncoding.fs` | `il/delta_metadata_encoding.blood` | not started | — |
| `AbstractIL/DeltaMetadataTypes.fs` | `il/delta_metadata_types.blood` | not started | — |
| `AbstractIL/DeltaMetadataTables.fs` | `il/delta_metadata_tables.blood` | not started | — |
| `AbstractIL/DeltaTableLayout.fs` | `il/delta_table_layout.blood` | not started | — |
| `AbstractIL/DeltaIndexSizing.fs` | `il/delta_index_sizing.blood` | not started | — |
| `AbstractIL/DeltaMetadataSerializer.fs` | `il/delta_metadata_serializer.blood` | not started | — |
| `AbstractIL/FSharpDeltaMetadataWriter.fs` | `il/f_sharp_delta_metadata_writer.blood` | not started | — |
| `AbstractIL/ilreflect.fsi` | `il/ilreflect.blood` | not started | — |
| `AbstractIL/ilreflect.fs` | `il/ilreflect.blood` | not started | — |
| `SyntaxTree/PrettyNaming.fsi` | `syntax/pretty_naming.blood` | partial (M2): operator/identifier/active-pattern name utilities; Unicode categories approximated | syntax/pretty_naming_tests.blood |
| `SyntaxTree/PrettyNaming.fs` | `syntax/pretty_naming.blood` | partial (M2): operator/identifier/active-pattern name utilities; Unicode categories approximated | syntax/pretty_naming_tests.blood |
| `SyntaxTree/UnicodeLexing.fsi` | `syntax/unicode_lexing.blood` | not started | — |
| `SyntaxTree/UnicodeLexing.fs` | `syntax/unicode_lexing.blood` | not started | — |
| `SyntaxTree/XmlDocIncludeExpander.fsi` | `syntax/xml_doc_include_expander.blood` | not started | — |
| `SyntaxTree/XmlDocIncludeExpander.fs` | `syntax/xml_doc_include_expander.blood` | not started | — |
| `SyntaxTree/XmlDoc.fsi` | `syntax/xml_doc.blood` | partial (M2): XmlDoc/PreXmlDoc/collector; XML validation/include expansion deferred | syntax/xml_doc_tests.blood |
| `SyntaxTree/XmlDoc.fs` | `syntax/xml_doc.blood` | partial (M2): XmlDoc/PreXmlDoc/collector; XML validation/include expansion deferred | syntax/xml_doc_tests.blood |
| `SyntaxTree/SyntaxTrivia.fsi` | `syntax/ast_trivia.blood` | ported (M2): syntax trivia records/unions | syntax/ast_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/SyntaxTrivia.fs` | `syntax/ast_trivia.blood` | ported (M2): syntax trivia records/unions | syntax/ast_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/SyntaxTree.fsi` | `syntax/ast.blood` | ported (M2): full untyped AST + AST range helpers | syntax/ast_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/SyntaxTree.fs` | `syntax/ast.blood` | ported (M2): full untyped AST + AST range helpers; `AstRef` cells leak (arena cleanup deferred) | syntax/ast_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/SyntaxTreeOps.fsi` | `syntax/syntax_tree_ops.blood` + `syntax/parser_support.blood` + `syntax/parser_fns.blood` | ported (M2): AST constructors, ranges, parser helpers/continuations | syntax/syntax_tree_ops_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/SyntaxTreeOps.fs` | `syntax/syntax_tree_ops.blood` + `syntax/parser_support.blood` + `syntax/parser_fns.blood` | ported (M2): AST constructors, ranges, parser helpers/continuations | syntax/syntax_tree_ops_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/WarnScopes.fsi` | `syntax/warn_scopes.blood` | partial (M2): directive parsing, store/trivia wiring; diagnostic filtering by scope pending | syntax/warn_scopes_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/WarnScopes.fs` | `syntax/warn_scopes.blood` | partial (M2): directive parsing, store/trivia wiring; diagnostic filtering by scope pending | syntax/warn_scopes_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/LexerStore.fsi` | `syntax/lexer_store.blood` | ported (M2): per-file stores, ifdef expressions, trivia/diagnostics wiring | syntax/lexer_store_tests.blood, syntax/lexer_tests.blood |
| `SyntaxTree/LexerStore.fs` | `syntax/lexer_store.blood` | ported (M2): per-file stores, ifdef expressions, trivia/diagnostics wiring | syntax/lexer_store_tests.blood, syntax/lexer_tests.blood |
| `SyntaxTree/ParseHelpers.fsi` | `syntax/parse_helpers.blood` + `syntax/parser_context.blood` + `syntax/parser_fns.blood` | ported (M2): parse ranges/error helpers, AST constructors, defunctionalized continuations | syntax/parse_helpers_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/ParseHelpers.fs` | `syntax/parse_helpers.blood` + `syntax/parser_context.blood` + `syntax/parser_fns.blood` | ported (M2): parse ranges/error helpers, AST constructors, defunctionalized continuations | syntax/parse_helpers_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/LexHelpers.fsi` | `syntax/lex_helpers.blood` | partial (M2): lexer helper predicates/char classes | syntax/lexer_tests.blood |
| `SyntaxTree/LexHelpers.fs` | `syntax/lex_helpers.blood` | partial (M2): lexer helper predicates/char classes | syntax/lexer_tests.blood |
| `TypedTree/GeneratedNames.fs` | `typed/generated_names.blood` | not started | — |
| `TypedTree/CompilerGeneratedNameMapState.fs` | `typed/compiler_generated_name_map_state.blood` | not started | — |
| `SyntaxTree/LexFilter.fsi` | `syntax/lex_filter.blood` | ported (M2): offside/block transform + coming-soon tokens + token-group diagnostics | syntax/lex_filter_tests.blood, syntax/parser_tests.blood |
| `SyntaxTree/LexFilter.fs` | `syntax/lex_filter.blood` | ported (M2): offside/block transform + coming-soon tokens + token-group diagnostics | syntax/lex_filter_tests.blood, syntax/parser_tests.blood |
| `TypedTree/tainted.fsi` | `typed/tainted.blood` | not started | — |
| `TypedTree/tainted.fs` | `typed/tainted.blood` | not started | — |
| `TypedTree/TypeProviders.fsi` | `typed/type_providers.blood` | not started | — |
| `TypedTree/TypeProviders.fs` | `typed/type_providers.blood` | not started | — |
| `TypedTree/QuotationPickler.fsi` | `typed/quotation_pickler.blood` | not started | — |
| `TypedTree/QuotationPickler.fs` | `typed/quotation_pickler.blood` | not started | — |
| `TypedTree/SynthesizedTypeMaps.fs` | `typed/synthesized_type_maps.blood` | not started | — |
| `TypedTree/CompilerGlobalState.fsi` | `typed/compiler_global_state.blood` | not started | — |
| `TypedTree/CompilerGlobalState.fs` | `typed/compiler_global_state.blood` | not started | — |
| `TypedTree/WellKnownAttribs.fsi` | `typed/well_known_attribs.blood` | not started | — |
| `TypedTree/WellKnownAttribs.fs` | `typed/well_known_attribs.blood` | not started | — |
| `TypedTree/TypedTree.fsi` | `typed/tt_model.blood` + `typed/typed_tree.blood` | partial (M4): all serialized TypedTree fields modelled for pickling; earlier M0.5 arena slice retained; full checker-facing TypedTree surface in M5 | typed/fsharp_core_tests.blood, typed/typed_tree_tests.blood |
| `TypedTree/TypedTree.fs` | `typed/tt_model.blood` + `typed/typed_tree.blood` | partial (M4): all serialized TypedTree fields modelled for pickling; earlier M0.5 arena slice retained; full checker-facing TypedTree surface in M5 | typed/fsharp_core_tests.blood, typed/typed_tree_tests.blood |
| `TypedTree/TypedTreeBasics.fsi` | `typed/type_ops.blood` + `typed/entity_props.blood` | partial (M5): nullness combine/add, typar/unit stripping, type constructors/destructors, entity/type reference equality, entity/typar flag and kind properties; remaining flag/tycon/typar helpers with checker slice | typed/type_ops_tests.blood, typed/entity_props_tests.blood |
| `TypedTree/TypedTreeBasics.fs` | `typed/type_ops.blood` + `typed/entity_props.blood` | partial (M5): nullness combine/add, typar/unit stripping, type constructors/destructors, entity/type reference equality, entity/typar flag and kind properties; remaining flag/tycon/typar helpers with checker slice | typed/type_ops_tests.blood, typed/entity_props_tests.blood |
| `TypedTree/TcGlobals.fsi` | `typed/tc_globals.blood` + `typed/tc_globals_intrinsics.blood` | partial (M4/M5): pickle-required globals slice (compilingFSharpCore, nullness feature, primary assembly/viewed scope, FSharp.Core name); tracked well-known type/ref snapshot (110 refs, path resolution, non-generic type constructors); remaining globals/values/SRTP tables pending | typed/fsharp_core_tests.blood, typed/tc_globals_intrinsics_tests.blood |
| `TypedTree/TcGlobals.fs` | `typed/tc_globals.blood` + `typed/tc_globals_intrinsics.blood` | partial (M4/M5): pickle-required globals slice (compilingFSharpCore, nullness feature, primary assembly/viewed scope, FSharp.Core name); tracked well-known type/ref snapshot (110 refs, path resolution, non-generic type constructors); remaining globals/values/SRTP tables pending | typed/fsharp_core_tests.blood, typed/tc_globals_intrinsics_tests.blood |
| `TypedTree/TypedTreeOps.Remap.fsi` | `typed/type_ops.blood` + `typed/remap.blood` | partial (M5): stripTyEqns (abbreviations, byref, measureable repr), instantiateType (alpha-safe substitution), measure exponents/equivalence, type equivalence env, Remap/remapType/remapTypeFull, instType/instTrait/instTyparConstraints, remapSlotSig, erasure (`stripTyEqnsAndErase`/`wrtErasure`), decomposition/predicates, compiled tuple and quoted/seq/event/array helpers; type-display/remaining remap slices pending | typed/type_ops_tests.blood, typed/type_ops_extra_tests.blood, typed/remap_tests.blood |
| `TypedTree/TypedTreeOps.Remap.fs` | `typed/type_ops.blood` + `typed/remap.blood` | partial (M5): stripTyEqns (abbreviations, byref, measureable repr), instantiateType (alpha-safe substitution), measure exponents/equivalence, type equivalence env, Remap/remapType/remapTypeFull, instType/instTrait/instTyparConstraints, remapSlotSig, erasure (`stripTyEqnsAndErase`/`wrtErasure`), decomposition/predicates, compiled tuple and quoted/seq/event/array helpers; type-display/remaining remap slices pending | typed/type_ops_tests.blood, typed/type_ops_extra_tests.blood, typed/remap_tests.blood |
| `TypedTree/TypedTreeOps.ExprConstruction.fsi` | `typed/type_helpers.blood` | partial (M5): common option/value-option/list/ref-cell/lazy/printf-format/nullable/choice constructors, predicates and destructors; full expression construction/array/byref/list helpers pending | typed/type_helpers_tests.blood |
| `TypedTree/TypedTreeOps.ExprConstruction.fs` | `typed/type_helpers.blood` | partial (M5): common option/value-option/list/ref-cell/lazy/printf-format/nullable/choice constructors, predicates and destructors; full expression construction/array/byref/list helpers pending | typed/type_helpers_tests.blood |
| `TypedTree/TypedTreeOps.FreeVars.fsi` | `typed/type_freevars.blood` + `typed/expr_freevars.blood` | partial (M5): type-level `FreeTyvars`, type/measure/constraint/trait/slot/entity/module traversal, left-to-right typar ordering, closure/dependency helpers; expression/decision-tree/object-expression free variables with options/binders; display helpers pending | typed/type_freevars_tests.blood, typed/expr_freevars_tests.blood |
| `TypedTree/TypedTreeOps.FreeVars.fs` | `typed/type_freevars.blood` + `typed/expr_freevars.blood` | partial (M5): type-level `FreeTyvars`, type/measure/constraint/trait/slot/entity/module traversal, left-to-right typar ordering, closure/dependency helpers; expression/decision-tree/object-expression free variables with options/binders; display helpers pending | typed/type_freevars_tests.blood, typed/expr_freevars_tests.blood |
| `TypedTree/TypedTreeOps.Attributes.fsi` | `typed/import_attrs.blood` + `typed/attr_matching.blood` | partial (M5): `classifyILAttrib` full flag set + `tryFindILAttribByFlag`, nullable helpers, IL/F# attribute matching and argument extraction, well-known entity/val/assembly flag classification, entity/val bool attribute queries/filtering; higher-level attribute binding/checking pending | typed/import_attrs_tests.blood, typed/attr_matching_tests.blood |
| `TypedTree/TypedTreeOps.Attributes.fs` | `typed/import_attrs.blood` + `typed/attr_matching.blood` | partial (M5): `classifyILAttrib` full flag set + `tryFindILAttribByFlag`, nullable helpers, IL/F# attribute matching and argument extraction, well-known entity/val/assembly flag classification, entity/val bool attribute queries/filtering; higher-level attribute binding/checking pending | typed/import_attrs_tests.blood, typed/attr_matching_tests.blood |
| `TypedTree/TypedTreeOps.Remapping.fsi` | `typed/typed_tree_ops_remapping.blood` | not started | — |
| `TypedTree/TypedTreeOps.Remapping.fs` | `typed/typed_tree_ops_remapping.blood` | not started | — |
| `TypedTree/TypedTreeOps.ExprOps.fsi` | `typed/typed_tree_ops_expr_ops.blood` | not started | — |
| `TypedTree/TypedTreeOps.ExprOps.fs` | `typed/typed_tree_ops_expr_ops.blood` | not started | — |
| `TypedTree/TypedTreeOps.Transforms.fsi` | `typed/nullness_analysis.blood` + `typed/xml_doc_sigs.blood` | partial (M5): NullnessAnalysis predicates (null never/extra/true/not-liked, allow-null attributes/new nullness, default values), TypeTests/pattern helpers, XmlDocSignatures (type/entity/case/field/property/value encodings); remaining transforms (rewriting, constant eval, loop optimizations) pending | typed/nullness_analysis_tests.blood, typed/xml_doc_sigs_tests.blood |
| `TypedTree/TypedTreeOps.Transforms.fs` | `typed/nullness_analysis.blood` + `typed/xml_doc_sigs.blood` | partial (M5): NullnessAnalysis predicates (null never/extra/true/not-liked, allow-null attributes/new nullness, default values), TypeTests/pattern helpers, XmlDocSignatures (type/entity/case/field/property/value encodings); remaining transforms (rewriting, constant eval, loop optimizations) pending | typed/nullness_analysis_tests.blood, typed/xml_doc_sigs_tests.blood |
| `TypedTree/TypedTreeDiff.fs` | `typed/typed_tree_diff.blood` | not started | — |
| `TypedTree/RuntimeAsync.fsi` | `typed/runtime_async.blood` | not started | — |
| `TypedTree/RuntimeAsync.fs` | `typed/runtime_async.blood` | not started | — |
| `TypedTree/TypedTreePickle.fsi` | `typed/tt_model.blood` + `typed/tt_state.blood` + `typed/tt_wire.blood` + `typed/tt_pickle.blood` | ported (M4): full reference pickle format reader/writer for signature/CCU info and optimization data (phase-2 tables, B stream, IL/type/member/attribute/expression/decision-tree codecs) | typed/fsharp_core_tests.blood, tools/typedroundtrip |
| `TypedTree/TypedTreePickle.fs` | `typed/tt_model.blood` + `typed/tt_state.blood` + `typed/tt_wire.blood` + `typed/tt_pickle.blood` | ported (M4): full reference pickle format reader/writer for signature/CCU info and optimization data (phase-2 tables, B stream, IL/type/member/attribute/expression/decision-tree codecs) | typed/fsharp_core_tests.blood, tools/typedroundtrip |
| `TypedTree/UpdatePrettyTyparNames.fsi` | `typed/update_pretty_typar_names.blood` | not started | — |
| `TypedTree/UpdatePrettyTyparNames.fs` | `typed/update_pretty_typar_names.blood` | not started | — |
| `Utilities/TypeHashing.fs` | `util/type_hashing.blood` | not started | — |
| `Checking/import.fsi` | `typed/import_core.blood` + `typed/import_attrs.blood` | partial (M5): IL type refs/type/signature conversion to `TType`, generic parameters, improveType aliases, `CanImportILType`, nullness-aware type import and nullable/unmanaged generic constraints; provided-type paths and remaining attribute checks deferred | typed/import_tests.blood, typed/import_attrs_tests.blood |
| `Checking/import.fs` | `typed/import_core.blood` + `typed/import_attrs.blood` | partial (M5): IL assembly/type/namespace/nested-type entity import, forwarders, generic parameters, `ImportILType` core, `ImportILTypeWithNullness`, `improveType` core, nullable-context flags, `IsUnmanaged`; non-forwarder exported modules, XML docs, caches and providers deferred | typed/import_tests.blood, typed/import_attrs_tests.blood |
| `Checking/TypeHierarchy.fsi` | `typed/type_hierarchy.blood` + `typed/type_hierarchy_walk.blood` | partial (M5): `GetSuperTypeOfType`, `GetImmediateInterfacesOfType` (IL/F#/tuple/array/measure-annotated), `is_interface_ty`, hierarchy folds/search/head-type queries, metadata import wrappers; remaining interface-cache/provided-type paths pending | typed/type_hierarchy_tests.blood, typed/type_hierarchy_walk_tests.blood |
| `Checking/TypeHierarchy.fs` | `typed/type_hierarchy.blood` + `typed/type_hierarchy_walk.blood` + `typed/typar_fixup.blood` | partial (M5): `GetSuperTypeOfType`, `GetImmediateInterfacesOfType` (IL/F#/tuple/array/measure-annotated), `is_interface_ty`, hierarchy folds/search/head-type queries, metadata import wrappers, `FixupNewTypars`/renaming; remaining interface-cache/provided-type paths pending | typed/type_hierarchy_tests.blood, typed/type_hierarchy_walk_tests.blood, typed/typar_fixup_tests.blood |
| `Checking/infos.fsi` | `typed/param_attribs.blood` + `typed/fs_member_info.blood` + `typed/infos_method.blood` + `typed/infos_member.blood` + `typed/infos_field.blood` + `typed/infos_meth.blood` | partial (M5): optional/caller/reflected parameter analysis, F# record-field/union-case info wrappers, `ILTypeInfo`/`ILMethInfo`, `ILPropInfo`/`ILEventInfo`, `ILFieldInfo`, `MethInfo` wrappers (IL/FS/default/recd/modified-return), compiled signatures/equivalence, prop/event helpers; remaining provider paths/arity helpers pending | typed/param_attribs_tests.blood, typed/fs_member_info_tests.blood, typed/infos_method_tests.blood, typed/infos_member_tests.blood, typed/infos_field_tests.blood, typed/infos_meth_tests.blood |
| `Checking/infos.fs` | `typed/param_attribs.blood` + `typed/fs_member_info.blood` + `typed/infos_method.blood` + `typed/infos_member.blood` + `typed/infos_field.blood` + `typed/infos_meth.blood` | partial (M5): optional/caller/reflected parameter analysis, F# record-field/union-case info wrappers, `ILTypeInfo`/`ILMethInfo`, `ILPropInfo`/`ILEventInfo`, `ILFieldInfo`, `MethInfo` wrappers (IL/FS/default/recd/modified-return), compiled signatures/equivalence, prop/event helpers; remaining provider paths/arity helpers pending | typed/param_attribs_tests.blood, typed/fs_member_info_tests.blood, typed/infos_method_tests.blood, typed/infos_member_tests.blood, typed/infos_field_tests.blood, typed/infos_meth_tests.blood |
| `Checking/AccessibilityLogic.fsi` | `check/accessibility_logic.blood` | not started | — |
| `Checking/AccessibilityLogic.fs` | `check/accessibility_logic.blood` | not started | — |
| `Checking/AttributeChecking.fsi` | `typed/attribute_checking.blood` | partial (M5): obsolete/experimental/compiler-message/feature-required IL and F# attribute decoding, findings, `UnseenItems` classification, EditorBrowsable/CompilerMessage-hidden handling; providers, full diagnostic payloads and stored-attribute caching pending | typed/attribute_checking_tests.blood |
| `Checking/AttributeChecking.fs` | `typed/attribute_checking.blood` | partial (M5): obsolete/experimental/compiler-message/feature-required IL and F# attribute decoding, findings, `UnseenItems` classification, EditorBrowsable/CompilerMessage-hidden handling; providers, full diagnostic payloads and stored-attribute caching pending | typed/attribute_checking_tests.blood |
| `Checking/TypeRelations.fsi` | `typed/type_relations.blood` | partial (M5): `CanCoerce`, reference/obj predicates, definitely-subsumes, feasible equivalence/subsumption, unique feasible supertype; type-variable solution choice and lambda/arity helpers pending | typed/type_relations_tests.blood |
| `Checking/TypeRelations.fs` | `typed/type_relations.blood` + `typed/typar_solution.blood` | partial (M5): `CanCoerce`, reference/obj predicates, definitely-subsumes, feasible equivalence/subsumption, unique feasible supertype, `ChooseTyparSolutionAndRange`/iterative solution substitution; free-choice expression and lambda/arity helpers pending | typed/type_relations_tests.blood, typed/typar_solution_tests.blood |
| `Checking/InfoReader.fsi` | `typed/il_member_lookup.blood` + `typed/member_lookup_all.blood` | partial (M5): IL member lookup (`ILTypeMembers`, methods/properties/events/fields, name/category filters), combined IL/F# member lookup, module vals, hierarchy aggregation with simplified dedup, property/method/field/case filters; full override/intrinsic resolution and runtime feature checks pending | typed/il_member_lookup_tests.blood, typed/member_lookup_all_tests.blood |
| `Checking/InfoReader.fs` | `typed/il_member_lookup.blood` + `typed/member_lookup_all.blood` | partial (M5): IL member lookup (`ILTypeMembers`, methods/properties/events/fields, name/category filters), combined IL/F# member lookup, module vals, hierarchy aggregation with simplified dedup, property/method/field/case filters; full override/intrinsic resolution and runtime feature checks pending | typed/il_member_lookup_tests.blood, typed/member_lookup_all_tests.blood |
| `Checking/NicePrint.fsi` | `check/nice_print.blood` | not started | — |
| `Checking/NicePrint.fs` | `check/nice_print.blood` | not started | — |
| `Checking/AugmentWithHashCompare.fsi` | `check/augment_with_hash_compare.blood` | not started | — |
| `Checking/AugmentWithHashCompare.fs` | `check/augment_with_hash_compare.blood` | not started | — |
| `Checking/RelatedSymbolUse.fs` | `check/related_symbol_use.blood` | not started | — |
| `Checking/NameResolution.fsi` | `typed/name_env.blood` + `typed/name_lookup.blood` | partial (M5): `NameResolutionEnv` module/namespace/type/value/field-label tables, opens, long-ident/entity/value lookup, world fully-qualified tables, arity-aware type name lookup and module/member value resolution; resolver pipeline, opened-type/module abbreviation/indexed extension members and ambiguity diagnostics pending | typed/name_env_tests.blood, typed/name_lookup_tests.blood |
| `Checking/NameResolution.fs` | `typed/name_env.blood` + `typed/name_lookup.blood` | partial (M5): `NameResolutionEnv` module/namespace/type/value/field-label tables, opens, long-ident/entity/value lookup, world fully-qualified tables, arity-aware type name lookup and module/member value resolution; resolver pipeline, opened-type/module abbreviation/indexed extension members and ambiguity diagnostics pending | typed/name_env_tests.blood, typed/name_lookup_tests.blood |
| `Checking/TraitConstraintScope.fsi` | `check/trait_constraint_scope.blood` | not started | — |
| `Checking/TraitConstraintScope.fs` | `check/trait_constraint_scope.blood` | not started | — |
| `Checking/SignatureConformance.fsi` | `check/signature_conformance.blood` | not started | — |
| `Checking/SignatureConformance.fs` | `check/signature_conformance.blood` | not started | — |
| `Checking/MethodOverrides.fsi` | `check/method_overrides.blood` | not started | — |
| `Checking/MethodOverrides.fs` | `check/method_overrides.blood` | not started | — |
| `Checking/MethodCalls.fsi` | `check/method_calls.blood` | not started | — |
| `Checking/MethodCalls.fs` | `check/method_calls.blood` | not started | — |
| `Checking/PatternMatchCompilation.fsi` | `check/pattern_match_compilation.blood` | not started | — |
| `Checking/PatternMatchCompilation.fs` | `check/pattern_match_compilation.blood` | not started | — |
| `Checking/OverloadResolutionRules.fsi` | `check/overload_resolution_rules.blood` | not started | — |
| `Checking/OverloadResolutionRules.fs` | `check/overload_resolution_rules.blood` | not started | — |
| `Checking/OverloadResolutionCache.fsi` | `check/overload_resolution_cache.blood` | not started | — |
| `Checking/OverloadResolutionCache.fs` | `check/overload_resolution_cache.blood` | not started | — |
| `Checking/ConstraintSolver.fsi` | `check/constraint_solver.blood` | spike (M0.5): public slice | check/constraint_solver_tests.blood |
| `Checking/ConstraintSolver.fs` | `check/constraint_solver.blood` | spike (M0.5): unify/subsumption/undo/recovery slice | check/constraint_solver_tests.blood |
| `Checking/CheckFormatStrings.fsi` | `check/check_format_strings.blood` | not started | — |
| `Checking/CheckFormatStrings.fs` | `check/check_format_strings.blood` | not started | — |
| `Checking/FindUnsolved.fsi` | `check/find_unsolved.blood` | not started | — |
| `Checking/FindUnsolved.fs` | `check/find_unsolved.blood` | not started | — |
| `Checking/QuotationTranslator.fsi` | `check/quotation_translator.blood` | not started | — |
| `Checking/QuotationTranslator.fs` | `check/quotation_translator.blood` | not started | — |
| `Checking/PostInferenceChecks.fsi` | `check/post_inference_checks.blood` | not started | — |
| `Checking/PostInferenceChecks.fs` | `check/post_inference_checks.blood` | not started | — |
| `Checking/TailCallChecks.fsi` | `check/tail_call_checks.blood` | not started | — |
| `Checking/TailCallChecks.fs` | `check/tail_call_checks.blood` | not started | — |
| `Checking/CheckBasics.fsi` | `check/check_basics.blood` | partial (M5): `PrelimVal1`/`PrelimValReprInfo`/`PrelimMemberInfo`, explicit typar/arg-attrib records, `UnscopedTyparEnv`, `TcPatLinearEnv`, `TcPatPhase2Input`, `SafeInitData`, `TcPatValFlags`, `CtorInfo`, minimal `TcEnv`; `UngeneralizableItem`, full `TcEnv`/`TcFileState` pending | check/check_basics_tests.blood |
| `Checking/CheckBasics.fs` | `check/check_basics.blood` | partial (M5): `PrelimVal1`/`PrelimValReprInfo`/`PrelimMemberInfo`, explicit typar/arg-attrib records, `UnscopedTyparEnv`, `TcPatLinearEnv`, `TcPatPhase2Input`, `SafeInitData`, `TcPatValFlags`, `CtorInfo`, minimal `TcEnv`; `UngeneralizableItem`, full `TcEnv`/`TcFileState` pending | check/check_basics_tests.blood |
| `Checking/CheckRecordSyntaxHelpers.fsi` | `check/check_record_syntax_helpers.blood` | not started | — |
| `Checking/CheckRecordSyntaxHelpers.fs` | `check/check_record_syntax_helpers.blood` | not started | — |
| `Checking/Spreads.fs` | `check/spreads.blood` | not started | — |
| `Checking/Expressions/CheckExpressionsOps.fs` | `check/check_expressions_ops.blood` | not started | — |
| `Checking/Expressions/CheckExpressions.fsi` | `check/tc_syn_type.blood` + `check/tc_const.blood` | partial (M5): `SynType` annotation conversion (named/qualified types, generic app arity resolution, tuples, struct tuples, functions, arrays, with-null, paren/hash/global-constraint transparent, typar allocation/reuse, anonymous records) and constant checking (`TcConst` literals, expected-type checks, rational/measure constants, IL field-init conversion); full expression checking and measured-constant/remaining type forms pending | check/tc_syn_type_tests.blood, check/tc_const_tests.blood |
| `Checking/Expressions/CheckExpressions.fs` | `check/tc_syn_type.blood` + `check/tc_const.blood` | partial (M5): `SynType` annotation conversion (named/qualified types, generic app arity resolution, tuples, struct tuples, functions, arrays, with-null, paren/hash/global-constraint transparent, typar allocation/reuse, anonymous records) and constant checking (`TcConst` literals, expected-type checks, rational/measure constants, IL field-init conversion); full expression checking and measured-constant/remaining type forms pending | check/tc_syn_type_tests.blood, check/tc_const_tests.blood |
| `Checking/CheckPatterns.fsi` | `check/tc_pat_lite.blood` | partial (M5): minimal pattern checker over `typed.tt`: wildcard/named/optional binders allocated as local `ValData`, constant patterns, typed/attributed/paren/from-parse-error transparency, reference/struct tuples, `or` binder compatibility, `as` binder union, null pattern nullness check, pattern variable lookup; full `TcPat` env/member/union/record/list/active-pattern checking pending | check/tc_pat_lite_tests.blood |
| `Checking/CheckPatterns.fs` | `check/tc_pat_lite.blood` | partial (M5): minimal pattern checker over `typed.tt`: wildcard/named/optional binders allocated as local `ValData`, constant patterns, typed/attributed/paren/from-parse-error transparency, reference/struct tuples, `or` binder compatibility, `as` binder union, null pattern nullness check, pattern variable lookup; full `TcPat` env/member/union/record/list/active-pattern checking pending | check/tc_pat_lite_tests.blood |
| `Checking/Expressions/CheckComputationExpressionsCustomOps.fs` | `check/check_computation_expressions_custom_ops.blood` | not started | — |
| `Checking/Expressions/CheckComputationExpressions.fsi` | `check/check_computation_expressions.blood` | not started | — |
| `Checking/Expressions/CheckComputationExpressions.fs` | `check/check_computation_expressions.blood` | not started | — |
| `Checking/Expressions/CheckSequenceExpressions.fs` | `check/check_sequence_expressions.blood` | not started | — |
| `Checking/Expressions/CheckArrayOrListComputedExpressions.fs` | `check/check_array_or_list_computed_expressions.blood` | not started | — |
| `Checking/CheckIncrementalClasses.fsi` | `check/check_incremental_classes.blood` | not started | — |
| `Checking/CheckIncrementalClasses.fs` | `check/check_incremental_classes.blood` | not started | — |
| `Checking/CheckDeclarations.fsi` | `check/check_declarations.blood` | not started | — |
| `Checking/CheckDeclarations.fs` | `check/check_declarations.blood` | not started | — |
| `Checking/SignatureHash.fsi` | `check/signature_hash.blood` | not started | — |
| `Checking/SignatureHash.fs` | `check/signature_hash.blood` | not started | — |
| `Optimize/DelegateForwarding.fs` | `opt/delegate_forwarding.blood` | not started | — |
| `Optimize/RuntimeAsyncAnalysis.fsi` | `opt/runtime_async_analysis.blood` | not started | — |
| `Optimize/RuntimeAsyncAnalysis.fs` | `opt/runtime_async_analysis.blood` | not started | — |
| `Optimize/RuntimeAsyncExceptionRewrite.fsi` | `opt/runtime_async_exception_rewrite.blood` | not started | — |
| `Optimize/RuntimeAsyncExceptionRewrite.fs` | `opt/runtime_async_exception_rewrite.blood` | not started | — |
| `Optimize/Optimizer.fsi` | `opt/optimizer.blood` | not started | — |
| `Optimize/Optimizer.fs` | `opt/optimizer.blood` | not started | — |
| `Optimize/DetupleArgs.fsi` | `opt/detuple_args.blood` | not started | — |
| `Optimize/DetupleArgs.fs` | `opt/detuple_args.blood` | not started | — |
| `Optimize/InnerLambdasToTopLevelFuncs.fsi` | `opt/inner_lambdas_to_top_level_funcs.blood` | not started | — |
| `Optimize/InnerLambdasToTopLevelFuncs.fs` | `opt/inner_lambdas_to_top_level_funcs.blood` | not started | — |
| `Optimize/LowerCalls.fsi` | `opt/lower_calls.blood` | not started | — |
| `Optimize/LowerCalls.fs` | `opt/lower_calls.blood` | not started | — |
| `Optimize/LowerSequences.fsi` | `opt/lower_sequences.blood` | not started | — |
| `Optimize/LowerSequences.fs` | `opt/lower_sequences.blood` | not started | — |
| `Optimize/LowerAsyncSeq.fsi` | `opt/lower_async_seq.blood` | not started | — |
| `Optimize/LowerAsyncSeq.fs` | `opt/lower_async_seq.blood` | not started | — |
| `Optimize/LowerComputedCollections.fsi` | `opt/lower_computed_collections.blood` | not started | — |
| `Optimize/LowerComputedCollections.fs` | `opt/lower_computed_collections.blood` | not started | — |
| `Optimize/LowerStateMachines.fsi` | `opt/lower_state_machines.blood` | not started | — |
| `Optimize/LowerStateMachines.fs` | `opt/lower_state_machines.blood` | not started | — |
| `Optimize/LowerRuntimeAsync.fsi` | `opt/lower_runtime_async.blood` | not started | — |
| `Optimize/LowerRuntimeAsync.fs` | `opt/lower_runtime_async.blood` | not started | — |
| `Optimize/LowerLocalMutables.fsi` | `opt/lower_local_mutables.blood` | not started | — |
| `Optimize/LowerLocalMutables.fs` | `opt/lower_local_mutables.blood` | not started | — |
| `CodeGen/IlxGenSupport.fsi` | `codegen/ilx_gen_support.blood` | not started | — |
| `CodeGen/IlxGenSupport.fs` | `codegen/ilx_gen_support.blood` | not started | — |
| `CodeGen/EraseClosures.fsi` | `codegen/erase_closures.blood` | not started | — |
| `CodeGen/EraseClosures.fs` | `codegen/erase_closures.blood` | not started | — |
| `CodeGen/EraseUnions.Types.fs` | `codegen/erase_unions_types.blood` | not started | — |
| `CodeGen/EraseUnions.Emit.fs` | `codegen/erase_unions_emit.blood` | not started | — |
| `CodeGen/EraseUnions.fsi` | `codegen/erase_unions.blood` | not started | — |
| `CodeGen/EraseUnions.fs` | `codegen/erase_unions.blood` | not started | — |
| `CodeGen/IlxGen.fsi` | `codegen/ilx_gen.blood` | not started | — |
| `CodeGen/IlxGen.fs` | `codegen/ilx_gen.blood` | not started | — |
| `CodeGen/ILBaselineReader.fs` | `codegen/il_baseline_reader.blood` | not started | — |
| `CodeGen/HotReloadBaseline.fs` | `codegen/hot_reload_baseline.blood` | not started | — |
| `HotReload/BuildOutput.fs` | `hotreload/build_output.blood` | later (outside v1 fsc path) | — |
| `Driver/FxResolver.fsi` | `driver/fx_resolver.blood` | not started | — |
| `Driver/FxResolver.fs` | `driver/fx_resolver.blood` | not started | — |
| `DependencyManager/AssemblyResolveHandler.fsi` | `dependency_manager/assembly_resolve_handler.blood` | later (outside v1 fsc path) | — |
| `DependencyManager/AssemblyResolveHandler.fs` | `dependency_manager/assembly_resolve_handler.blood` | later (outside v1 fsc path) | — |
| `DependencyManager/NativeDllResolveHandler.fsi` | `dependency_manager/native_dll_resolve_handler.blood` | later (outside v1 fsc path) | — |
| `DependencyManager/NativeDllResolveHandler.fs` | `dependency_manager/native_dll_resolve_handler.blood` | later (outside v1 fsc path) | — |
| `DependencyManager/DependencyProvider.fsi` | `dependency_manager/dependency_provider.blood` | later (outside v1 fsc path) | — |
| `DependencyManager/DependencyProvider.fs` | `dependency_manager/dependency_provider.blood` | later (outside v1 fsc path) | — |
| `Driver/CompilerConfig.fsi` | `driver/compiler_config.blood` | not started | — |
| `Driver/CompilerConfig.fs` | `driver/compiler_config.blood` | not started | — |
| `Driver/CompilerImports.fsi` | `driver/compiler_imports.blood` | not started | — |
| `Driver/CompilerImports.fs` | `driver/compiler_imports.blood` | not started | — |
| `Driver/CompilerDiagnostics.fsi` | `util/diag.blood` | partial (M1): diagnostic formatting/styles slice | util/diag_tests.blood |
| `Driver/CompilerDiagnostics.fs` | `util/diag.blood` | partial (M1): diagnostic formatting/styles slice | util/diag_tests.blood |
| `Driver/GraphChecking/Continuation.fsi` | `driver/continuation.blood` | not started | — |
| `Driver/GraphChecking/Continuation.fs` | `driver/continuation.blood` | not started | — |
| `Driver/GraphChecking/Types.fsi` | `syntax/graph_trie.blood` | partial (M5): `TrieNodeInfo`/`TrieNode`, file content entries/query state, trie merges, FileContent-based trie construction, namespace/open/prefixed-identifier/nested-module dependency resolution, ghost dependencies, deterministic sorted file sets; AST FileContentMapping/ExposedNames/FilePairMap and full processGraph wiring pending | syntax/graph_trie_tests.blood |
| `Driver/GraphChecking/Types.fs` | `syntax/graph_trie.blood` | partial (M5): `TrieNodeInfo`/`TrieNode`, file content entries/query state, trie merges, FileContent-based trie construction, namespace/open/prefixed-identifier/nested-module dependency resolution, ghost dependencies, deterministic sorted file sets; AST FileContentMapping/ExposedNames/FilePairMap and full processGraph wiring pending | syntax/graph_trie_tests.blood |
| `Driver/GraphChecking/Graph.fsi` | `check/graph_schedule.blood` | partial (M5): dependency graph construction/reverse/transitive/subgraph, deterministic topological order, wavefront levels, cycle/missing-dep detection, worker-round scheduling; projection to full GraphChecking types/AST extraction pending | check/graph_schedule_tests.blood |
| `Driver/GraphChecking/Graph.fs` | `check/graph_schedule.blood` | partial (M5): dependency graph construction/reverse/transitive/subgraph, deterministic topological order, wavefront levels, cycle/missing-dep detection, worker-round scheduling; projection to full GraphChecking types/AST extraction pending | check/graph_schedule_tests.blood |
| `Driver/GraphChecking/TrieMapping.fsi` | `driver/trie_mapping.blood` | not started | — |
| `Driver/GraphChecking/TrieMapping.fs` | `driver/trie_mapping.blood` | not started | — |
| `Driver/GraphChecking/ExposedNames.fsi` | `driver/exposed_names.blood` | not started | — |
| `Driver/GraphChecking/ExposedNames.fs` | `driver/exposed_names.blood` | not started | — |
| `Driver/GraphChecking/FileContentMapping.fsi` | `driver/file_content_mapping.blood` | not started | — |
| `Driver/GraphChecking/FileContentMapping.fs` | `driver/file_content_mapping.blood` | not started | — |
| `Driver/GraphChecking/DependencyResolution.fsi` | `driver/dependency_resolution.blood` | not started | — |
| `Driver/GraphChecking/DependencyResolution.fs` | `driver/dependency_resolution.blood` | not started | — |
| `Driver/GraphChecking/GraphProcessing.fsi` | `driver/graph_processing.blood` | not started | — |
| `Driver/GraphChecking/GraphProcessing.fs` | `driver/graph_processing.blood` | not started | — |
| `Driver/ParseAndCheckInputs.fsi` | `driver/parse_and_check_inputs.blood` | partial (M2): parsing/trivia/post-parse slice in `syntax/parser_driver.blood`; full driver later | syntax/parser_tests.blood |
| `Driver/ParseAndCheckInputs.fs` | `driver/parse_and_check_inputs.blood` | partial (M2): parsing/trivia/post-parse slice in `syntax/parser_driver.blood`; full driver later | syntax/parser_tests.blood |
| `Driver/ScriptClosure.fsi` | `driver/script_closure.blood` | not started | — |
| `Driver/ScriptClosure.fs` | `driver/script_closure.blood` | not started | — |
| `Driver/CompilerOptions.fsi` | `util/options.blood, util/options_defs.blood` | partial (M1): parser + option table + core option actions/errors | util/options_tests.blood |
| `Driver/CompilerOptions.fs` | `util/options.blood, util/options_defs.blood` | partial (M1): parser + option table + core option actions/errors | util/options_tests.blood |
| `Driver/OptimizeInputs.fsi` | `driver/optimize_inputs.blood` | not started | — |
| `Driver/OptimizeInputs.fs` | `driver/optimize_inputs.blood` | not started | — |
| `Symbols/XmlDocSigParser.fsi` | `misc/xml_doc_sig_parser.blood` | not started | — |
| `Symbols/XmlDocSigParser.fs` | `misc/xml_doc_sig_parser.blood` | not started | — |
| `Symbols/XmlDocInheritance.fsi` | `misc/xml_doc_inheritance.blood` | not started | — |
| `Symbols/XmlDocInheritance.fs` | `misc/xml_doc_inheritance.blood` | not started | — |
| `Driver/XmlDocFileWriter.fsi` | `driver/xml_doc_file_writer.blood` | not started | — |
| `Driver/XmlDocFileWriter.fs` | `driver/xml_doc_file_writer.blood` | not started | — |
| `Driver/BinaryResourceFormats.fsi` | `driver/binary_resource_formats.blood` | not started | — |
| `Driver/BinaryResourceFormats.fs` | `driver/binary_resource_formats.blood` | not started | — |
| `Driver/ILLinkSubstitutions.fs` | `driver/il_link_substitutions.blood` | not started | — |
| `Driver/StaticLinking.fsi` | `driver/static_linking.blood` | not started | — |
| `Driver/StaticLinking.fs` | `driver/static_linking.blood` | not started | — |
| `Driver/CreateILModule.fsi` | `driver/create_il_module.blood` | not started | — |
| `Driver/CreateILModule.fs` | `driver/create_il_module.blood` | not started | — |
| `Driver/fsc.fsi` | `driver/fsc.blood` | not started | — |
| `Driver/fsc.fs` | `driver/fsc.blood` | not started | — |
| `Symbols/SymbolHelpers.fsi` | `misc/symbol_helpers.blood` | not started | — |
| `Symbols/SymbolHelpers.fs` | `misc/symbol_helpers.blood` | not started | — |
| `Symbols/Symbols.fsi` | `misc/symbols.blood` | not started | — |
| `Symbols/Symbols.fs` | `misc/symbols.blood` | not started | — |
| `Symbols/FSharpDiagnostic.fsi` | `misc/f_sharp_diagnostic.blood` | not started | — |
| `Symbols/FSharpDiagnostic.fs` | `misc/f_sharp_diagnostic.blood` | not started | — |
| `Symbols/Exprs.fsi` | `misc/exprs.blood` | not started | — |
| `Symbols/Exprs.fs` | `misc/exprs.blood` | not started | — |
| `Symbols/SymbolPatterns.fsi` | `misc/symbol_patterns.blood` | not started | — |
| `Symbols/SymbolPatterns.fs` | `misc/symbol_patterns.blood` | not started | — |
| `Service/SemanticClassification.fsi` | `service/semantic_classification.blood` | later (outside v1 fsc path) | — |
| `Service/SemanticClassification.fs` | `service/semantic_classification.blood` | later (outside v1 fsc path) | — |
| `Service/ItemKey.fsi` | `service/item_key.blood` | later (outside v1 fsc path) | — |
| `Service/ItemKey.fs` | `service/item_key.blood` | later (outside v1 fsc path) | — |
| `Service/SemanticClassificationKey.fsi` | `service/semantic_classification_key.blood` | later (outside v1 fsc path) | — |
| `Service/SemanticClassificationKey.fs` | `service/semantic_classification_key.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpSource.fsi` | `service/f_sharp_source.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpSource.fs` | `service/f_sharp_source.blood` | later (outside v1 fsc path) | — |
| `Service/IncrementalBuild.fsi` | `service/incremental_build.blood` | later (outside v1 fsc path) | — |
| `Service/IncrementalBuild.fs` | `service/incremental_build.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceCompilerDiagnostics.fsi` | `service/service_compiler_diagnostics.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceCompilerDiagnostics.fs` | `service/service_compiler_diagnostics.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceConstants.fs` | `service/service_constants.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceLexing.fsi` | `service/service_lexing.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceLexing.fs` | `service/service_lexing.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceParseTreeWalk.fsi` | `service/service_parse_tree_walk.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceParseTreeWalk.fs` | `service/service_parse_tree_walk.blood` | later (outside v1 fsc path) | — |
| `Service/SynExpr.fsi` | `service/syn_expr.blood` | later (outside v1 fsc path) | — |
| `Service/SynExpr.fs` | `service/syn_expr.blood` | later (outside v1 fsc path) | — |
| `Service/SynPat.fsi` | `service/syn_pat.blood` | later (outside v1 fsc path) | — |
| `Service/SynPat.fs` | `service/syn_pat.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceNavigation.fsi` | `service/service_navigation.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceNavigation.fs` | `service/service_navigation.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceParamInfoLocations.fsi` | `service/service_param_info_locations.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceParamInfoLocations.fs` | `service/service_param_info_locations.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpParseFileResults.fsi` | `service/f_sharp_parse_file_results.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpParseFileResults.fs` | `service/f_sharp_parse_file_results.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceParsedInputOps.fsi` | `service/service_parsed_input_ops.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceParsedInputOps.fs` | `service/service_parsed_input_ops.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceDeclarationLists.fsi` | `service/service_declaration_lists.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceDeclarationLists.fs` | `service/service_declaration_lists.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceAssemblyContent.fsi` | `service/service_assembly_content.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceAssemblyContent.fs` | `service/service_assembly_content.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceXmlDocParser.fsi` | `service/service_xml_doc_parser.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceXmlDocParser.fs` | `service/service_xml_doc_parser.blood` | later (outside v1 fsc path) | — |
| `Service/ExternalSymbol.fsi` | `service/external_symbol.blood` | later (outside v1 fsc path) | — |
| `Service/ExternalSymbol.fs` | `service/external_symbol.blood` | later (outside v1 fsc path) | — |
| `Service/QuickParse.fsi` | `service/quick_parse.blood` | later (outside v1 fsc path) | — |
| `Service/QuickParse.fs` | `service/quick_parse.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpCheckerResults.fsi` | `service/f_sharp_checker_results.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpCheckerResults.fs` | `service/f_sharp_checker_results.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpProjectSnapshot.fs` | `service/f_sharp_project_snapshot.blood` | later (outside v1 fsc path) | — |
| `Service/BackgroundCompiler.fsi` | `service/background_compiler.blood` | later (outside v1 fsc path) | — |
| `Service/BackgroundCompiler.fs` | `service/background_compiler.blood` | later (outside v1 fsc path) | — |
| `Service/TransparentCompiler.fsi` | `service/transparent_compiler.blood` | later (outside v1 fsc path) | — |
| `Service/TransparentCompiler.fs` | `service/transparent_compiler.blood` | later (outside v1 fsc path) | — |
| `Service/service.fsi` | `service/service.blood` | later (outside v1 fsc path) | — |
| `Service/service.fs` | `service/service.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpWorkspaceState.fs` | `service/f_sharp_workspace_state.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpWorkspaceQuery.fs` | `service/f_sharp_workspace_query.blood` | later (outside v1 fsc path) | — |
| `Service/FSharpWorkspace.fs` | `service/f_sharp_workspace.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceInterfaceStubGenerator.fsi` | `service/service_interface_stub_generator.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceInterfaceStubGenerator.fs` | `service/service_interface_stub_generator.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceStructure.fsi` | `service/service_structure.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceStructure.fs` | `service/service_structure.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceAnalysis.fsi` | `service/service_analysis.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceAnalysis.fs` | `service/service_analysis.blood` | later (outside v1 fsc path) | — |
| `Interactive/FSharpInteractiveServer.fsi` | `interactive/f_sharp_interactive_server.blood` | later (outside v1 fsc path) | — |
| `Interactive/FSharpInteractiveServer.fs` | `interactive/f_sharp_interactive_server.blood` | later (outside v1 fsc path) | — |
| `Interactive/ControlledExecution.fs` | `interactive/controlled_execution.blood` | later (outside v1 fsc path) | — |
| `Interactive/fsihelp.fsi` | `interactive/fsihelp.blood` | later (outside v1 fsc path) | — |
| `Interactive/fsihelp.fs` | `interactive/fsihelp.blood` | later (outside v1 fsc path) | — |
| `Interactive/fsi.fsi` | `interactive/fsi.blood` | later (outside v1 fsc path) | — |
| `Interactive/fsi.fs` | `interactive/fsi.blood` | later (outside v1 fsc path) | — |
| `Legacy/LegacyHostedCompilerForTesting.fs` | `legacy/legacy_hosted_compiler_for_testing.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceErrorResolutionHints.fs` | `service/service_error_resolution_hints.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceErrorResolutionHints.fsi` | `service/service_error_resolution_hints.blood` | later (outside v1 fsc path) | — |
| `Service/ServiceUntypedParse.fsi` | `service/service_untyped_parse.blood` | later (outside v1 fsc path) | — |
| `FSComp.txt` | `util/fscomp.blood` | generated (M1) by tools/srgen | util/fscomp_tests.blood, tools/srgen/srgen_tests.blood |
| `lex.fsl` | `syntax/lexer.blood` | ported (M2): full hand port with skip/trivia/store paths (M1 literal parsers in util/literals.blood) | syntax/lexer_tests.blood, syntax/parser_tests.blood |
| `pars.fsy` | `syntax/pars_tables.blood` + `syntax/parser_actions*.blood` + `syntax/parser_driver.blood` | ported (M2): tables generated by tools/yaccgen; semantic actions in 16 groups; LR runtime/driver ported | syntax/parser_tests.blood, tools/yaccgen/yaccgen_tests.blood |
| `pplex.fsl` | `syntax/pplexer.blood` | not started (generated by tools/yaccgen) | — |
| `pppars.fsy` | `syntax/ppparser.blood` | not started (generated by tools/yaccgen) | — |
