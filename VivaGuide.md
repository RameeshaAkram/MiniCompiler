# Mini Compiler Workbench — Viva Guide

## 1. Project purpose

This project is a hand-written mini compiler implemented as a C# Windows Forms application targeting .NET 10. It demonstrates the main compiler phases from lexical analysis through code generation and simulation.

The application supports four grammars:

1. Arithmetic assignments and expressions
2. Balanced parentheses
3. Declarations
4. Combined declarations, assignments, expressions, and nested blocks

All compiler algorithms are implemented in the `Compiler` folder. The Windows Forms code is kept in the `UI` folder.

---

## 2. Important project files

### Application files

- `WinFormsApp1/Program.cs`
  - Application entry point.
  - Initializes Windows Forms and starts `UI.Form1`.

- `WinFormsApp1/UI/Form1.cs`
  - Builds the complete interface in code.
  - No designer controls are used.
  - Provides grammar selection, source editing, buttons, result tabs, status labels, and error output.
  - Calls the compiler phases and displays their results.

- `WinFormsApp1/WinFormsApp1.csproj`
  - Windows Forms project configuration.
  - Targets `.NET 10` with `net10.0-windows`.

### Compiler files

- `WinFormsApp1/Compiler/Lexer.cs`
  - DFA-style lexer.
  - Produces tokens, line/column information, lexical errors, and initial lexical symbols.

- `WinFormsApp1/Compiler/LlParser.cs`
  - Grammar definitions.
  - Left-recursion removal.
  - Left factoring.
  - FIRST and FOLLOW computation.
  - LL(1) parse-table construction.
  - Predictive stack parser and parse tree.

- `WinFormsApp1/Compiler/LrParser.cs`
  - Canonical LR(1) parser.
  - Augmented grammar.
  - LR(1) items with lookaheads.
  - CLOSURE and GOTO.
  - Canonical item-set collection.
  - ACTION/GOTO tables.
  - Shift-reduce parser.
  - Semantic reduction callback support.

- `WinFormsApp1/Compiler/SemanticAnalyzer.cs`
  - Syntax-directed translation during LR reductions.
  - Semantic values and attributes.
  - AST construction.
  - Semantic symbol table.
  - Scope handling.
  - Three-address code generation.
  - Semantic errors.

- `WinFormsApp1/Compiler/Optimizer.cs`
  - Optimizes three-address code.
  - Constant folding.
  - Constant propagation.
  - Copy propagation.
  - Algebraic simplification.
  - Common subexpression elimination.
  - Dead temporary removal.
  - Repeats until a fixed point is reached.

- `WinFormsApp1/Compiler/CodeGenerator.cs`
  - Converts optimized TAC into assembly-like instructions.
  - Uses `LD`, `ST`, `ADD`, `SUB`, `MUL`, `DIV`, `CVT`, `RES`, `ENTER`, and `LEAVE`.
  - Maintains register and address descriptors.
  - Supports spilling.
  - Simulates the generated code and reports runtime errors.

---

## 3. Compiler pipeline

The compiler runs phases in this order:

```text
Source text
	↓
DFA lexer
	↓
Tokens and lexical symbols
	↓
LL(1) analysis
	↓
Canonical LR(1) analysis
	↓
Semantic analysis during LR reductions
	↓
Three-address code
	↓
Optimization
	↓
Code generation
	↓
Simulation and final values
```

A later phase is not run if an earlier required phase fails.

For example:

- Lexer failure stops parsing.
- Parser failure stops semantic analysis.
- Semantic failure stops optimization.
- Any previous failure stops code generation.

---

# 4. Lexer

## Purpose

The lexer converts characters into tokens. It does not decide whether the complete program is syntactically valid.

## Token categories

The lexer recognizes:

- Identifiers: `x`, `value`, `_temp`
- Numbers: `12`, `3.14`
- Keywords: `int`, `float`
- Operators: `=`, `+`, `-`, `*`, `/`
- Delimiters: `(`, `)`, `;`, `,`
- End marker: `<EOF>`

## DFA idea

The scanner uses character classes and states conceptually:

```text
Start
 ├── letter or _ → Identifier state
 ├── digit       → Number state
 ├── operator    → Operator token
 ├── delimiter   → Delimiter token
 ├── whitespace  → skip
 └── other       → lexical error
```

For an identifier, the scanner continues while characters are letters, digits, or `_`.

For a number, it accepts digits and an optional decimal part.

