using System.Globalization;

namespace WinFormsApp1.Compiler;

public sealed record MachineInstruction(int Number, string Operation, string Operand1, string Operand2, string Result, string Type)
{
    public override string ToString()
    {
        var operands = string.Join(", ", new[] { Operand1, Operand2, Result }.Where(value => !string.IsNullOrEmpty(value)));
        return $"{Number}: {Operation}{(operands.Length == 0 ? string.Empty : " " + operands)}";
    }
}

public sealed record DescriptorTraceRow(int Step, string Action, string Registers, string Addresses);
public sealed record RuntimeDiagnostic(string Message);

public sealed class SimulationResult
{
    public Dictionary<string, string> FinalValues { get; } = new(StringComparer.Ordinal);
    public List<string> Output { get; } = [];
    public List<RuntimeDiagnostic> Errors { get; } = [];
    public bool Succeeded => Errors.Count == 0;
}

public sealed class CodeGenerationResult
{
    public List<MachineInstruction> Assembly { get; } = [];
    public List<DescriptorTraceRow> DescriptorTrace { get; } = [];
    public required SimulationResult Simulation { get; init; }
    public bool Succeeded => Simulation.Succeeded;
}

public sealed class CodeGenerator
{
    private sealed class Register
    {
        public Register(string name) => Name = name;
        public string Name { get; }
        public string? Address { get; set; }
        public string Type { get; set; } = "int";
        public bool Dirty { get; set; }
    }

    private readonly List<MachineInstruction> assembly = [];
    private readonly List<DescriptorTraceRow> descriptorTrace = [];
    private readonly List<Register> registers = [new("R0"), new("R1"), new("R2"), new("R3")];
    private readonly Dictionary<string, string> addressTypes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> temporaryTypes = new(StringComparer.Ordinal);
    private int traceStep = 1;

    public CodeGenerationResult Generate(OptimizationResult optimization, SemanticResult semantic)
    {
        assembly.Clear();
        descriptorTrace.Clear();
        foreach (var register in registers)
        {
            register.Address = null;
            register.Type = "int";
            register.Dirty = false;
        }
        addressTypes.Clear();
        temporaryTypes.Clear();

        foreach (var symbol in semantic.Symbols)
        {
            var address = $"{symbol.Scope}::{symbol.Name}";
            addressTypes[address] = symbol.Type;
            Emit("RES", symbol.Type, "", address, symbol.Type);
        }
        foreach (var instruction in optimization.After)
        {
            if (!string.IsNullOrEmpty(instruction.Result) && instruction.Result.StartsWith("#t", StringComparison.Ordinal))
                temporaryTypes[instruction.Result] = instruction.Type;
        }

        if (!optimization.After.Any(instruction => instruction.Operation == "ENTER") && semantic.Root is not null)
            EmitParenthesisScopes(semantic.Root);
        foreach (var instruction in optimization.After)
            Lower(instruction);
        var simulation = new CodeSimulator().Run(assembly, addressTypes);
        var result = new CodeGenerationResult { Simulation = simulation };
        result.Assembly.AddRange(assembly);
        result.DescriptorTrace.AddRange(descriptorTrace);
        return result;
    }

    private void EmitParenthesisScopes(AstNode node)
    {
        var scopeNumber = 1;
        EmitParenthesisScopes(node, ref scopeNumber);
    }

    private void EmitParenthesisScopes(AstNode node, ref int scopeNumber)
    {
        if (node.Label == "Pair")
        {
            var name = $"Paren{scopeNumber++}";
            Emit("ENTER", name, "", "", "int");
            foreach (var child in node.Children) EmitParenthesisScopes(child, ref scopeNumber);
            Emit("LEAVE", name, "", "", "int");
            return;
        }
        foreach (var child in node.Children) EmitParenthesisScopes(child, ref scopeNumber);
    }

    private void Lower(ThreeAddressInstruction instruction)
    {
        switch (instruction.Operation)
        {
            case "ENTER":
                Emit("ENTER", instruction.Result, "", "", "int");
                Trace($"enter {instruction.Result}");
                break;
            case "LEAVE":
                FlushAll();
                Emit("LEAVE", instruction.Result, "", "", "int");
                Trace($"leave {instruction.Result}");
                break;
            case "MOV":
            {
                var type = TypeOf(instruction.Argument1, instruction.Type);
                var register = Ensure(instruction.Argument1, type);
                Emit("ST", register.Name, "", instruction.Result, type);
                SetRegister(register, instruction.Result, type, false);
                Trace($"MOV {instruction.Argument1} -> {instruction.Result}");
                break;
            }
            case "ST":
            {
                var targetType = TypeOf(instruction.Result, instruction.Type);
                var register = Ensure(instruction.Argument1, targetType);
                ConvertIfNeeded(register, targetType);
                Emit("ST", register.Name, "", instruction.Result, targetType);
                SetRegister(register, instruction.Result, targetType, false);
                Trace($"store {instruction.Result}");
                break;
            }
            case "ADD":
            case "SUB":
            case "MUL":
            case "DIV":
            {
                var type = instruction.Type;
                var left = Ensure(instruction.Argument1, type);
                var right = Ensure(instruction.Argument2, type);
                ConvertIfNeeded(left, type);
                ConvertIfNeeded(right, type);
                var destination = Acquire(instruction.Result, type);
                Emit(instruction.Operation, left.Name, right.Name, destination.Name, type);
                SetRegister(destination, instruction.Result, type, true);
                Emit("ST", destination.Name, "", instruction.Result, type);
                destination.Dirty = false;
                Trace($"{instruction.Operation} -> {instruction.Result}");
                break;
            }
        }
    }

