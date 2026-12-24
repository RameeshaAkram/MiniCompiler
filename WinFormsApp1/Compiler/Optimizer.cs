using System.Globalization;

namespace WinFormsApp1.Compiler;

public sealed record OptimizationChange(int Line, string Before, string After, string Rule);

public sealed class OptimizationResult
{
    public required IReadOnlyList<ThreeAddressInstruction> Before { get; init; }
    public required IReadOnlyList<ThreeAddressInstruction> After { get; init; }
    public List<OptimizationChange> Changes { get; } = [];
    public string Message { get; init; } = string.Empty;
    public bool Changed => Changes.Count > 0;
}

public static class Optimizer
{
    private sealed record Fact(string? Constant, string? Copy)
    {
        public static Fact FromConstant(string value) => new(value, null);
        public static Fact FromCopy(string value) => new(null, value);
    }

    private readonly record struct NumberValue(double FloatValue, long IntegerValue, bool IsFloat);

    public static OptimizationResult Optimize(IReadOnlyList<ThreeAddressInstruction> input)
    {
        var before = input.ToList();
        var current = before.ToList();
        var changes = new List<OptimizationChange>();
        var seenChanges = new HashSet<string>(StringComparer.Ordinal);
        var changed = true;
        var guard = 0;

        while (changed && guard++ < 100)
        {
            var pass = RewritePass(current, changes, seenChanges);
            var cleaned = RemoveDeadTemporaries(pass, changes, seenChanges);
            changed = !SameCode(current, cleaned);
            current = cleaned;
        }

        return new OptimizationResult
        {
            Before = before,
            After = current,
            Changes = { },
            Message = before.Count == 0
                ? "No optimization applies: this phase produced no three-address code."
                : changes.Count == 0 ? "No safe optimization changed the three-address code." : "Optimization reached a fixed point."
        }.WithChanges(changes);
    }

    private static OptimizationResult WithChanges(this OptimizationResult result, IEnumerable<OptimizationChange> changes)
    {
        result.Changes.AddRange(changes);
        return result;
    }

    private static List<ThreeAddressInstruction> RewritePass(
        IReadOnlyList<ThreeAddressInstruction> code,
        List<OptimizationChange> changes,
        HashSet<string> seenChanges)
    {
        var facts = new Dictionary<string, Fact>(StringComparer.Ordinal);
        var available = new Dictionary<string, string>(StringComparer.Ordinal);
        var output = new List<ThreeAddressInstruction>();

        foreach (var original in code)
        {
            var instruction = original;
            if (IsBinary(original.Operation))
            {
                var left = Resolve(original.Argument1, facts);
                var right = Resolve(original.Argument2, facts);
                instruction = original with { Argument1 = left.Text, Argument2 = right.Text };
                var rule = left.Text != original.Argument1 || right.Text != original.Argument2 ?
                    (left.IsConstant || right.IsConstant ? "Constant propagation" : "Copy propagation") : null;

                if (TryEvaluate(original.Operation, left, right, out var folded))
                {
                    instruction = new ThreeAddressInstruction(original.Number, "MOV", folded, "", original.Result, original.Type);
                    rule = "Constant folding";
                }
                else if (TrySimplify(original.Operation, left, right, out var simplified))
                {
                    instruction = new ThreeAddressInstruction(original.Number, "MOV", simplified, "", original.Result, original.Type);
                    rule = "Algebraic simplification";
                }
                else
                {
                    var key = ExpressionKey(original.Operation, left.Text, right.Text);
                    if (available.TryGetValue(key, out var previousResult) && previousResult != original.Result)
                    {
                        instruction = new ThreeAddressInstruction(original.Number, "MOV", previousResult, "", original.Result, original.Type);
                        rule = "Common subexpression elimination";
                    }
                    else
                    {
                        available[key] = original.Result;
                    }
                }

                if (rule is not null) RecordChange(changes, seenChanges, original, instruction, rule);
                output.Add(instruction);
                Invalidate(facts, available, original.Result);
                AddDefinition(facts, instruction);
                continue;
            }

            if (original.Operation == "ST")
            {
                var source = Resolve(original.Argument1, facts);
                instruction = original with { Argument1 = source.Text };
                if (instruction.Argument1 != original.Argument1)
                    RecordChange(changes, seenChanges, original, instruction,
                        source.IsConstant ? "Constant propagation" : "Copy propagation");
                Invalidate(facts, available, original.Result);
                AddDefinition(facts, instruction);
                output.Add(instruction);
                continue;
            }

            output.Add(instruction);
        }
        return output;
    }

