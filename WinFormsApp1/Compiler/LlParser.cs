namespace WinFormsApp1.Compiler;

public sealed record GrammarProduction(int Number, string Left, IReadOnlyList<string> Right)
{
    public override string ToString() => $"{Left} -> {(Right.Count == 0 ? "ε" : string.Join(' ', Right))}";
}

public sealed class ParseTreeNode
{
    public ParseTreeNode(string label) => Label = label;
    public string Label { get; set; }
    public List<ParseTreeNode> Children { get; } = [];
}

public sealed record LlTraceRow(int Step, string Stack, string Input, string Action);

public sealed record SyntaxDiagnostic(int Line, int Column, string Expected, string Found, string Message);

public sealed class LlParseResult
{
    public required GrammarDefinition OriginalGrammar { get; init; }
    public required GrammarDefinition TransformedGrammar { get; init; }
    public required LlTableResult Table { get; init; }
    public required List<LlTraceRow> Trace { get; init; }
    public required List<SyntaxDiagnostic> Errors { get; init; }
    public required ParseTreeNode Root { get; init; }
    public bool Accepted { get; set; }
}

public static class LlParser
{
    private sealed record StackEntry(string Symbol, ParseTreeNode? Node);

    public static LlParseResult Parse(GrammarDefinition original, IReadOnlyList<Token> tokens)
    {
        var transformed = GrammarTransformer.Transform(original);
        var table = LlAnalysis.BuildTable(transformed);
        var result = new LlParseResult
        {
            OriginalGrammar = original,
            TransformedGrammar = transformed,
            Table = table,
            Trace = [],
            Errors = [],
            Root = new ParseTreeNode(original.Start)
        };
        if (table.Conflicts.Count > 0)
        {
            result.Trace.Add(new LlTraceRow(0, "—", "—", "Parser not run: LL(1) conflicts detected."));
            return result;
        }

        var input = tokens.Count == 0 || tokens[^1].Kind != TokenKind.EndOfInput
            ? tokens.Concat([new Token(TokenKind.EndOfInput, "<EOF>", 1, 1, 0)]).ToList()
            : tokens.ToList();
        var stack = new Stack<StackEntry>();
        stack.Push(new StackEntry(LlAnalysis.EndMarker, null));
        stack.Push(new StackEntry(transformed.Start, result.Root));
        var position = 0;
        var step = 1;

        while (stack.Count > 0)
        {
            var top = stack.Peek();
            var current = input[Math.Min(position, input.Count - 1)];
            var currentTerminal = TerminalFor(current);
            var beforeStack = FormatStack(stack);
            var remainingInput = FormatInput(input, position);

            if (top.Symbol == LlAnalysis.EndMarker)
            {
                if (currentTerminal == LlAnalysis.EndMarker)
                {
                    stack.Pop();
                    result.Trace.Add(new LlTraceRow(step++, beforeStack, remainingInput, "accept"));
                    result.Accepted = true;
                }
                else
                {
                    AddError(result, current, LlAnalysis.EndMarker, currentTerminal, "end of input");
                }
                break;
            }

            if (!transformed.IsNonTerminal(top.Symbol))
            {
                if (top.Symbol == currentTerminal)
                {
                    stack.Pop();
                    if (top.Node is not null) top.Node.Label = $"{top.Symbol} ({current.Lexeme})";
                    position++;
                    result.Trace.Add(new LlTraceRow(step++, beforeStack, remainingInput, $"match {current.Lexeme}"));
                    continue;
                }

                AddError(result, current, top.Symbol, currentTerminal, top.Symbol);
                break;
            }

            if (!table.Entries.TryGetValue((top.Symbol, currentTerminal), out var productions) || productions.Count == 0)
            {
                var expected = table.Entries.Keys.Where(key => key.NonTerminal == top.Symbol).Select(key => key.Terminal)
                    .OrderBy(value => value, StringComparer.Ordinal).ToList();
                AddError(result, current, string.Join(", ", expected), currentTerminal, top.Symbol);
                break;
            }

            var production = productions[0];
            stack.Pop();
            var children = production.Right.Select(symbol => new ParseTreeNode(symbol)).ToList();
            if (children.Count == 0) top.Node?.Children.Add(new ParseTreeNode(LlAnalysis.Epsilon));
            else
            {
                top.Node?.Children.AddRange(children);
                for (var childIndex = children.Count - 1; childIndex >= 0; childIndex--)
                    stack.Push(new StackEntry(children[childIndex].Label, children[childIndex]));
            }
            result.Trace.Add(new LlTraceRow(step++, beforeStack, remainingInput, $"{production.Left} -> {FormatRight(production.Right)}"));
        }
        return result;
    }

