namespace WinFormsApp1.Compiler;

public sealed class SemanticValue
{
    public string Symbol { get; init; } = string.Empty;
    public Token? Token { get; init; }
    public AstNode? Ast { get; set; }
    public string? Type { get; set; }
    public string? Place { get; set; }
    public bool IsConstant { get; set; }
    public double ConstantValue { get; set; }
    public List<SemanticName> Names { get; } = [];
    public int PairCount { get; set; }
    public int MaxDepth { get; set; }
    public bool OpensScope { get; set; }

    public static SemanticValue FromToken(Token token) => new()
    {
        Symbol = LlParser.TerminalFor(token),
        Token = token,
        Type = token.Kind == TokenKind.Number && token.Lexeme.Contains('.') ? "float" :
            token.Kind == TokenKind.Number ? "int" : null,
        Place = token.Kind is TokenKind.Identifier or TokenKind.Number ? token.Lexeme : null,
        IsConstant = token.Kind == TokenKind.Number,
        ConstantValue = token.Kind == TokenKind.Number && double.TryParse(token.Lexeme, out var value) ? value : 0
    };

    public static SemanticValue Empty(string symbol) => new() { Symbol = symbol };
}

public sealed record SemanticName(string Name, Token Token);

public sealed class AstNode
{
    public AstNode(string label) => Label = label;
    public string Label { get; }
    public List<AstNode> Children { get; } = [];
}

public sealed record SemanticSymbol(string Name, string Type, string Scope, int Line, int Offset);
public sealed record SemanticDiagnostic(int Line, int Column, string Message);
public sealed record ThreeAddressInstruction(int Number, string Operation, string Argument1, string Argument2, string Result, string Type = "int");
public sealed record SemanticTraceRow(int Step, string Production, string Attributes);

public sealed class SemanticResult
{
    public List<SemanticSymbol> Symbols { get; } = [];
    public List<SemanticDiagnostic> Errors { get; } = [];
    public List<ThreeAddressInstruction> Instructions { get; } = [];
    public List<SemanticTraceRow> Trace { get; } = [];
    public List<string> TranslationRules { get; } = [];
    public AstNode? Root { get; set; }
    public int PairCount { get; set; }
    public int MaximumDepth { get; set; }
    public bool Succeeded => Errors.Count == 0;
}

public interface ILrSemanticActions
{
    SemanticValue Reduce(LrProduction production, IReadOnlyList<SemanticValue> children);
    void Accept(SemanticValue value);
}

public sealed class SemanticAnalyzer : ILrSemanticActions
{
    private sealed class Scope
    {
        public Scope(string name) => Name = name;
        public string Name { get; }
        public List<SemanticSymbol> Symbols { get; } = [];
    }

    private readonly string grammarName;
    private readonly List<Scope> scopes = [new Scope("Global")];
    private readonly List<SemanticSymbol> allSymbols = [];
    private readonly HashSet<string> assigned = new(StringComparer.Ordinal);
    private int nextScope = 1;
    private int nextTemporary = 1;
    private int traceStep = 1;

    public SemanticAnalyzer(string grammarName)
    {
        this.grammarName = grammarName;
        Result.TranslationRules.AddRange([
            "Shift terminals to synthesized attributes.",
            "E -> E op T: E.place = newtemp(); emit(E.place = E1.place op T.place).",
            "A -> id = E ;: check declaration/use rules, then emit(ST E.place, id).",
            "D -> Type IdList ;: declare every identifier in the current scope.",
            "ScopeOpen -> ε: push a new block scope before reducing StmtList."
        ]);
    }

    public SemanticResult Result { get; } = new();

    public SemanticValue Reduce(LrProduction production, IReadOnlyList<SemanticValue> children)
    {
        var value = new SemanticValue { Symbol = production.Left };
        var rule = production.ToString();
        var result = grammarName switch
        {
            "Balanced parentheses" => ReduceParentheses(production, children, value),
            "Declarations" => ReduceDeclarations(production, children, value),
            "Combined" => ReduceCombined(production, children, value),
            _ => ReduceArithmetic(production, children, value)
        };
        Result.Trace.Add(new SemanticTraceRow(traceStep++, rule, Describe(result)));
        return result;
    }