Every token stores:

- Lexeme
- Token kind
- Line
- Column
- Source offset

This lets the application report errors such as:

```text
Lexer, line 2, column 7: Unexpected character '@'.
```

## Viva answer

> The lexer separates characters from syntax. It uses deterministic character-state scanning and records exact source positions. It does not crash on invalid input; it reports a lexical error and returns a result object.

---

# 5. Grammar representation

The grammars are stored as data in `GrammarCatalog`, not as hard-coded parse tables.

A production is represented as:

```text
Left-hand side → right-hand-side symbols
```

For example:

```text
E → E + T
E → T
```

The algorithms operate on this common representation for every grammar.

The semicolon after a production declaration is a grammar notation separator. The semicolon inside the `A` and `D` rules is a real source-language terminal.

---

# 6. LL(1) parser

## 6.1 Removing left recursion

A grammar such as:

```text
E → E + T | T
```

cannot be used directly by a predictive parser because it recursively expands `E` before consuming input.

It is transformed into:

```text
E  → T E'
E' → + T E' | ε
```

The implementation first performs ordered substitution for indirect recursion, then removes immediate left recursion.

For the general form:

```text
A → A α1 | A α2 | β1 | β2
```

the transformed grammar is:

```text
A  → β1 A' | β2 A'
A' → α1 A' | α2 A' | ε
```

## 6.2 Left factoring

If alternatives begin with the same prefix:

```text
A → α β1 | α β2
```

they become:

```text
A  → α A_fact
A_fact → β1 | β2
```

The implementation finds common prefixes algorithmically.

## 6.3 FIRST

`FIRST(X)` contains terminals that can begin strings derived from `X`.

Examples:

```text
FIRST(id) = { id }
FIRST(F)  = { (, id, num }
```

If a nonterminal can derive ε, ε is included in its FIRST set.

## 6.4 FOLLOW

`FOLLOW(A)` contains terminals that can appear immediately after nonterminal `A`.

The start symbol contains `$` in its FOLLOW set:

```text
FOLLOW(Start) = { $ }
```

For a production:

```text
A → α B β
```

`FIRST(β)` is added to `FOLLOW(B)`. If `β` can derive ε, `FOLLOW(A)` is also added.

## 6.5 LL(1) table

For each production `A → α`:

1. For every terminal in `FIRST(α)`, add the production to `M[A, terminal]`.
2. If α derives ε, for every terminal in `FOLLOW(A)`, add it to `M[A, terminal]`.
3. More than one production in a cell is reported as an LL(1) conflict.

## 6.6 LL stack parser

The parser maintains:

- A symbol stack
- Current input token
- Parse tree nodes

If the top of the stack is a nonterminal, the table selects a production.

If the top is a terminal, it must match the current input token.

The trace shows:

```text
Stack | Input | Action
```

## Viva answer

> LL(1) uses one lookahead token. FIRST chooses the production for normal alternatives, and FOLLOW chooses the production when ε is possible. The stack parser repeatedly expands nonterminals and matches terminals.

---

# 7. Canonical LR(1) parser

## 7.1 Augmentation

The original grammar is augmented with:

```text
S' → S
```

The parser begins with:

```text
[S' → ·S, $]
```

The dot shows how much of a production has already been recognized.

## 7.2 LR(1) item

An LR(1) item contains:

```text
[A → α · β, a]
```

where `a` is the lookahead terminal.

Unlike SLR, the lookahead belongs to the individual item.

Unlike LALR, canonical states are not merged.

## 7.3 CLOSURE

If an item contains a nonterminal after the dot:

```text
[A → α · B β, a]
```

then for every production `B → γ`, add:

```text
[B → · γ, b]
```

for every `b` in:

```text
FIRST(βa)
```

Repeat until no new item can be added.

## 7.4 GOTO

`GOTO(I, X)`:

1. Move the dot over symbol `X` in every compatible item.
2. Apply CLOSURE to the moved items.

Every unique item set becomes a canonical LR(1) state.

## 7.5 ACTION and GOTO

For an item:

```text
[A → α · a β, lookahead]
```

where `a` is terminal, add a shift action.

For a completed item:

```text
[A → α ·, a]
```

add reduce `A → α` on lookahead `a`.

For:

```text
[S' → S ·, $]
```

add accept.

For a nonterminal transition, add a GOTO entry.

Conflicting actions are reported as:

- Shift/reduce conflict
- Reduce/reduce conflict

