namespace WinFormsApp1.Compiler;

public sealed record LrProduction(int Number, string Left, IReadOnlyList<string> Right)
{
    public override string ToString() => $"{Left} -> {(Right.Count == 0 ? "ε" : string.Join(' ', Right))}";
}

public sealed record LrItem(int ProductionNumber, int Dot, string Lookahead);

public sealed class LrState
{
    public LrState(int number, IEnumerable<LrItem> items)
    {
        Number = number;
        Items = items.OrderBy(item => item.ProductionNumber).ThenBy(item => item.Dot).ThenBy(item => item.Lookahead, StringComparer.Ordinal).ToList();
    }

    public int Number { get; }
    public IReadOnlyList<LrItem> Items { get; }
}

public enum LrActionKind
{
    Shift,
    Reduce,
    Accept
}

public sealed record LrAction(LrActionKind Kind, int TargetState = -1, int ProductionNumber = -1)
{
    public override string ToString() => Kind switch
    {
        LrActionKind.Shift => $"s{TargetState}",
        LrActionKind.Reduce => $"r{ProductionNumber}",
        _ => "acc"
    };
}

public sealed record LrConflict(int State, string Terminal, IReadOnlyList<LrAction> Actions, string Type);

public sealed record LrTransition(int FromState, int ToState, string Symbol);

public sealed class LrBuildResult
{
    public required string AugmentedStart { get; init; }
    public required List<LrProduction> Productions { get; init; }
    public required List<LrState> States { get; init; }
    public required Dictionary<(int State, string Symbol), int> Gotos { get; init; }
    public required List<LrTransition> Transitions { get; init; }
    public required Dictionary<(int State, string Terminal), LrAction> Actions { get; init; }
    public required List<LrConflict> Conflicts { get; init; }
    public required HashSet<string> Terminals { get; init; }
    public required HashSet<string> NonTerminals { get; init; }
}

public sealed class LrParseResult
{
    public required LrBuildResult Build { get; init; }
    public required List<LlTraceRow> Trace { get; init; }
    public required List<SyntaxDiagnostic> Errors { get; init; }
    public required ParseTreeNode Root { get; set; }
    public bool Accepted { get; set; }
}

public static class LrParser
{
    private const string EndMarker = "$";

    public static LrParseResult Parse(GrammarDefinition grammar, IReadOnlyList<Token> tokens,
        ILrSemanticActions? semanticActions = null)
    {
        var build = Build(grammar);
        var result = new LrParseResult
        {
            Build = build,
            Trace = [],
            Errors = [],
            Root = new ParseTreeNode(grammar.Start)
        };
        if (build.Conflicts.Count > 0)
        {
            result.Trace.Add(new LlTraceRow(0, "—", "—", "Parser not run: LR(1) conflicts detected."));
            return result;
        }

        var input = tokens.Count == 0 || tokens[tokens.Count - 1].Kind != TokenKind.EndOfInput
            ? tokens.Concat([new Token(TokenKind.EndOfInput, "<EOF>", 1, 1, 0)]).ToList()
            : tokens.ToList();
        var states = new List<int> { 0 };
        var symbols = new List<string>();
        var nodes = new List<ParseTreeNode>();
        var semanticValues = new List<SemanticValue>();
        var position = 0;
        var step = 1;

        while (position < input.Count)
        {
            var current = input[position];
            var terminal = LlParser.TerminalFor(current);
            var state = states[^1];
            var beforeStack = FormatStack(states, symbols);
            var remainingInput = string.Join(' ', input.Skip(position).Select(token => token.Lexeme));
            if (!build.Actions.TryGetValue((state, terminal), out var action))
            {
                var expected = build.Actions.Keys.Where(key => key.State == state)
                    .Select(key => key.Terminal).OrderBy(value => value, StringComparer.Ordinal).ToList();
                result.Errors.Add(new SyntaxDiagnostic(current.Line, current.Column, string.Join(", ", expected), terminal,
                    $"State {state}: expected {string.Join(", ", expected)} but found {terminal} ({current.Lexeme})."));
                result.Trace.Add(new LlTraceRow(step, beforeStack, remainingInput, "syntax error"));
                break;
            }

            if (action.Kind == LrActionKind.Shift)
            {
                states.Add(action.TargetState);
                symbols.Add(terminal);
                nodes.Add(new ParseTreeNode($"{terminal} ({current.Lexeme})"));
                semanticValues.Add(SemanticValue.FromToken(current));
                position++;
                result.Trace.Add(new LlTraceRow(step++, beforeStack, remainingInput, action.ToString()));
                continue;
            }

            if (action.Kind == LrActionKind.Reduce)
            {
                var production = build.Productions.Single(item => item.Number == action.ProductionNumber);
                var children = new List<ParseTreeNode>();
                var childValues = new List<SemanticValue>();
                for (var index = 0; index < production.Right.Count; index++)
                {
                    states.RemoveAt(states.Count - 1);
                    symbols.RemoveAt(symbols.Count - 1);
                    children.Add(nodes[^1]);
                    nodes.RemoveAt(nodes.Count - 1);
                    childValues.Add(semanticValues[^1]);
                    semanticValues.RemoveAt(semanticValues.Count - 1);
                }
                children.Reverse();
                childValues.Reverse();
                var parent = new ParseTreeNode(production.Left);
                if (children.Count == 0) parent.Children.Add(new ParseTreeNode(LlAnalysis.Epsilon));
                else parent.Children.AddRange(children);
                if (!build.Gotos.TryGetValue((states[^1], production.Left), out var gotoState))
                {
                    result.Errors.Add(new SyntaxDiagnostic(current.Line, current.Column, production.Left, terminal,
                        $"Missing GOTO after reducing {production}."));
                    result.Trace.Add(new LlTraceRow(step, beforeStack, remainingInput, "internal parser error"));
                    break;
                }
                states.Add(gotoState);
                symbols.Add(production.Left);
                nodes.Add(parent);
                semanticValues.Add(semanticActions?.Reduce(production, childValues)
                    ?? SemanticValue.Empty(production.Left));
                result.Trace.Add(new LlTraceRow(step++, beforeStack, remainingInput, $"{action}: {production}"));
                continue;
            }

            result.Accepted = true;
            semanticActions?.Accept(semanticValues.Count > 0 ? semanticValues[^1] : SemanticValue.Empty(build.AugmentedStart));
            if (nodes.Count == 1) result.Root = nodes[0];
            result.Trace.Add(new LlTraceRow(step, beforeStack, remainingInput, "accept"));
            break;
        }
        return result;
    }