    public void Accept(SemanticValue value)
    {
        Result.Root ??= value.Ast;
        Result.PairCount = value.PairCount;
        Result.MaximumDepth = value.MaxDepth;
        Result.Symbols.Clear();
        Result.Symbols.AddRange(allSymbols);
    }

    private SemanticValue ReduceArithmetic(LrProduction production, IReadOnlyList<SemanticValue> children, SemanticValue value)
    {
        if (production.Left == "P")
        {
            value.Ast = Node("Program", children.Select(child => child.Ast));
            return value;
        }
        if (production.Left == "AList")
        {
            value.Ast = ListNode("Assignments", children);
            return value;
        }
        if (production.Left == "A" && children.Count == 4)
        {
            var name = children[0].Token?.Lexeme ?? string.Empty;
            var expression = children[2];
            var symbol = Lookup(name);
            if (symbol is null)
            {
                symbol = Declare(name, expression.Type ?? "int", children[0].Token!);
                if (symbol is not null) symbol = Assign(symbol, children[0].Token!);
            }
            else Assign(symbol, children[0].Token!);
            Emit("ST", expression.Place ?? "", "", symbol is null ? name : Qualified(symbol));
            value.Type = symbol?.Type ?? expression.Type;
            value.Ast = new AstNode("Assign") { Children = { new AstNode(name), expression.Ast ?? new AstNode("?" ) } };
            return value;
        }
        return ReduceExpression(production, children, value);
    }

    private SemanticValue ReduceDeclarations(LrProduction production, IReadOnlyList<SemanticValue> children, SemanticValue value)
    {
        if (production.Left == "P" || production.Left == "DList")
        {
            value.Ast = ListNode(production.Left == "P" ? "Program" : "Declarations", children);
            return value;
        }
        if (production.Left == "Type")
        {
            value.Type = children[0].Token?.Lexeme;
            value.Ast = new AstNode(value.Type ?? "Type");
            return value;
        }
        if (production.Left == "IdList")
        {
            CopyNames(value, children);
            value.Ast = ListNode("Identifiers", children);
            return value;
        }
        if (production.Left == "D")
        {
            var type = children[0].Type ?? "int";
            foreach (var name in children[1].Names) Declare(name.Name, type, name.Token);
            value.Ast = new AstNode($"Declaration ({type})");
            foreach (var name in children[1].Names) value.Ast.Children.Add(new AstNode(name.Name));
            return value;
        }
        return value;
    }

    private SemanticValue ReduceCombined(LrProduction production, IReadOnlyList<SemanticValue> children, SemanticValue value)
    {
        if (production.Left == "ScopeOpen")
        {
            var scopeName = $"Block{nextScope++}";
            scopes.Add(new Scope(scopeName));
            Emit("ENTER", "", "", scopeName);
            value.OpensScope = true;
            value.Ast = new AstNode("ScopeOpen");
            return value;
        }
        if (production.Left == "P" || production.Left == "StmtList")
        {
            value.Ast = ListNode(production.Left == "P" ? "Program" : "Statements", children);
            return value;
        }
        if (production.Left == "Type")
        {
            value.Type = children[0].Token?.Lexeme;
            value.Ast = new AstNode(value.Type ?? "Type");
            return value;
        }
        if (production.Left == "IdList")
        {
            CopyNames(value, children);
            value.Ast = ListNode("Identifiers", children);
            return value;
        }
        if (production.Left == "D")
        {
            var type = children[0].Type ?? "int";
            foreach (var name in children[1].Names) Declare(name.Name, type, name.Token);
            value.Ast = new AstNode($"Declaration ({type})");
            foreach (var name in children[1].Names) value.Ast.Children.Add(new AstNode(name.Name));
            return value;
        }
        if (production.Left == "A" && children.Count == 4)
        {
            var name = children[0].Token?.Lexeme ?? string.Empty;
            var target = Lookup(name);
            var expression = children[2];
            if (target is null)
                Error(children[0].Token, $"Variable '{name}' must be declared before use.");
            else
            {
                if (target.Type == "int" && expression.Type == "float")
                    Error(children[0].Token, $"Cannot assign float expression to int variable '{name}'.");
                Assign(target, children[0].Token!);
            }
            Emit("ST", expression.Place ?? "", "", target is null ? name : Qualified(target), target?.Type ?? expression.Type ?? "int");
            value.Type = target?.Type ?? expression.Type;
            value.Ast = new AstNode("Assign") { Children = { new AstNode(name), expression.Ast ?? new AstNode("?") } };
            return value;
        }
        if (production.Left == "Stmt" && children.Count == 4)
        {
            Emit("LEAVE", "", "", scopes[^1].Name);
            ExitScope();
            value.Ast = new AstNode("Block");
            var statements = children[2].Ast;
            if (statements is not null) value.Ast.Children.Add(statements);
            return value;
        }
        if (production.Left == "Stmt")
        {
            value.Ast = children.FirstOrDefault(child => child.Ast is not null)?.Ast;
            return value;
        }
        return ReduceExpression(production, children, value);
    }