    private static List<ThreeAddressInstruction> RemoveDeadTemporaries(
        IReadOnlyList<ThreeAddressInstruction> code,
        List<OptimizationChange> changes,
        HashSet<string> seenChanges)
    {
        var current = code.ToList();
        var removed = true;
        while (removed)
        {
            removed = false;
            var used = current.SelectMany(instruction => new[] { instruction.Argument1, instruction.Argument2 })
                .Where(value => !string.IsNullOrEmpty(value)).ToHashSet(StringComparer.Ordinal);
            for (var index = current.Count - 1; index >= 0; index--)
            {
                var instruction = current[index];
                if (IsTemporary(instruction.Result) && instruction.Operation != "ST" && !used.Contains(instruction.Result))
                {
                    var after = "<removed>";
                    RecordChange(changes, seenChanges, instruction,
                        new ThreeAddressInstruction(instruction.Number, instruction.Operation, instruction.Argument1, instruction.Argument2, after, instruction.Type),
                        "Dead temporary removal");
                    current.RemoveAt(index);
                    removed = true;
                }
            }
        }
        return current;
    }

    private static (string Text, bool IsConstant) Resolve(string value, IReadOnlyDictionary<string, Fact> facts)
    {
        if (string.IsNullOrEmpty(value) || IsNumeric(value)) return (value, IsNumeric(value));
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = value;
        while (facts.TryGetValue(current, out var fact) && visited.Add(current))
        {
            if (fact.Constant is not null) return (fact.Constant, true);
            if (fact.Copy is null) break;
            current = fact.Copy;
        }
        return (current, IsNumeric(current));
    }

    private static void AddDefinition(Dictionary<string, Fact> facts, ThreeAddressInstruction instruction)
    {
        if (string.IsNullOrEmpty(instruction.Result)) return;
        if (instruction.Operation == "MOV")
        {
            if (IsNumeric(instruction.Argument1)) facts[instruction.Result] = Fact.FromConstant(instruction.Argument1);
            else facts[instruction.Result] = Fact.FromCopy(instruction.Argument1);
        }
        else if (IsBinary(instruction.Operation))
        {
            facts.Remove(instruction.Result);
        }
        else if (instruction.Operation == "ST")
        {
            if (IsNumeric(instruction.Argument1)) facts[instruction.Result] = Fact.FromConstant(instruction.Argument1);
            else facts[instruction.Result] = Fact.FromCopy(instruction.Argument1);
        }
    }

