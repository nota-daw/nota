# Contract: the formula language

Text in a formula box. It is compiled off the audio thread to bounded bytecode
([research R15](../research.md#r15)).

## Grammar (EBNF)

```text
program   = { stmt NEWLINE } ;
stmt      = "state" ident [ "[" INT "]" ] "=" expr      (* persists across samples / events *)
          | "let" ident "=" expr
          | target "=" expr                              (* an output, a state or a let *)
          | "if" expr block [ "else" ( block | stmt ) ]
          | "for" ident "in" INT ".." INT block           (* constant bounds, ≤ 64 iterations *)
          ;
block     = "{" { stmt NEWLINE } "}" ;
target    = ident [ "[" expr "]" ] ;
expr      = ternary ;
ternary   = or [ "?" expr ":" expr ] ;
or        = and { "||" and } ;   and = cmp { "&&" cmp } ;
cmp       = sum [ ( "==" | "!=" | "<" | "<=" | ">" | ">=" ) sum ] ;
sum       = prod { ( "+" | "-" | "−" ) prod } ;
prod      = unary { ( "*" | "/" | "%" ) unary } ;
unary     = [ "-" | "−" | "!" ] atom ;
atom      = NUMBER | ident | ident "(" [ expr { "," expr } ] ")" | ident "[" expr "]" | "(" expr ")" ;
comment   = "//" … end of line ;
```

U+2212 minus and `π` are accepted as aliases for `-` and `pi`. `ident` is ASCII letters,
digits and `_`.

## Names in scope

- **Inputs and outputs**: the box's input and output ports, by name. Outputs default to 0.
- **Parameters**: the patch's parameters, by id.
- **Constants**: `sr` (sample rate), `pi`, `tau`, `e`, `bpm`, `beat` (transport position,
  AR-9), `playing`.
- **Functions**: `sin cos tan tanh exp log log2 pow sqrt abs min max clamp floor ceil round
  wrap fold mix sign db2a a2db mtof ftom noise()`.
- **MIDI boxes**: `pitch velocity channel gate` per event, and `emit(pitch, velocity,
  delayBeats)` (at most 16 per event).

## Rules

- **Types**: `float` by default; `int` from integer literals and `floor/round`; `bool` from
  comparisons. Implicit int → float only.
- **State**: `state` arrays hold at most 4,096 elements per box. Reads and writes are
  index-clamped, never out of range.
- **Forbidden**: `while`, recursion, function definitions, strings, allocation and calls
  outside the list above. They are rejected at compile time.
- **Rate**: a box with no `state` runs block-vectorised; one with `state` runs per sample (per
  event in MIDI patches).
- **Errors**: `Line L, col C: message`. The device keeps the last compiled version (FR-029).