    private SemanticValue ReduceParentheses(LrProduction production, IReadOnlyList<SemanticValue> children, SemanticValue value)
    {
        if (production.Right.Count == 0)
        {
            value.Ast = new AstNode("ε");
            return value;
        }
        value.PairCount = 1 + children[1].PairCount + children[3].PairCount;
        value.MaxDepth = Math.Max(1 + children[1].MaxDepth, children[3].MaxDepth);
        value.Ast = new AstNode("Pair");
        var inside = children[1].Ast;
        if (inside is not null) value.Ast.Children.Add(inside);
        var following = children[3].Ast;
        if (following is not null && following.Label != "ε") value.Ast.Children.Add(following);
        return value;
    }

    private SemanticValue ReduceExpression(LrProduction production, IReadOnlyList<SemanticValue> children, SemanticValue value)
    {
        if (production.Left is not ("E" or "T" or "F")) return value;
        if (production.Left == "F" && production.Right.Count == 1 && production.Right[0] == "id")
        {
            var token = children[0].Token;
            var symbol = token is null ? null : Lookup(token.Lexeme);
            if (symbol is null || !assigned.Contains(SymbolKey(symbol)))
                Error(token, $"Variable '{token?.Lexeme}' is read before it is assigned.");
            value.Type = symbol?.Type ?? "int";
            value.Place = symbol is null ? token?.Lexeme : Qualified(symbol);
            value.Ast = new AstNode(token?.Lexeme ?? "id");
            return value;
        }
        if (production.Left == "F" && production.Right.Count == 1 && production.Right[0] == "num")
        {
            value.Type = children[0].Type;
            value.Place = children[0].Place;
            value.IsConstant = true;
            value.ConstantValue = children[0].ConstantValue;
            value.Ast = new AstNode(children[0].Token?.Lexeme ?? "num");
            return value;
        }
        if (production.Right.Count == 1)
        {
            var child = children[0];
            value.Type = child.Type;
            value.Place = child.Place;
            value.IsConstant = child.IsConstant;
            value.ConstantValue = child.ConstantValue;
            value.Ast = child.Ast;
            return value;
        }
        if (production.Left == "F" && production.Right[0] == "(")
        {
            value.Type = children[1].Type;
            value.Place = children[1].Place;
            value.IsConstant = children[1].IsConstant;
            value.ConstantValue = children[1].ConstantValue;
            value.Ast = children[1].Ast;
            return value;
        }
        if (production.Right.Count == 3 && production.Right[1] is "+" or "-" or "*" or "/")
        {
            var left = children[0];
            var right = children[2];
            var op = production.Right[1];
            if (op == "/" && right.IsConstant && right.ConstantValue == 0)
                Error(children[2].Token, "Division by constant zero is not allowed.");
            value.Type = left.Type == "float" || right.Type == "float" ? "float" : "int";
            value.Place = NewTemporary();
            value.IsConstant = left.IsConstant && right.IsConstant && !(op == "/" && right.ConstantValue == 0);
            if (value.IsConstant) value.ConstantValue = Calculate(left.ConstantValue, right.ConstantValue, op);
            value.Ast = new AstNode(op) { Children = { left.Ast ?? new AstNode("?"), right.Ast ?? new AstNode("?") } };
            Emit(op switch { "+" => "ADD", "-" => "SUB", "*" => "MUL", _ => "DIV" }, left.Place ?? "", right.Place ?? "", value.Place, value.Type ?? "int");
            return value;
        }
        return value;
    }