    private static void Invalidate(Dictionary<string, Fact> facts, Dictionary<string, string> available, string result)
    {
        if (string.IsNullOrEmpty(result)) return;
        facts.Remove(result);
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var pair in facts.Where(pair => pair.Value.Copy == result).ToList())
            {
                facts.Remove(pair.Key);
                changed = true;
            }
        }
        foreach (var key in available.Where(pair => pair.Key.Contains(result, StringComparison.Ordinal)).Select(pair => pair.Key).ToList())
            available.Remove(key);
    }

    private static bool TryEvaluate(string operation, (string Text, bool IsConstant) left,
        (string Text, bool IsConstant) right, out string result)
    {
        result = string.Empty;
        if (!left.IsConstant || !right.IsConstant || !TryNumber(left.Text, out var a) || !TryNumber(right.Text, out var b)) return false;
        if (operation == "DIV" && ((b.IsFloat && b.FloatValue == 0) || (!b.IsFloat && b.IntegerValue == 0))) return false;
        try
        {
            if (!a.IsFloat && !b.IsFloat)
            {
                result = operation switch
                {
                    "ADD" => checked(a.IntegerValue + b.IntegerValue).ToString(CultureInfo.InvariantCulture),
                    "SUB" => checked(a.IntegerValue - b.IntegerValue).ToString(CultureInfo.InvariantCulture),
                    "MUL" => checked(a.IntegerValue * b.IntegerValue).ToString(CultureInfo.InvariantCulture),
                    "DIV" => (a.IntegerValue / b.IntegerValue).ToString(CultureInfo.InvariantCulture),
                    _ => string.Empty
                };
                return result.Length > 0;
            }
            var value = operation switch
            {
                "ADD" => a.FloatValue + b.FloatValue,
                "SUB" => a.FloatValue - b.FloatValue,
                "MUL" => a.FloatValue * b.FloatValue,
                "DIV" => a.FloatValue / b.FloatValue,
                _ => double.NaN
            };
            if (double.IsNaN(value) || double.IsInfinity(value)) return false;
            result = value.ToString("0.############################", CultureInfo.InvariantCulture);
            if (!result.Contains('.') && !result.Contains('E')) result += ".0";
            return true;
        }
        catch (OverflowException) { return false; }
        catch (DivideByZeroException) { return false; }
    }

    private static bool TrySimplify(string operation, (string Text, bool IsConstant) left,
        (string Text, bool IsConstant) right, out string result)
    {
        result = string.Empty;
        if (right.IsConstant && TryNumber(right.Text, out var rightNumber) && rightNumber.FloatValue == 0 && operation is "ADD" or "SUB")
        {
            result = left.Text;
            return true;
        }
        if (right.IsConstant && TryNumber(right.Text, out rightNumber) && rightNumber.FloatValue == 1 && operation is "MUL" or "DIV")
        {
            result = left.Text;
            return true;
        }
        if (left.IsConstant && TryNumber(left.Text, out var leftNumber) && leftNumber.FloatValue == 0 && operation == "ADD")
        {
            result = right.Text;
            return true;
        }
        if (left.IsConstant && TryNumber(left.Text, out leftNumber) && leftNumber.FloatValue == 1 && operation == "MUL")
        {
            result = right.Text;
            return true;
        }
        return false;
    }

    private static bool TryNumber(string text, out NumberValue number)
    {
        var isFloat = text.Contains('.') || text.Contains('e', StringComparison.OrdinalIgnoreCase);
        if (isFloat && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var floating))
        {
            number = new NumberValue(floating, 0, true);
            return true;
        }
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            number = new NumberValue(integer, integer, false);
            return true;
        }
        number = default;
        return false;
    }

    private static bool IsNumeric(string value) => TryNumber(value, out _);
    private static bool IsBinary(string operation) => operation is "ADD" or "SUB" or "MUL" or "DIV";
    private static bool IsTemporary(string value) => value.StartsWith("#t", StringComparison.Ordinal);
    private static string ExpressionKey(string operation, string left, string right)
    {
        if (operation is "ADD" or "MUL")
        {
            var operands = new[] { left, right }.OrderBy(value => value, StringComparer.Ordinal);
            return $"{operation}:{string.Join(':', operands)}";
        }
        return $"{operation}:{left}:{right}";
    }

    private static bool SameCode(IReadOnlyList<ThreeAddressInstruction> first, IReadOnlyList<ThreeAddressInstruction> second)
    {
        return first.SequenceEqual(second);
    }

    private static void RecordChange(List<OptimizationChange> changes, HashSet<string> seen,
        ThreeAddressInstruction before, ThreeAddressInstruction after, string rule)
    {
        var key = $"{before.Number}|{before}|{after}|{rule}";
        if (before.ToString() == after.ToString() || !seen.Add(key)) return;
        changes.Add(new OptimizationChange(before.Number, Format(before), after.Result == "<removed>" ? "<removed>" : Format(after), rule));
    }

    public static string Format(ThreeAddressInstruction instruction)
    {
        return instruction.Operation switch
        {
            "ST" => $"ST {instruction.Argument1}, {instruction.Result}",
            "MOV" => $"{instruction.Result} = {instruction.Argument1}",
            _ => $"{instruction.Result} = {instruction.Argument1} {Operator(instruction.Operation)} {instruction.Argument2}"
        };
    }

    private static string Operator(string operation) => operation switch
    {
        "ADD" => "+",
        "SUB" => "-",
        "MUL" => "*",
        "DIV" => "/",
        _ => operation
    };
}