    private Register Ensure(string operand, string expectedType)
    {
        if (IsNumeric(operand))
        {
            var register = Acquire(string.Empty, expectedType);
            Emit("LD", operand, "", register.Name, expectedType);
            SetRegister(register, null, expectedType, false);
            return register;
        }
        var existing = registers.FirstOrDefault(register => register.Address == operand);
        if (existing is not null)
        {
            ConvertIfNeeded(existing, expectedType);
            return existing;
        }
        var loaded = Acquire(operand, expectedType);
        Emit("LD", operand, "", loaded.Name, expectedType);
        SetRegister(loaded, operand, expectedType, false);
        return loaded;
    }

    private Register Acquire(string address, string type)
    {
        var existing = string.IsNullOrEmpty(address) ? null : registers.FirstOrDefault(register => register.Address == address);
        if (existing is not null) return existing;
        var free = registers.FirstOrDefault(register => register.Address is null);
        if (free is not null) return free;
        var spill = registers[0];
        if (spill.Dirty && spill.Address is not null)
        {
            Emit("ST", spill.Name, "", spill.Address, spill.Type);
            Trace($"spill {spill.Name} -> {spill.Address}");
        }
        spill.Address = null;
        spill.Dirty = false;
        return spill;
    }

    private void ConvertIfNeeded(Register register, string targetType)
    {
        if (register.Type == targetType) return;
        Emit("CVT", register.Name, targetType, register.Name, targetType);
        register.Type = targetType;
    }

    private void SetRegister(Register register, string? address, string type, bool dirty)
    {
        register.Address = address;
        register.Type = type;
        register.Dirty = dirty;
    }

    private void FlushAll()
    {
        foreach (var register in registers.Where(register => register.Dirty && register.Address is not null).ToList())
        {
            Emit("ST", register.Name, "", register.Address!, register.Type);
            register.Dirty = false;
        }
    }

    private void Emit(string operation, string operand1, string operand2, string result, string type)
    {
        assembly.Add(new MachineInstruction(assembly.Count + 1, operation, operand1, operand2, result, type));
    }

    private void Trace(string action)
    {
        var registerText = string.Join(" | ", registers.Select(register =>
            $"{register.Name}={(register.Address ?? "free")}{(register.Dirty ? "*" : string.Empty)}:{register.Type}"));
        var addresses = string.Join(" | ", registers.Where(register => register.Address is not null)
            .Select(register => $"{register.Address}={register.Name}"));
        descriptorTrace.Add(new DescriptorTraceRow(traceStep++, action, registerText, addresses));
    }

    private string TypeOf(string operand, string fallback)
    {
        if (addressTypes.TryGetValue(operand, out var addressType)) return addressType;
        if (temporaryTypes.TryGetValue(operand, out var temporaryType)) return temporaryType;
        return IsFloat(operand) ? "float" : fallback;
    }

    private static bool IsNumeric(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    private static bool IsFloat(string value) => value.Contains('.') || value.Contains('e', StringComparison.OrdinalIgnoreCase);
}

public sealed class CodeSimulator
{
    private sealed record RuntimeValue(string Type, long Integer, double Floating)
    {
        public double AsDouble => Type == "float" ? Floating : Integer;
    }