    private static double Calculate(double left, double right, string op) => op switch
    {
        "+" => left + right,
        "-" => left - right,
        "*" => left * right,
        "/" => left / right,
        _ => 0
    };

    private void CopyNames(SemanticValue target, IReadOnlyList<SemanticValue> children)
    {
        foreach (var child in children)
        {
            target.Names.AddRange(child.Names);
            if (child.Token?.Kind == TokenKind.Identifier) target.Names.Add(new SemanticName(child.Token.Lexeme, child.Token));
        }
    }

    private SemanticSymbol? Declare(string name, string type, Token token)
    {
        var scope = scopes[^1];
        if (scope.Symbols.Any(symbol => symbol.Name == name))
        {
            Error(token, $"Redeclaration of '{name}' in scope '{scope.Name}'.");
            return scope.Symbols.First(symbol => symbol.Name == name);
        }
        var symbol = new SemanticSymbol(name, type, scope.Name, token.Line, token.Offset);
        scope.Symbols.Add(symbol);
        allSymbols.Add(symbol);
        return symbol;
    }

    private SemanticSymbol? Lookup(string name) => scopes.AsEnumerable().Reverse()
        .SelectMany(scope => scope.Symbols).FirstOrDefault(symbol => symbol.Name == name);

    private SemanticSymbol? Assign(SemanticSymbol symbol, Token token)
    {
        assigned.Add(SymbolKey(symbol));
        return symbol;
    }

    private static string SymbolKey(SemanticSymbol symbol) => $"{symbol.Scope}\u001f{symbol.Name}";

    private void ExitScope()
    {
        if (scopes.Count > 1) scopes.RemoveAt(scopes.Count - 1);
    }

    private string NewTemporary() => $"#t{nextTemporary++}";

    private static string Qualified(SemanticSymbol symbol) => $"{symbol.Scope}::{symbol.Name}";

    private void Emit(string operation, string argument1, string argument2, string result, string type = "int")
    {
        Result.Instructions.Add(new ThreeAddressInstruction(Result.Instructions.Count + 1, operation, argument1, argument2, result, type));
    }

    private void Error(Token? token, string message)
    {
        Result.Errors.Add(new SemanticDiagnostic(token?.Line ?? 0, token?.Column ?? 0, message));
    }

    private static AstNode ListNode(string label, IEnumerable<SemanticValue> children)
    {
        var node = new AstNode(label);
        foreach (var child in children)
            if (child.Ast is not null && child.Ast.Label != "ε") node.Children.Add(child.Ast);
        return node;
    }

    private static AstNode Node(string label, IEnumerable<AstNode?> children)
    {
        var node = new AstNode(label);
        foreach (var child in children)
            if (child is not null) node.Children.Add(child);
        return node;
    }

    private static string Describe(SemanticValue value)
    {
        var attributes = new List<string>();
        if (value.Type is not null) attributes.Add($"type={value.Type}");
        if (value.Place is not null) attributes.Add($"place={value.Place}");
        if (value.Names.Count > 0) attributes.Add($"names={string.Join(',', value.Names.Select(name => name.Name))}");
        if (value.PairCount > 0) attributes.Add($"pairs={value.PairCount}, depth={value.MaxDepth}");
        return string.Join("; ", attributes);
    }
}