    public static LrBuildResult Build(GrammarDefinition grammar)
    {
        var augmentedStart = CreateAugmentedStart(grammar);
        var productions = new List<LrProduction> { new(0, augmentedStart, [grammar.Start]) };
        productions.AddRange(grammar.Productions.Select(production => new LrProduction(production.Number, production.Left, production.Right)));
        var nonTerminals = productions.Select(production => production.Left).ToHashSet(StringComparer.Ordinal);
        var terminals = productions.SelectMany(production => production.Right)
            .Where(symbol => !nonTerminals.Contains(symbol)).ToHashSet(StringComparer.Ordinal);
        terminals.Add(EndMarker);
        var grammarForFirst = new GrammarDefinition(grammar.Name, augmentedStart,
            productions.Select(production => new GrammarProduction(production.Number, production.Left, production.Right)));
        var firstFollow = LlAnalysis.ComputeFirstFollow(grammarForFirst);
        var initial = Closure([new LrItem(0, 0, EndMarker)], productions, nonTerminals, firstFollow.First, grammarForFirst);
        var states = new List<LrState> { new(0, initial) };
        var stateKeys = new Dictionary<string, int>(StringComparer.Ordinal) { [StateKey(initial)] = 0 };
        var gotos = new Dictionary<(int State, string Symbol), int>();
        for (var stateIndex = 0; stateIndex < states.Count; stateIndex++)
        {
            var state = states[stateIndex];
            var symbols = state.Items.Select(item => SymbolAfterDot(item, productions))
                .Where(symbol => symbol is not null).Select(symbol => symbol!).Distinct(StringComparer.Ordinal).OrderBy(symbol => symbol, StringComparer.Ordinal);
            foreach (var symbol in symbols)
            {
                var destinationItems = Goto(state.Items, symbol, productions, nonTerminals, firstFollow.First, grammarForFirst);
                if (destinationItems.Count == 0) continue;
                var key = StateKey(destinationItems);
                if (!stateKeys.TryGetValue(key, out var destination))
                {
                    destination = states.Count;
                    stateKeys[key] = destination;
                    states.Add(new LrState(destination, destinationItems));
                }
                gotos[(stateIndex, symbol)] = destination;
            }
        }

        var actions = new Dictionary<(int State, string Terminal), LrAction>();
        var candidates = new Dictionary<(int State, string Terminal), List<LrAction>>();
        for (var stateIndex = 0; stateIndex < states.Count; stateIndex++)
        {
            foreach (var item in states[stateIndex].Items)
            {
                var production = productions.Single(value => value.Number == item.ProductionNumber);
                if (item.Dot < production.Right.Count)
                {
                    var symbol = production.Right[item.Dot];
                    if (!terminals.Contains(symbol) || !gotos.TryGetValue((stateIndex, symbol), out var destination)) continue;
                    AddCandidate(candidates, (stateIndex, symbol), new LrAction(LrActionKind.Shift, destination));
                }
                else if (production.Left == augmentedStart && item.Lookahead == EndMarker)
                {
                    AddCandidate(candidates, (stateIndex, EndMarker), new LrAction(LrActionKind.Accept));
                }
                else
                {
                    AddCandidate(candidates, (stateIndex, item.Lookahead), new LrAction(LrActionKind.Reduce, ProductionNumber: production.Number));
                }
            }
        }

        var conflicts = new List<LrConflict>();
        foreach (var candidate in candidates)
        {
            actions[candidate.Key] = candidate.Value[0];
            if (candidate.Value.Count > 1)
            {
                var hasShift = candidate.Value.Any(action => action.Kind == LrActionKind.Shift);
                var type = hasShift ? "shift/reduce" : "reduce/reduce";
                conflicts.Add(new LrConflict(candidate.Key.State, candidate.Key.Terminal, candidate.Value, type));
            }
        }
        return new LrBuildResult
        {
            AugmentedStart = augmentedStart,
            Productions = productions,
            States = states,
            Gotos = gotos,
            Transitions = gotos.Select(entry => new LrTransition(entry.Key.State, entry.Value, entry.Key.Symbol)).ToList(),
            Actions = actions,
            Conflicts = conflicts,
            Terminals = terminals,
            NonTerminals = nonTerminals
        };
    }

