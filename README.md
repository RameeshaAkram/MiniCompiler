# MiniCompiler

A hand-built mini compiler implemented as a .NET 10 Windows Forms application for Compiler Construction coursework.

The project demonstrates the complete compiler pipeline without ANTLR, Lex, Yacc, parsing libraries, or hard-coded parse tables:

```text
Source Code
	↓
DFA Lexer
	↓
LL(1) Analysis
	↓
Canonical LR(1) Analysis
	↓
Syntax-Directed Semantic Analysis
	↓
Three-Address Code
	↓
Fixed-Point Optimisation
	↓
Register-Based Code Generation
	↓
Code Simulation
```

## Features

- Code-only Windows Forms UI; no designer controls
- Four selectable grammars:
  - Arithmetic expressions and assignments
  - Balanced parentheses
  - Declarations
  - Combined declarations, assignments, expressions, and nested scopes
- Hand-written DFA lexer with line, column, and offset diagnostics
- Automatic symbol table construction
- LL(1) grammar transformation:
  - Indirect and immediate left-recursion elimination
  - Left factoring
  - FIRST and FOLLOW sets
  - Predictive parsing table
  - Stack trace and parse tree
- Canonical LR(1), not SLR or LALR:
  - CLOSURE and GOTO
  - Canonical item-set collection
  - ACTION/GOTO tables
  - Shift-reduce parsing
  - Conflict reporting
- Syntax-directed semantic analysis during LR reductions
- AST, semantic symbol table, and three-address code
- Semantic checks for declarations, scopes, assignments, types, unassigned reads, and division by constant zero
- Fixed-point TAC optimisation:
  - Constant folding
  - Constant propagation
  - Copy propagation
  - Algebraic simplification
  - Common subexpression elimination
  - Dead temporary removal
- Register-based code generation with:
  - `LD`, `ST`, `ADD`, `SUB`, `MUL`, `DIV`
  - Explicit conversions
  - Register and address descriptors
  - Register spilling
  - Scope `ENTER` and `LEAVE`
- Safe simulator with final variable values and runtime diagnostics
- Responsive light-theme interface with phase status and error reporting

## Requirements

- Windows
- Visual Studio 2026 or VS Code
- .NET 10 SDK
- Windows Forms support

## Build and run

From the repository root:

```powershell
dotnet build .\WinFormsApp1.slnx
dotnet run --project .\WinFormsApp1\WinFormsApp1.csproj
```

The application targets `net10.0-windows`.

## Project structure

```text
WinFormsApp1/
├── Compiler/
│   ├── CodeGenerator.cs       # Assembly generation and simulator
│   ├── Lexer.cs               # Hand-written DFA lexer
│   ├── LlParser.cs            # Grammar model and LL(1) parser
│   ├── LrParser.cs            # Canonical LR(1) parser
│   ├── Optimizer.cs           # Fixed-point TAC optimisation
│   └── SemanticAnalyzer.cs    # AST, symbols, semantic actions, TAC
├── UI/
│   └── Form1.cs               # Code-created Windows Forms interface
├── Program.cs                 # Application entry point
└── WinFormsApp1.csproj        # .NET 10 project configuration
```

## Compiler phase behavior

Each phase is gated by the previous phase:

- Lexical errors stop parsing.
- Syntax errors stop semantic analysis.
- Semantic errors stop optimisation.
- Optimisation and code generation run only after all earlier phases pass.
- Runtime errors are displayed instead of crashing the application.

## Scope handling

Variables use qualified names to preserve shadowing:

```text
Global::x
Block1::x
```

A combined-grammar block uses an LR-reduced marker production to open its scope before nested statements are parsed. The generated code emits matching `ENTER` and `LEAVE` instructions.

## Example

For the combined grammar:

```text
int x;
x = 2;
( float x; x = 2.5; )
x = x + 1;
```

The simulator keeps the variables distinct:

```text
Global::x = 3
Block1::x = 2.5
```

## Documentation

See [`VivaGuide.md`](VivaGuide.md) for:

- A phase-by-phase explanation
- File responsibilities
- Algorithm summaries
- Viva questions and answers
- Suggested demonstration flow

## Academic scope

The implementation follows the compiler-construction concepts described in Aho, Lam, Sethi, and Ullman and in Louden. Algorithms are implemented directly for educational transparency; external parser generators and hard-coded parsing tables are intentionally not used.

## License

This project is intended for educational use. Add a project-specific license before redistributing it publicly.