## 7.6 Shift-reduce parser

The parser maintains:

- State stack
- Grammar-symbol stack
- Parse-tree stack

The current state and lookahead select an ACTION entry:

- Shift: push token and destination state.
- Reduce: pop RHS symbols, create a parent node, then use GOTO.
- Accept: parsing succeeds.

## Viva answer

> Canonical LR(1) uses exact item-specific lookaheads. It constructs every reachable item set with CLOSURE and GOTO, then uses ACTION and GOTO to drive shift-reduce parsing. It is stronger than SLR because reductions are not based only on FOLLOW sets.

---

# 8. Semantic analysis

Semantic actions execute during LR reductions using a semantic value stack parallel to the LR state stack.

Each semantic value may contain:

- Type
- Place
- Constant value
- Token
- Identifier list
- AST node
- Parentheses attributes

## Arithmetic

For:

```text
E → E + T
```

semantic translation creates a temporary:

```text
t = E1.place + T.place
```

The implementation emits TAC such as:

```text
ADD 2, 3 → #t1
ST #t1 → Global::x
```

Rules include:

- First assignment declares the variable.
- Expression type becomes the variable type.
- Reading an unassigned variable is an error.
- Constant division by zero is an error.

## Declarations

For:

```text
D → Type IdList ;
```

all identifiers in `IdList` are declared in the current scope.

Redeclaration in the same scope is rejected.

## Combined grammar

The combined grammar uses:

```text
ScopeOpen → ε
Stmt → ( ScopeOpen StmtList )
```

When `ScopeOpen` reduces, a new scope is pushed before `StmtList` is parsed.

When the block statement reduces, the scope is closed.

Scopes are named distinctly:

```text
Global
Block1
Block2
```

A variable is represented in TAC as:

```text
Global::x
Block1::x
```

This prevents shadowed variables from being confused.

The combined rules allow:

```text
int → float
```

but reject:

```text
float → int
```

## Balanced parentheses

The semantic attributes are:

- Pair count
- Maximum nesting depth

For:

```text
(()())()
```

the result is:

```text
Pairs = 4
Maximum depth = 2
```

## Viva answer

> Semantic actions are attached to LR reductions. Each production synthesizes attributes and may create an AST node, symbol-table entry, or TAC instruction. Because actions run at reduction time, they naturally follow bottom-up syntax recognition.

---

# 9. Optimisation

The optimizer works on TAC and repeats until the code stops changing.

## Constant folding

```text
#t1 = 2 + 3
```

becomes:

```text
#t1 = 5
```

Overflow and zero division are checked before folding.

## Constant propagation

```text
#t1 = 5
ST #t1, Global::x
```

allows later uses of `Global::x` to use `5` when valid.

## Copy propagation

```text
#t2 = Global::x
```

can be replaced with direct uses of `Global::x`.

## Algebraic simplification

Examples:

```text
x + 0 → x
x - 0 → x
x * 1 → x
x / 1 → x
0 + x → x
1 * x → x
```

## Common subexpression elimination

If the same expression is computed again without invalidating operands:

```text
x + y
x + y
```

the second computation can reuse the first result.

## Dead temporary removal

A temporary whose value is never used can be removed.

Stores to user variables are never removed.

When a variable is reassigned, old constant/copy facts are discarded.

## Fixed point

The optimizer repeats the passes because one optimization can expose another optimization.

## Viva answer

> The optimizer maintains facts about constants and copies, invalidates them on reassignment, applies local algebraic rules, tracks available expressions for CSE, and removes only unused generated temporaries. It repeats until the TAC reaches a fixed point.

---

# 10. Code generation

The code generator consumes optimized TAC, not the original TAC.

## Machine instructions

The generated instruction set includes:

```text
RES      reserve storage
LD       load a value
ST       store a value
ADD      addition
SUB      subtraction
MUL      multiplication
DIV      division
CVT      numeric conversion
ENTER    enter a nested scope
LEAVE    leave a nested scope
```

## Register descriptors

The implementation uses a small fixed register set:

```text
R0, R1, R2, R3
```

A register descriptor records:

```text
Register → current address/value
```

Example:

```text
R0 = Global::x
```

## Address descriptors

An address descriptor records where the current value of an address exists:

```text
Global::x → R0
```

When a variable receives a new value:

1. Store the new value.
2. Remove the old address entry from every other register.
3. Keep only the new current location.

On `LEAVE`, registers containing variables from that block are released and their descriptors are removed.