    private static HashSet<LrItem> Closure(IEnumerable<LrItem> seed, IReadOnlyList<LrProduction> productions,
        IReadOnlySet<string> nonTerminals, IReadOnlyDictionary<string, HashSet<string>> first, GrammarDefinition grammar)
    {
        var result = seed.ToHashSet();
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var item in result.ToList())
            {
                var production = productions.Single(value => value.Number == item.ProductionNumber);
                if (item.Dot >= production.Right.Count) continue;
                var next = production.Right[item.Dot];
                if (!nonTerminals.Contains(next)) continue;
                var suffix = production.Right.Skip(item.Dot + 1).Concat([item.Lookahead]);
                var lookaheads = LlAnalysis.FirstOfSequence(suffix, grammar, first).Symbols;
                foreach (var candidate in productions.Where(value => value.Left == next))
                {
                    foreach (var lookahead in lookaheads)
                        changed |= result.Add(new LrItem(candidate.Number, 0, lookahead));
                }
            }
        }
        return result;
    }

    private static HashSet<LrItem> Goto(IEnumerable<LrItem> state, string symbol, IReadOnlyList<LrProduction> productions,
        IReadOnlySet<string> nonTerminals, IReadOnlyDictionary<string, HashSet<string>> first, GrammarDefinition grammar)
    {
        var moved = state.Where(item => SymbolAfterDot(item, productions) == symbol)
            .Select(item => item with { Dot = item.Dot + 1 });
        return Closure(moved, productions, nonTerminals, first, grammar);
    }

    private static string? SymbolAfterDot(LrItem item, IReadOnlyList<LrProduction> productions)
    {
        var production = productions.Single(value => value.Number == item.ProductionNumber);
        return item.Dot < production.Right.Count ? production.Right[item.Dot] : null;
    }

    private static string StateKey(IEnumerable<LrItem> items) => string.Join("|", items.OrderBy(item => item.ProductionNumber).ThenBy(item => item.Dot).ThenBy(item => item.Lookahead, StringComparer.Ordinal)
        .Select(item => $"{item.ProductionNumber}:{item.Dot}:{item.Lookahead}"));

    private static string CreateAugmentedStart(GrammarDefinition grammar)
    {
        var candidate = grammar.Start + "'";
        var used = grammar.NonTerminals.ToHashSet(StringComparer.Ordinal);
        var suffix = 1;
        while (used.Contains(candidate)) candidate = grammar.Start + "'" + suffix++;
        return candidate;
    }

    private static void AddCandidate(Dictionary<(int State, string Terminal), List<LrAction>> candidates,
        (int State, string Terminal) key, LrAction action)
    {
        if (!candidates.TryGetValue(key, out var actions)) candidates[key] = actions = [];
        if (!actions.Contains(action)) actions.Add(action);
    }

    private static string FormatStack(IReadOnlyList<int> states, IReadOnlyList<string> symbols)
    {
        var values = new List<string> { states[0].ToString() };
        for (var index = 0; index < symbols.Count; index++) values.Add($"{symbols[index]} {states[index + 1]}");
        return string.Join(' ', values);
    }
}