    private static void AddError(LlParseResult result, Token token, string expected, string found, string context)
    {
        result.Errors.Add(new SyntaxDiagnostic(token.Line, token.Column, expected, found,
            $"In {context}, expected {expected} but found {found} ({token.Lexeme})."));
        result.Trace.Add(new LlTraceRow(result.Trace.Count + 1, "—", FormatInput([token], 0), "syntax error"));
    }

    public static string TerminalFor(Token token) => token.Kind switch
    {
        TokenKind.Identifier => "id",
        TokenKind.Number => "num",
        TokenKind.EndOfInput => LlAnalysis.EndMarker,
        _ => token.Lexeme
    };

    private static string FormatStack(IEnumerable<StackEntry> stack) => string.Join(" ", stack.Select(entry => entry.Symbol));

    private static string FormatInput(IReadOnlyList<Token> input, int position)
    {
        return string.Join(' ', input.Skip(position).Select(token => token.Lexeme));
    }

    private static string FormatRight(IReadOnlyList<string> right) => right.Count == 0 ? LlAnalysis.Epsilon : string.Join(' ', right);
}

public sealed class FirstFollowResult
{
    public required Dictionary<string, HashSet<string>> First { get; init; }
    public required Dictionary<string, HashSet<string>> Follow { get; init; }
    public required HashSet<string> Terminals { get; init; }
}

public sealed record TableConflict(string NonTerminal, string Terminal, IReadOnlyList<GrammarProduction> Productions);

public sealed class LlTableResult
{
    public required FirstFollowResult Sets { get; init; }
    public required Dictionary<(string NonTerminal, string Terminal), List<GrammarProduction>> Entries { get; init; }
    public required List<TableConflict> Conflicts { get; init; }
}

public static class LlAnalysis
{
    public const string Epsilon = "ε";
    public const string EndMarker = "$";

    public static FirstFollowResult ComputeFirstFollow(GrammarDefinition grammar)
    {
        var terminals = grammar.Productions.SelectMany(production => production.Right)
            .Where(symbol => !grammar.IsNonTerminal(symbol) && symbol != Epsilon).ToHashSet(StringComparer.Ordinal);
        terminals.Add(EndMarker);
        var first = grammar.NonTerminals.ToDictionary(name => name, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        var follow = grammar.NonTerminals.ToDictionary(name => name, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        follow[grammar.Start].Add(EndMarker);

        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var production in grammar.Productions)
            {
                var (symbols, nullable) = FirstOfSequence(production.Right, grammar, first);
                changed |= AddRange(first[production.Left], symbols);
                if (nullable) changed |= first[production.Left].Add(Epsilon);
            }
        }

        changed = true;
        while (changed)
        {
            changed = false;
            foreach (var production in grammar.Productions)
            {
                for (var index = 0; index < production.Right.Count; index++)
                {
                    var symbol = production.Right[index];
                    if (!grammar.IsNonTerminal(symbol)) continue;
                    var (symbols, nullable) = FirstOfSequence(production.Right.Skip(index + 1), grammar, first);
                    changed |= AddRange(follow[symbol], symbols.Where(value => value != Epsilon));
                    if (nullable) changed |= AddRange(follow[symbol], follow[production.Left]);
                }
            }
        }
        return new FirstFollowResult { First = first, Follow = follow, Terminals = terminals };
    }

    public static LlTableResult BuildTable(GrammarDefinition grammar)
    {
        var sets = ComputeFirstFollow(grammar);
        var entries = new Dictionary<(string NonTerminal, string Terminal), List<GrammarProduction>>();
        foreach (var production in grammar.Productions)
        {
            var (symbols, nullable) = FirstOfSequence(production.Right, grammar, sets.First);
            foreach (var terminal in symbols.Where(value => value != Epsilon))
                AddEntry(entries, production.Left, terminal, production);
            if (nullable)
            {
                foreach (var terminal in sets.Follow[production.Left])
                    AddEntry(entries, production.Left, terminal, production);
            }
        }

        var conflicts = entries.Where(pair => pair.Value.Count > 1)
            .Select(pair => new TableConflict(pair.Key.NonTerminal, pair.Key.Terminal, pair.Value)).ToList();
        return new LlTableResult { Sets = sets, Entries = entries, Conflicts = conflicts };
    }

