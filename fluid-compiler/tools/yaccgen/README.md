# yaccgen

LALR(1) parser generator for fsyacc/yacc grammars, written in Blood. It reads the reference
FSharp compiler grammar `../fsharp/src/Compiler/pars.fsy` unchanged and produces tables with
the same logical layout and values as fsyacc's generated `pars.fs`.

## CLI

```sh
blood run yaccgen.main --release -- check ../fsharp/src/Compiler/pars.fsy
blood run yaccgen.main --release -- dump  ../fsharp/src/Compiler/pars.fsy
blood run yaccgen.main --release -- gen   ../fsharp/src/Compiler/pars.fsy out.blood
blood run yaccgen.main --release -- simulate grammar.fsy [token-tag ...]
```

`check` prints counts, conflict counts (unresolved S/R, R/R and precedence-resolved S/R), an
action-table hash and a whole-table fingerprint. `dump` adds deterministic token/nonterminal/
production listings and a sample of conflict details. `gen` emits a standalone Blood module
(`namespace yaccgen.generated`) with fixed `u32` tables, token metadata (name, tag, payload type)
and preserve-source-line-range production/action metadata. `simulate` runs the tables over a tag
sequence without semantic actions (for quick smoke tests).

## Library API (`namespace yaccgen`)

- `parse_grammar(text) -> Grammar fails { GrammarError }` — declaration/rules scanner.
  Handles `%{...%}` header, `%token` type payloads/multiple names/reversed block tag order,
  `%type`, `%start`, `%left`/`%right`/`%nonassoc` levels (including dummy precedence symbols and
  `%prec`), quoted literal tokens, `/* */`, `//` and F# nested `(* *)` comments, balanced
  semantic actions ignoring braces in strings/chars/comments, and source line spans.
- `build_lalr(grammar) -> LalrResult fails { GrammarError }` — prepares LR data, computes
  nullable/FIRST, builds the LR(0) automaton (states sorted by kernel items, matching fsyacc
  numbering), propagates LALR(1) lookaheads, resolves conflicts and builds tables.
- `build_tables(grammar) -> ParseTables fails { GrammarError }` — convenience wrapper around
  `build_lalr(g).tables`.
- `stats_text`, `dump_text`, `generate_blood`, `tables_fingerprint`, `array_fingerprint`,
  `bits_test`, `action_for`, `goto_for`, `simulate_parse`.

## Algorithm and table format

- LR(0) kernels are sorted tuples of `(production << 32) | dot`; closure is worklist-based and
  deduplicated with a hash map. State numbers follow fsyacc's ordering: ascending sorted kernel
  item lists.
- LALR(1) lookaheads are 512-bit fixed bitsets (8 `u64`s; limit 512 terminal tags, pars uses
  211) propagated only over kernel items. Per-state closure lookaheads use a worklist with
  precomputed `FIRST`/nullable suffix bits per production position; no exponential state
  explosion.
- Shift/reduce resolution: higher precedence wins, left = reduce, right = shift, nonassoc =
  explicit error entry; missing precedence on either side shifts (unresolved S/R), rule
  precedence is `%prec` or the last terminal in the RHS. Reduce/reduce picks the earlier
  production. Default row action is the minimum final reduction production (else error);
  states whose kernel is a single completed item get an immediate reduce/accept action.
- Tables use the fsyacc/`prim-parsing.fs` sparse associative format:
  - terminal tags `0..n-1` in `%token` directive-block reverse order, `error = n`,
    reserved tag `n+1`, `end_of_input = n+2`, `numTerminals = n+3`;
  - action rows indexed by state: head pair `(entryCount, defaultAction)` followed by sorted
    `(terminalTag, action)` pairs, with `0x4000` reduce, `0x8000` error, `0xc000` accept;
  - goto rows indexed by nonterminal, keyed by source state, default `0xffff`;
  - `stateToProdIdxs` rows list kernel-item production indexes (duplicates retained);
  - immediate actions use `0xffff` (`ANY_MARKER`) when not immediate.

For `../fsharp/src/Compiler/pars.fsy`: 208 declared tokens / 211 terminals, 327
nonterminals, 1280 productions (1275 source + 5 synthetic starts), 2145 states; all nine table
arrays match `pars.fs` byte-for-value (array fingerprint constants checked in tests). Same
match verified manually for `pppars.fsy` (31 states) and `ilpars.fsy` (114 states).

## Gaps / notes

- Semantic actions are kept as opaque source text with line spans; emitting executable action
  bodies/type-checking them is deferred to parser integration.
- Lookahead bitsets cap terminal tags at 512 (a clear `GrammarError` is returned above that).
- Declarations unsupported by fsyacc such as `%inline`/`%public` fail with a line-numbered error.
- Default reductions plus fsyacc's immediate accept follow fsyacc's table semantics exactly;
  as with fsyacc, a nullable start-symbol suffix can accept without consuming trailing input.