    public SimulationResult Run(IReadOnlyList<MachineInstruction> assembly, IReadOnlyDictionary<string, string> addressTypes)
    {
        var result = new SimulationResult();
        var memory = new Dictionary<string, RuntimeValue>(StringComparer.Ordinal);
        var registers = new Dictionary<string, RuntimeValue>(StringComparer.Ordinal);
        foreach (var instruction in assembly.Where(instruction => instruction.Operation == "RES"))
            memory[instruction.Result] = Zero(instruction.Type);

        foreach (var instruction in assembly)
        {
            try
            {
                switch (instruction.Operation)
                {
                    case "RES":
                    case "ENTER":
                    case "LEAVE":
                        break;
                    case "LD":
                        registers[instruction.Result] = Read(instruction.Operand1, instruction.Type, memory, registers);
                        break;
                    case "CVT":
                        if (!registers.TryGetValue(instruction.Operand1, out var convertValue))
                        {
                            Error(result, $"Register {instruction.Operand1} is not initialized.");
                            break;
                        }
                        registers[instruction.Result] = Convert(convertValue, instruction.Operand2, result);
                        break;
                    case "ST":
                        if (!registers.TryGetValue(instruction.Operand1, out var storeValue))
                        {
                            Error(result, $"Register {instruction.Operand1} is not initialized.");
                            break;
                        }
                        var targetType = addressTypes.TryGetValue(instruction.Result, out var declaredType) ? declaredType : instruction.Type;
                        memory[instruction.Result] = Convert(storeValue, targetType, result);
                        break;
                    case "ADD":
                    case "SUB":
                    case "MUL":
                    case "DIV":
                        if (!registers.TryGetValue(instruction.Operand1, out var left) || !registers.TryGetValue(instruction.Operand2, out var right))
                        {
                            Error(result, "Arithmetic instruction referenced an uninitialized register.");
                            break;
                        }
                        registers[instruction.Result] = Calculate(instruction.Operation, left, right, instruction.Type, result);
                        break;
                }
            }
            catch (Exception exception) when (exception is OverflowException or DivideByZeroException or FormatException)
            {
                Error(result, $"Runtime error at instruction {instruction.Number}: {exception.Message}");
            }
        }

        foreach (var address in addressTypes.Keys)
            if (memory.TryGetValue(address, out var value)) result.FinalValues[address] = Format(value);
        result.Output.Add(result.Errors.Count == 0 ? "Simulation completed successfully." : "Simulation completed with runtime errors.");
        foreach (var pair in result.FinalValues.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            result.Output.Add($"{pair.Key} = {pair.Value}");
        return result;
    }

    private static RuntimeValue Read(string operand, string type, IReadOnlyDictionary<string, RuntimeValue> memory,
        IReadOnlyDictionary<string, RuntimeValue> registers)
    {
        if (memory.TryGetValue(operand, out var value)) return value;
        if (registers.TryGetValue(operand, out value)) return value;
        if (type == "float" && double.TryParse(operand, NumberStyles.Float, CultureInfo.InvariantCulture, out var floating))
            return new RuntimeValue("float", 0, floating);
        if (long.TryParse(operand, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
            return new RuntimeValue("int", integer, 0);
        throw new FormatException($"Unknown operand '{operand}'.");
    }

    private static RuntimeValue Calculate(string operation, RuntimeValue left, RuntimeValue right, string type, SimulationResult result)
    {
        if (type == "float")
        {
            var divisor = right.AsDouble;
            if (operation == "DIV" && divisor == 0) { Error(result, "Runtime division by zero."); return new RuntimeValue("float", 0, 0); }
            var value = operation switch
            {
                "ADD" => left.AsDouble + right.AsDouble,
                "SUB" => left.AsDouble - right.AsDouble,
                "MUL" => left.AsDouble * right.AsDouble,
                _ => left.AsDouble / right.AsDouble
            };
            if (double.IsNaN(value) || double.IsInfinity(value)) { Error(result, "Runtime floating-point overflow."); return new RuntimeValue("float", 0, 0); }
            return new RuntimeValue("float", 0, value);
        }
        if (operation == "DIV" && right.Integer == 0) { Error(result, "Runtime division by zero."); return new RuntimeValue("int", 0, 0); }
        try
        {
            var value = operation switch
            {
                "ADD" => checked(left.Integer + right.Integer),
                "SUB" => checked(left.Integer - right.Integer),
                "MUL" => checked(left.Integer * right.Integer),
                _ => left.Integer / right.Integer
            };
            return new RuntimeValue("int", value, 0);
        }
        catch (OverflowException) { Error(result, "Runtime integer overflow."); return new RuntimeValue("int", 0, 0); }
    }

    private static RuntimeValue Convert(RuntimeValue value, string type, SimulationResult result)
    {
        if (type == value.Type) return value;
        if (type == "float") return new RuntimeValue("float", 0, value.AsDouble);
        if (value.AsDouble is < long.MinValue or > long.MaxValue || value.AsDouble != Math.Truncate(value.AsDouble))
        {
            Error(result, "Invalid float-to-int conversion at runtime.");
            return new RuntimeValue("int", 0, 0);
        }
        return new RuntimeValue("int", checked((long)value.AsDouble), 0);
    }

    private static RuntimeValue Zero(string type) => type == "float" ? new RuntimeValue("float", 0, 0) : new RuntimeValue("int", 0, 0);
    private static string Format(RuntimeValue value) => value.Type == "float"
        ? value.Floating.ToString("0.############################", CultureInfo.InvariantCulture)
        : value.Integer.ToString(CultureInfo.InvariantCulture);
    private static void Error(SimulationResult result, string message) => result.Errors.Add(new RuntimeDiagnostic(message));
}