    private static void AddEntry(Dictionary<(string NonTerminal, string Terminal), List<GrammarProduction>> entries,
        string nonTerminal, string terminal, GrammarProduction production)
    {
        var key = (nonTerminal, terminal);
        if (!entries.TryGetValue(key, out var productions)) entries[key] = productions = [];
        if (!productions.Contains(production)) productions.Add(production);
    }

    internal static (HashSet<string> Symbols, bool Nullable) FirstOfSequence(IEnumerable<string> sequence,
        GrammarDefinition grammar, IReadOnlyDictionary<string, HashSet<string>> first)
    {
        var symbols = new HashSet<string>(StringComparer.Ordinal);
        var nullable = true;
        foreach (var symbol in sequence)
        {
            if (symbol == Epsilon) continue;
            if (!grammar.IsNonTerminal(symbol))
            {
                symbols.Add(symbol);
                nullable = false;
                break;
            }
            symbols.UnionWith(first[symbol].Where(value => value != Epsilon));
            if (!first[symbol].Contains(Epsilon))
            {
                nullable = false;
                break;
            }
        }
        return (symbols, nullable);
    }

    private static bool AddRange(HashSet<string> target, IEnumerable<string> values)
    {
        var changed = false;
        foreach (var value in values) changed |= target.Add(value);
        return changed;
    }
}

public static class GrammarTransformer
{
    public static GrammarDefinition Transform(GrammarDefinition original)
    {
        var alternatives = original.NonTerminals.ToDictionary(
            name => name,
            name => original.Productions.Where(production => production.Left == name)
                .Select(production => production.Right.ToList()).ToList(), StringComparer.Ordinal);
        var order = original.NonTerminals.ToList();

        for (var i = 0; i < order.Count; i++)
        {
            var current = order[i];
            for (var j = 0; j < i; j++)
            {
                var previous = order[j];
                var expanded = new List<List<string>>();
                foreach (var right in alternatives[current])
                {
                    if (right.Count > 0 && right[0] == previous)
                    {
                        foreach (var previousRight in alternatives[previous])
                            expanded.Add(previousRight.Concat(right.Skip(1)).ToList());
                    }
                    else
                    {
                        expanded.Add(right);
                    }
                }
                alternatives[current] = expanded;
            }

            var recursive = alternatives[current].Where(right => right.Count > 0 && right[0] == current).ToList();
            if (recursive.Count == 0) continue;

            var prime = CreateUniqueName(current + "'", alternatives.Keys);
            var nonRecursive = alternatives[current].Where(right => right.Count == 0 || right[0] != current).ToList();
            alternatives[current] = nonRecursive.Select(right => right.Concat([prime]).ToList()).ToList();
            alternatives[prime] = recursive.Select(right => right.Skip(1).Concat([prime]).ToList()).ToList();
            alternatives[prime].Add([]);
            order.Add(prime);
        }

        for (var i = 0; i < order.Count; i++)
        {
            var current = order[i];
            while (TryFactor(alternatives, order, current)) { }
        }

        var productions = new List<GrammarProduction>();
        var number = 1;
        foreach (var left in order)
        {
            foreach (var right in alternatives[left])
                productions.Add(new GrammarProduction(number++, left, right));
        }
        return new GrammarDefinition(original.Name, original.Start, productions);
    }

    private static bool TryFactor(Dictionary<string, List<List<string>>> alternatives, List<string> order, string left)
    {
        var choices = alternatives[left];
        List<string>? bestPrefix = null;
        for (var i = 0; i < choices.Count; i++)
        {
            for (var j = i + 1; j < choices.Count; j++)
            {
                var prefix = CommonPrefix(choices[i], choices[j]);
                if (prefix.Count > 0 && (bestPrefix is null || prefix.Count > bestPrefix.Count)) bestPrefix = prefix;
            }
        }
        if (bestPrefix is null) return false;

        var factor = CreateUniqueName(left + "_fact", alternatives.Keys);
        var matching = choices.Where(choice => StartsWith(choice, bestPrefix)).ToList();
        alternatives[left] = choices.Where(choice => !StartsWith(choice, bestPrefix)).ToList();
        alternatives[left].Add(bestPrefix.Concat([factor]).ToList());
        alternatives[factor] = matching.Select(choice => choice.Skip(bestPrefix.Count).ToList()).ToList();
        order.Add(factor);
        return true;
    }

