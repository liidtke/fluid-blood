# M0.5 spike report: TypedTree core + ConstraintSolver slice in Blood

Status: **go** on the arena/id model and `fails` recovery, with two design adjustments
recorded below (iterative deep-type walks; owned-tree transfer cost).

Code (2219 lines total across the two workspace packages):

- `typed/`: `core.blood`, `typed_tree.blood`, `arena.blood`, `typed_tree_tests.blood`
- `check/`: `inference_store.blood`, `constraint_solver.blood`, `constraint_solver_tests.blood`,
  `stack_probe.blood`

Reference slice: `TypedTree/TypedTree.fs` core type shapes (types, typars, entities, values,
union cases, flags, error types) and the unification/subsumption/undo/recovery core of
`Checking/ConstraintSolver.fs`. The spike keeps reference names (snake-cased) for unify/strip/
solve/subsume/instantiate paths.

## What was ported

- **Arena/id model:** `FileArena` holds entities, values and published `Typar`s by `u32` index;
  references are `EntityRef { scope, id }` / `ValRef` / `TyparId`. `FrozenFile` and
  `ImportTable` represent downstream read-only files and imported assemblies; cross-file lookup
  is by `(scope, id)`, never by pointer. Published `Typar` values are immutable after
  `InferStore.freeze`.
- **TypedTree:** recursive `TType` enum (`Var/App/Fun/Tuple/Anon/Measure/Forall/Ucase/Error`),
  `TyparConstraint` cases, `Typar`, `Entity`, `Val`, `UnionCase`, and a representative `Expr`
  slice with `Expr` remapping via `Map<u64,u64>` substitutions. No cyclic heap graphs.
- **Inference store:** per-file `InferStore` with mutable `InferTypar` solutions/constraints and
  a trail (`SetSolution`, `PushConstraint`, `TruncateTypars`) supporting mark/undo rollback.
- **ConstraintSolver slice:** `ContextInfo`, `Solver` (store + ordered diagnostics),
  `strip_ty_eqns`, `unify_types` (recursive baseline), `unify_types_iter` (explicit worklist),
  occurs check, rigid-type-variable errors, structural App/Fun/Tuple/Anon/Forall/Ucase/Measure
  unification, simplified `subsume_type` with function variance and deferred `CoercesTo`
  constraints, `try_unify` rollback, `check_equations` per-equation error recovery, diagnostic
  capture, `instantiate`/`remap_type` for `forall` schemes, and `freeze` to immutable `Typar`s.
- **Errors:** `fails { typed.CompileError, typed.Stop }`; recoverable `CompileError` carries
  FS error number, range and message; `Stop` is fatal and rethrown at recovery sites.

## Validation

- `blood check` passes; `blood test` runs 15 tests, all pass (typed tree/arena/frozen imports,
  solve/strip chains, App/Fun/Tuple/Anon unification, occurs/rigid failures, subsumption
  variance and deferred coercions, `try_unify` rollback, ordered multi-error recovery,
  `forall` instantiation, `freeze` to arena, parallel determinism, deep types).
- **Parallel determinism:** 64 isolated solver runs in `PoolTasks.par_map` match serial results
  exactly; `BLOOD_THREADS=1`/`24` can be used with the same tests.
- **Recovery:** a batch with two mismatches keeps checking the remaining equations, records
  diagnostics in source order with their exact ranges, and still solves later equations.

## Stack-depth measurements

Measured with `blood build check.main -o /tmp/stack_probe` (release native binary, default
8 MiB Linux stack) and `ulimit -s == 8192`:

| Walk | Depth | Result |
|---|---|---|
| recursive `unify_types` | 3000 | ok |
| recursive `unify_types` | 3684 | max ok |
| recursive `unify_types` | 3685 | stack overflow (SIGSEGV) |
| recursive `unify_types` | 5000 | stack overflow |
| recursive `unify_types` in `blood test` (dev/test runner) | 1500 | stack overflow |
| iterative `unify_types_iter` | 20,000 | ok |
| iterative `unify_types_iter` | 50,000 | ok |
| iterative `unify_types_iter` | 100,000 | ok |

The recursive walk costs ~2.2 KiB of C stack per type node in release (much more in unoptimized
test builds). PoolTasks workers reserve 8 MiB stacks per the std docs, the same order as the
default thread, so larger worker stacks alone would not give the needed headroom for fuzz-scale
deep types.

**Decision:** use explicit worklists (or split/trampoline) for deep type/syntax walks in the
checker and codegen; keep recursive code only for bounded-depth traversals. `occurs_check` was
also made iterative, and `unify_types_iter` is the reference for future porting. Large-stack
workers remain useful for other deep recursion (and for the reference's recursive shape), but
are not the sole answer.

**Secondary finding (owned-tree transfer cost):** the iterative worklist avoids stack overflow,
but timing *unification itself* still scaled quadratically in the spike
(20k -> 6.7s, 40k -> 26.8s, 80k -> 106.5s) while build/clone/strip of the same tree were
effectively instant. The likely cause is moving recursive-enum fields out of matched owned
values into the worklist (a copy/clone of the remaining subtree per level), not the tree
representation alone. Before bulk porting, either (a) keep `TType` immutable behind
arena/indices where very deep/mutated, or (b) isolate owned recursive moves in a small helper
and inspect generated code; this needs a focused follow-up benchmark during M1/M4. It is a
performance/implementation-model risk, not a blocker for the arena/id or `fails` model.

## Blood language observations for the port

- Recursive enums with direct payloads and `Vec` fields work; matching a read parameter borrows
  fields, while matching an owned value with `match move x` lets fields move out. On a tuple of
  moves (`match (move a, move b)`) pattern bindings were borrowed views, so nested matches on
  the moved operand are used instead.
- `fails`/`?`/`catch` compose; `try { .. } catch { .. }` handles one error type or needs arms
  for each error and a trailing `_ => ?` for propagation. Catch arms are newline-separated (no
  commas in the block form). Binding a whole struct error in a multi-error catch was easiest
  by pattern-binding its fields and reconstructing; tests use a small `Solver.attempt_unify`
  wrapper to return `Option<CompileError>` without recording.
- Locals are mutable by default (`let`); `let mut` is rejected. Methods mutating state take
  `mut self`-style receivers (`mut s: Solver`) and call sites write `mut` for free calls.
- Read parameters cannot be moved into owned results without `.clone()` or `move`/
  `mut` parameters; `for` moved elements require `for x in move xs`.
- String helpers used in harnesses: `split`, `replace`, `trim`, `starts_with`, `contains`,
  `lines`, `std.text.join`; no `for ch in str` (use `.chars()` if needed).
- Service effects (`std.sys.Fs`, `Process`, `Env`, `Stdio`) work cleanly in the corpus harness
  with explicit `needs` rows and auto-wired `main` layers.

## Build times

- `blood check` for the workspace (typed + check + fsdiff): ~0.02s warm, <1s cold.
- `blood test` (15 tests, cold native compile): ~9.9s; warm cached run ~1.0s.

## Go / no-go

**Go** for M1 onward with the record:
1. arena/id + frozen import table model is sound in Blood and keeps deterministic per-file
   addresses;
2. per-task inference store with undo trail and ordered diagnostics is workable;
3. `fails { CompileError, Stop }` recovery propagates as intended while `Stop` escapes;
4. deep type walks must be iterative/worklist-based (measurable stack limit ~3.7k recursive
   frames; iterative verified to 100k);
5. owned recursive-tree moves need the quadratic-copy follow-up noted above before large
   type/expression rewrites are ported (tracked as M1/M4 investigation; alternative arena or
   codegen fix).