## Spilling

When all four registers are occupied, the generator selects a register to spill:

```text
ST R2, memory-address
```

Then the register can be reused.

The descriptor trace shows register allocation and spill operations.

## Type conversion

If an operation requires a different type, the generator emits:

```text
CVT R1, float
```

The semantic phase prevents invalid float-to-int assignments, but the simulator also checks conversions defensively.

## Declarations

Semantic symbols generate storage reservations:

```text
RES int, Global::a
RES float, Global::rate
```

## Parentheses and scopes

Nested blocks generate:

```text
ENTER Block1
...
LEAVE Block1
```

Balanced-parentheses ASTs generate properly nested `ENTER` and `LEAVE` instructions when they have no TAC statements.

## Viva answer

> Code generation uses four registers and descriptors to know where values live. If all registers are occupied, a value is spilled to memory. Every assignment updates descriptors so stale register aliases cannot remain. The simulator executes the generated instructions and reports runtime errors safely.

---

# 11. Simulator

The simulator maintains:

- Register values
- Memory values
- Declared types
- Runtime diagnostics

It checks:

- Division by zero
- Integer overflow
- Floating-point overflow
- Invalid float-to-int conversion
- Use of uninitialized registers

Final output displays only declared user variables, not internal temporaries.

Example:

```text
Global::x = 14
Global::y = 13
```

For a scoped program:

```text
Global::x = 6
Block1::x = 2.5
```

---

# 12. Error handling policy

The compiler is designed not to crash on user input.

Errors are reported with a phase and source position when available:

- Lexer: invalid character or malformed number
- LL(1): expected/found syntax error
- LR(1): expected/found syntax error or table conflict
- Semantic: undeclared variable, redeclaration, type error, unassigned read
- Code: runtime arithmetic or conversion error

A failed phase stops dependent later phases.

---

# 13. Useful viva questions and answers

## Why are both LL(1) and LR(1) implemented?

LL(1) demonstrates top-down predictive parsing. LR(1) demonstrates bottom-up shift-reduce parsing with item-specific lookaheads. Their acceptance results are compared for the supported grammar samples.

## Why must left recursion be removed for LL(1) but retained for LR(1)?

Predictive recursive expansion cannot handle left recursion. LR parsers naturally handle left-recursive grammar rules and often use them to express precedence and associativity.

## Why is canonical LR(1) different from SLR?

SLR uses FOLLOW sets for reductions. Canonical LR(1) stores a lookahead on every item, producing more precise decisions.

## Why is canonical LR(1) different from LALR?

LALR merges states with equal LR(0) cores. This implementation does not merge states, so it remains canonical LR(1).

## Why is the scope marker needed?

The opening parenthesis must create a scope before nested statements are parsed. An epsilon marker reduces at that exact point:

```text
ScopeOpen → ε
```

Its semantic action pushes the new scope before `StmtList` is processed.

## Why must descriptors be updated after every store?

If an address remains in two registers after reassignment, later code may read an obsolete value. The current value must have one authoritative descriptor location.

## What is the difference between an AST and a parse tree?

A parse tree contains grammar details such as helper nonterminals and punctuation. An AST removes unnecessary grammar structure and keeps meaningful operators, assignments, declarations, and blocks.

## Why are temporaries different from variables?

Temporaries are compiler-created values and may be removed when dead. User-variable stores represent observable program state and must be preserved.

## What does fixed point mean in optimization?

It means another complete optimization pass makes no additional change to the TAC.

## How are runtime errors handled?

The simulator catches invalid arithmetic and conversion cases, adds a diagnostic, and continues safely without crashing the application.

---

# 14. Suggested viva demonstration

1. Select Arithmetic grammar.
2. Load a valid example.
3. Show tokens and symbol table.
4. Show transformed LL grammar and FIRST/FOLLOW.
5. Show canonical LR(1) states with lookaheads.
6. Show semantic AST and TAC.
7. Show optimized TAC and rule changes.
8. Show assembly and descriptor trace.
9. Show simulator final values.
10. Load an invalid example and demonstrate the phase-specific error.
11. Select Combined grammar and demonstrate shadowing:

```text
int x;
x = 2;
( float x; x = 2.5; )
x = x + 1;
```

Expected final values:

```text
Global::x = 3
Block1::x = 2.5
```

For the current tested example with `x = 2 + 3`, the global result is `6` after the final `x = x + 1`.