    private static List<string> CommonPrefix(IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        var length = 0;
        while (length < first.Count && length < second.Count && first[length] == second[length]) length++;
        return first.Take(length).ToList();
    }

    private static bool StartsWith(IReadOnlyList<string> value, IReadOnlyList<string> prefix)
    {
        return value.Count >= prefix.Count && prefix.Select((symbol, index) => value[index] == symbol).All(equal => equal);
    }

    private static string CreateUniqueName(string candidate, ICollection<string> used)
    {
        var name = candidate;
        var suffix = 1;
        while (used.Contains(name)) name = candidate + suffix++;
        return name;
    }
}

public sealed class GrammarDefinition
{
    public GrammarDefinition(string name, string start, IEnumerable<GrammarProduction> productions)
    {
        Name = name;
        Start = start;
        Productions = productions.ToList();
        NonTerminals = Productions.Select(production => production.Left).Distinct(StringComparer.Ordinal).ToList();
    }

    public string Name { get; }
    public string Start { get; }
    public List<GrammarProduction> Productions { get; }
    public IReadOnlyList<string> NonTerminals { get; }

    public bool IsNonTerminal(string symbol) => NonTerminals.Contains(symbol, StringComparer.Ordinal);

    public string Format()
    {
        return string.Join(Environment.NewLine, Productions.GroupBy(production => production.Left).Select(group =>
            $"{group.Key} -> {string.Join(" | ", group.Select(production => production.Right.Count == 0 ? "ε" : string.Join(' ', production.Right)))}"));
    }
}

public static class GrammarCatalog
{
    public static GrammarDefinition Get(int index) => index switch
    {
        0 => Arithmetic(),
        1 => BalancedParentheses(),
        2 => Declarations(),
        3 => Combined(),
        _ => Arithmetic()
    };

    private static GrammarDefinition Arithmetic() => Create("Arithmetic", "P",
        P("P", "AList"),
        P("AList", "AList", "A"), P("AList", "A"),
        P("A", "id", "=", "E", ";"),
        P("E", "E", "+", "T"), P("E", "E", "-", "T"), P("E", "T"),
        P("T", "T", "*", "F"), P("T", "T", "/", "F"), P("T", "F"),
        P("F", "(", "E", ")"), P("F", "id"), P("F", "num"));

    private static GrammarDefinition BalancedParentheses() => Create("Balanced parentheses", "S",
        P("S", "(", "S", ")", "S"), P("S"));

    private static GrammarDefinition Declarations() => Create("Declarations", "P",
        P("P", "DList"),
        P("DList", "DList", "D"), P("DList", "D"),
        P("D", "Type", "IdList", ";"),
        P("Type", "int"), P("Type", "float"),
        P("IdList", "IdList", ",", "id"), P("IdList", "id"));

    private static GrammarDefinition Combined() => Create("Combined", "P",
        P("P", "StmtList"),
        P("StmtList", "StmtList", "Stmt"), P("StmtList"),
        P("Stmt", "D"), P("Stmt", "A"), P("Stmt", "(", "ScopeOpen", "StmtList", ")"),
        P("ScopeOpen"),
        P("D", "Type", "IdList", ";"),
        P("Type", "int"), P("Type", "float"),
        P("IdList", "IdList", ",", "id"), P("IdList", "id"),
        P("A", "id", "=", "E", ";"),
        P("E", "E", "+", "T"), P("E", "E", "-", "T"), P("E", "T"),
        P("T", "T", "*", "F"), P("T", "T", "/", "F"), P("T", "F"),
        P("F", "(", "E", ")"), P("F", "id"), P("F", "num"));

    private static GrammarDefinition Create(string name, string start, params (string Left, string[] Right)[] definitions)
    {
        var productions = definitions.Select((definition, index) => new GrammarProduction(index + 1, definition.Left, definition.Right)).ToList();
        return new GrammarDefinition(name, start, productions);
    }

    private static (string Left, string[] Right) Production(string left, params string[] right) => (left, right);

    private static (string Left, string[] Right) P(string left, params string[] right) => Production(left, right);

}
