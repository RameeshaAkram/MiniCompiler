using System.Drawing;
using System.Text;
using WinFormsApp1.Compiler;

namespace WinFormsApp1.UI;

public sealed class Form1 : Form
{
    private static readonly Color HeaderBlue = Color.FromArgb(25, 86, 145);
    private static readonly Color ButtonBlue = Color.FromArgb(35, 105, 175);
    private static readonly Color SuccessGreen = Color.FromArgb(35, 130, 75);
    private static readonly Color ErrorRed = Color.FromArgb(180, 45, 45);

    private readonly ComboBox grammarSelector = new();
    private readonly Label grammarDescription = new();
    private readonly RichTextBox sourceEditor = new();
    private readonly Label lineNumbers = new();
    private readonly DataGridView errorsGrid = new();
    private DataGridView? tokenGrid;
    private DataGridView? symbolGrid;
    private RichTextBox? llGrammarText;
    private DataGridView? firstFollowGrid;
    private DataGridView? parseTableGrid;
    private DataGridView? llTraceGrid;
    private TreeView? parseTreeView;
    private RichTextBox? lrGrammarText;
    private DataGridView? lrStatesGrid;
    private DataGridView? lrTableGrid;
    private DataGridView? lrTraceGrid;
    private TreeView? lrTreeView;
    private RichTextBox? semanticRulesText;
    private TreeView? semanticTreeView;
    private DataGridView? semanticTraceGrid;
    private DataGridView? tacGrid;
    private RichTextBox? optimizationBeforeText;
    private RichTextBox? optimizationAfterText;
    private DataGridView? optimizationChangesGrid;
    private Label? optimizationMessage;
    private DataGridView? assemblyGrid;
    private DataGridView? descriptorGrid;
    private RichTextBox? simulatorText;
    private DiagramViewer? lexerDiagram;
    private DiagramViewer? lrDiagram;
    private DiagramViewer? llTreeDiagram;
    private DiagramViewer? lrTreeDiagram;
    private DiagramViewer? astDiagram;
    private LexerResult? latestLexerResult;
    private readonly Dictionary<string, Label> phaseStatuses = new();
    private readonly Dictionary<string, string> grammarDescriptions;
    private readonly Dictionary<string, (string Valid, string Invalid)> examples;

    public Form1()
    {
        grammarDescriptions = CreateGrammarDescriptions();
        examples = CreateExamples();

        Text = "Mini Compiler Workbench";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(860, 620);
        ClientSize = new Size(1280, 820);
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10F);

        BuildLayout();
        SelectGrammar(0);
        UpdateLineNumbers();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, AutoSize = false };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 142));
        Controls.Add(root);

        root.Controls.Add(CreateHeader(), 0, 0);
        root.Controls.Add(CreateToolbar(), 0, 1);
        root.Controls.Add(CreateMainArea(), 0, 2);
        root.Controls.Add(CreateStatusArea(), 0, 3);
    }

    private Control CreateHeader()
    {
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            BackColor = HeaderBlue,
            Padding = new Padding(18, 8, 18, 8),
            ColumnCount = 1,
            RowCount = 2
        };
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(new Label
        {
            Text = "MINI COMPILER WORKBENCH",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        }, 0, 0);
        header.Controls.Add(new Label
        {
            Text = "Compiler Construction Lab • hand-built algorithms",
            ForeColor = Color.FromArgb(220, 235, 250),
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(2, 2, 0, 0)
        }, 0, 1);
        return header;
    }

    private Control CreateToolbar()
    {
        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 8),
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.FromArgb(245, 248, 252)
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        toolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        toolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var grammarRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 1 };
        grammarRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grammarRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        grammarRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grammarRow.Controls.Add(new Label { Text = "Grammar:", Anchor = AnchorStyles.Left, AutoSize = true, Margin = new Padding(0, 5, 8, 0) }, 0, 0);
        grammarSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        grammarSelector.Items.AddRange(["1. Arithmetic", "2. Balanced parentheses", "3. Declarations", "4. Combined"]);
        grammarSelector.Dock = DockStyle.Top;
        grammarSelector.Margin = new Padding(0, 0, 8, 0);
        grammarSelector.SelectedIndexChanged += (_, _) => SelectGrammar(grammarSelector.SelectedIndex);
        grammarRow.Controls.Add(grammarSelector, 1, 0);

        grammarDescription.Text = "Select a grammar to see its productions.";
        grammarDescription.AutoEllipsis = true;
        grammarDescription.Dock = DockStyle.Fill;
        grammarDescription.TextAlign = ContentAlignment.MiddleLeft;
        grammarDescription.Margin = new Padding(4, 4, 0, 0);
        grammarRow.Controls.Add(grammarDescription, 2, 0);
        toolbar.Controls.Add(grammarRow, 0, 0);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Padding = new Padding(0, 4, 0, 0) };
        buttons.Controls.Add(CreateButton("Compile", Compile));
        buttons.Controls.Add(CreateButton("Load File", LoadFile));
        buttons.Controls.Add(CreateButton("Load Valid Example", (_, _) => LoadExample(true)));
        buttons.Controls.Add(CreateButton("Load Invalid Example", (_, _) => LoadExample(false)));
        buttons.Controls.Add(CreateButton("Clear", (_, _) => ClearResults()));
        toolbar.Controls.Add(buttons, 0, 1);

        var hint = new Label
        {
            Text = "All phases complete • hand-built compiler pipeline.",
            ForeColor = Color.FromArgb(75, 75, 75),
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 5, 0, 0)
        };
        toolbar.Controls.Add(hint, 0, 2);
        return toolbar;
    }

    private Button CreateButton(string text, EventHandler handler)
    {
        var button = new Button
        {
            Text = text,
            BackColor = ButtonBlue,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            AutoSize = true,
            Margin = new Padding(2, 2, 8, 2),
            Padding = new Padding(10, 5, 10, 5)
        };
        button.Click += handler;
        return button;
    }

    private Control CreateMainArea()
    {
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 350, BorderStyle = BorderStyle.FixedSingle };
        split.Panel1.Controls.Add(CreateEditorArea());
        split.Panel2.Controls.Add(CreateResultsArea());
        return split;
    }

    private Control CreateEditorArea()
    {
        var editor = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 1, BackColor = Color.White };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var editorShell = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8), BackColor = Color.White };
        var linePanel = new Panel { Dock = DockStyle.Left, Width = 48, BackColor = Color.FromArgb(242, 245, 248) };
        lineNumbers.Dock = DockStyle.Fill;
        lineNumbers.TextAlign = ContentAlignment.TopRight;
        lineNumbers.Padding = new Padding(0, 5, 7, 0);
        lineNumbers.ForeColor = Color.FromArgb(100, 110, 120);
        lineNumbers.Font = new Font("Consolas", 11F);
        linePanel.Controls.Add(lineNumbers);

        sourceEditor.Dock = DockStyle.Fill;
        sourceEditor.Font = new Font("Consolas", 11F);
        sourceEditor.AcceptsTab = true;
        sourceEditor.WordWrap = false;
        sourceEditor.BorderStyle = BorderStyle.FixedSingle;
        sourceEditor.ScrollBars = RichTextBoxScrollBars.Both;
        sourceEditor.TextChanged += (_, _) => UpdateLineNumbers();
        sourceEditor.VScroll += (_, _) => UpdateLineNumbers();
        editorShell.Controls.Add(sourceEditor);
        editorShell.Controls.Add(linePanel);
        editor.Controls.Add(editorShell, 0, 0);
        return editor;
    }

    private Control CreateResultsArea()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 4) };
        foreach (var name in new[] { "Tokens", "Symbol Table", "LL(1)", "LR(1)", "Semantic", "Optimisation", "Code", "Diagrams" })
        {
            var page = new TabPage(name) { BackColor = Color.White, Padding = new Padding(4) };
            page.Controls.Add(name == "LL(1)" ? CreateLlView() : name == "LR(1)" ? CreateLrView() : name == "Semantic" ? CreateSemanticView() : name == "Optimisation" ? CreateOptimizationView() : name == "Code" ? CreateCodeView() : name == "Diagrams" ? CreateDiagramsView() : CreatePlaceholder(name));
            tabs.TabPages.Add(page);
        }
        return tabs;
    }

    private Control CreateCodeView()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        assemblyGrid = CreateGrid(["#", "Operation", "Operand 1", "Operand 2", "Result", "Type"]);
        tabs.TabPages.Add(CreateLlPage("Assembly", assemblyGrid));
        descriptorGrid = CreateGrid(["Step", "Action", "Registers", "Address Descriptors"]);
        tabs.TabPages.Add(CreateLlPage("Descriptor Trace", descriptorGrid));
        simulatorText = CreateReadOnlyTextBox();
        tabs.TabPages.Add(CreateLlPage("Simulator", simulatorText));
        return tabs;
    }

    private Control CreateDiagramsView()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        lexerDiagram = new DiagramViewer();
        tabs.TabPages.Add(CreateLlPage("Lexer DFA", lexerDiagram));
        lrDiagram = new DiagramViewer();
        tabs.TabPages.Add(CreateLlPage("LR(1) DFA", lrDiagram));
        llTreeDiagram = new DiagramViewer();
        tabs.TabPages.Add(CreateLlPage("LL(1) Parse Tree", llTreeDiagram));
        lrTreeDiagram = new DiagramViewer();
        tabs.TabPages.Add(CreateLlPage("LR(1) Parse Tree", lrTreeDiagram));
        astDiagram = new DiagramViewer();
        tabs.TabPages.Add(CreateLlPage("AST", astDiagram));
        return tabs;
    }

    private Control CreateOptimizationView()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        optimizationBeforeText = CreateReadOnlyTextBox();
        tabs.TabPages.Add(CreateLlPage("Before", optimizationBeforeText));
        optimizationAfterText = CreateReadOnlyTextBox();
        tabs.TabPages.Add(CreateLlPage("After", optimizationAfterText));
        var changes = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        changes.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        changes.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        optimizationMessage = new Label { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(4), ForeColor = Color.FromArgb(75, 75, 75) };
        changes.Controls.Add(optimizationMessage, 0, 0);
        optimizationChangesGrid = CreateGrid(["Line", "Before", "After", "Rule"]);
        changes.Controls.Add(optimizationChangesGrid, 0, 1);
        tabs.TabPages.Add(CreateLlPage("Rule Changes", changes));
        return tabs;
    }

    private Control CreateSemanticView()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        semanticRulesText = CreateReadOnlyTextBox();
        tabs.TabPages.Add(CreateLlPage("Translation Rules", semanticRulesText));
        semanticTreeView = new TreeView { Dock = DockStyle.Fill, BackColor = Color.White, Font = new Font("Consolas", 10F) };
        tabs.TabPages.Add(CreateLlPage("AST", semanticTreeView));
        semanticTraceGrid = CreateGrid(["Step", "Reduction", "Attributes"]);
        tabs.TabPages.Add(CreateLlPage("Attribute Trace", semanticTraceGrid));
        tacGrid = CreateGrid(["#", "Operation", "Argument 1", "Argument 2", "Result"]);
        tabs.TabPages.Add(CreateLlPage("Three-Address Code", tacGrid));
        return tabs;
    }

    private Control CreateLrView()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        lrGrammarText = CreateReadOnlyTextBox();
        tabs.TabPages.Add(CreateLlPage("Augmented Grammar", lrGrammarText));

        lrStatesGrid = CreateGrid(["State", "LR(1) Items"]);
        tabs.TabPages.Add(CreateLlPage("States", lrStatesGrid));

        lrTableGrid = CreateGrid(["State", "Symbol", "ACTION", "GOTO"]);
        tabs.TabPages.Add(CreateLlPage("ACTION / GOTO", lrTableGrid));

        lrTraceGrid = CreateGrid(["Step", "Stack", "Input", "Action"]);
        tabs.TabPages.Add(CreateLlPage("Shift-Reduce Trace", lrTraceGrid));

        lrTreeView = new TreeView { Dock = DockStyle.Fill, BackColor = Color.White, Font = new Font("Consolas", 10F) };
        tabs.TabPages.Add(CreateLlPage("Parse Tree", lrTreeView));
        return tabs;
    }

    private Control CreatePlaceholder(string phase)
    {
        if (phase == "Tokens")
        {
            tokenGrid = CreateGrid(["Lexeme", "Token", "Line", "Column", "Offset"]);
            tokenGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            var grid = tokenGrid;
            grid.Rows.Add("—", "Compile to populate", "—", "—", "—");
            grid.SelectionChanged += (_, _) => UpdateLexerPathHighlight();
            return grid;
        }
        if (phase == "Symbol Table")
        {
            symbolGrid = CreateGrid(["Name", "Type", "Scope", "Line", "Offset"]);
            symbolGrid.Rows.Add("—", "Compile to populate", "—", "—", "—");
            return symbolGrid;
        }
        var label = new Label
        {
            Text = $"{phase} results will appear here after this phase is implemented.",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.FromArgb(90, 90, 90)
        };
        return label;
    }

    private Control CreateLlView()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        llGrammarText = CreateReadOnlyTextBox();
        tabs.TabPages.Add(CreateLlPage("Grammar", llGrammarText));

        firstFollowGrid = CreateGrid(["Nonterminal", "FIRST", "FOLLOW"]);
        tabs.TabPages.Add(CreateLlPage("FIRST / FOLLOW", firstFollowGrid));

        parseTableGrid = CreateGrid(["Nonterminal", "Terminal", "Production"]);
        tabs.TabPages.Add(CreateLlPage("Parse Table", parseTableGrid));

        llTraceGrid = CreateGrid(["Step", "Stack", "Input", "Action"]);
        tabs.TabPages.Add(CreateLlPage("Stack Trace", llTraceGrid));

        parseTreeView = new TreeView { Dock = DockStyle.Fill, BackColor = Color.White, Font = new Font("Consolas", 10F) };
        tabs.TabPages.Add(CreateLlPage("Parse Tree", parseTreeView));
        return tabs;
    }

    private static TabPage CreateLlPage(string title, Control content)
    {
        var page = new TabPage(title) { BackColor = Color.White, Padding = new Padding(4) };
        page.Controls.Add(content);
        return page;
    }

    private static RichTextBox CreateReadOnlyTextBox() => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        BackColor = Color.White,
        BorderStyle = BorderStyle.None,
        Font = new Font("Consolas", 10F),
        ScrollBars = RichTextBoxScrollBars.Both,
        WordWrap = false
    };

    private DataGridView CreateGrid(string[] columns)
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            ReadOnly = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            RowHeadersVisible = false
        };
        foreach (var column in columns) grid.Columns.Add(column, column);
        return grid;
    }

    private Control CreateStatusArea()
    {
        var area = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8, 4, 8, 6) };
        area.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        area.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        area.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var statuses = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, AutoScroll = true };
        foreach (var name in new[] { "Lexer", "LL(1)", "LR(1)", "Semantic", "Optimisation", "Code" })
        {
            var status = new Label { Text = $"{name}: pending", AutoSize = true, ForeColor = Color.FromArgb(100, 100, 100), Margin = new Padding(4, 8, 12, 0) };
            phaseStatuses[name] = status;
            statuses.Controls.Add(status);
        }
        area.Controls.Add(statuses, 0, 0);
        errorsGrid.Dock = DockStyle.Fill;
        errorsGrid.AllowUserToAddRows = false;
        errorsGrid.ReadOnly = true;
        errorsGrid.RowHeadersVisible = false;
        errorsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        errorsGrid.BackgroundColor = Color.White;
        errorsGrid.Columns.Add("Phase", "Phase");
        errorsGrid.Columns.Add("Line", "Line");
        errorsGrid.Columns.Add("Column", "Column");
        errorsGrid.Columns.Add("Message", "Message");
        area.Controls.Add(errorsGrid, 0, 1);
        return area;
    }

    private void SelectGrammar(int index)
    {
        if (index < 0 || index >= grammarDescriptions.Count) return;
        grammarDescription.Text = grammarDescriptions.ElementAt(index).Value;
        ClearResults();
    }

    private void LoadExample(bool valid)
    {
        var key = grammarSelector.SelectedIndex.ToString();
        sourceEditor.Text = valid ? examples[key].Valid : examples[key].Invalid;
        ClearResults();
    }

    private void LoadFile(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog { Filter = "Source files (*.txt;*.src)|*.txt;*.src|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { sourceEditor.Text = File.ReadAllText(dialog.FileName); ClearResults(); }
        catch (Exception ex) { errorsGrid.Rows.Add("UI", 0, 0, $"Could not load file: {ex.Message}"); }
    }

    private void Compile(object? sender, EventArgs e)
    {
        ClearResults();
        var result = new DfaLexer().Scan(sourceEditor.Text);
        latestLexerResult = result;
        PopulateLexerDiagram(result);

        if (tokenGrid is not null)
        {
            foreach (var token in result.Tokens)
                tokenGrid.Rows.Add(token.Lexeme, token.Kind, token.Line, token.Column, token.Offset);
        }

        if (symbolGrid is not null)
        {
            foreach (var symbol in result.Symbols)
                symbolGrid.Rows.Add(symbol.Name, symbol.Type, symbol.Scope, symbol.Line, symbol.Offset);
        }

        foreach (var error in result.Errors)
        {
            errorsGrid.Rows.Add("Lexer", error.Line, error.Column, error.Message);
            errorsGrid.Rows[errorsGrid.Rows.Count - 1].DefaultCellStyle.ForeColor = ErrorRed;
        }

        SetPhaseStatus("Lexer", result.Succeeded);
        if (!result.Succeeded) return;

        var parseResult = LlParser.Parse(GrammarCatalog.Get(grammarSelector.SelectedIndex), result.Tokens);
        PopulateLlResults(parseResult);
        foreach (var conflict in parseResult.Table.Conflicts)
        {
            var productions = string.Join(" | ", conflict.Productions.Select(production => production.ToString()));
            errorsGrid.Rows.Add("LL(1)", 0, 0,
                $"Conflict at [{conflict.NonTerminal}, {conflict.Terminal}]: {productions}");
            errorsGrid.Rows[errorsGrid.Rows.Count - 1].DefaultCellStyle.ForeColor = ErrorRed;
        }
        foreach (var error in parseResult.Errors)
        {
            errorsGrid.Rows.Add("LL(1)", error.Line, error.Column,
                $"Expected: {error.Expected}; Found: {error.Found}. {error.Message}");
            errorsGrid.Rows[errorsGrid.Rows.Count - 1].DefaultCellStyle.ForeColor = ErrorRed;
        }
        SetPhaseStatus("LL(1)", parseResult.Accepted && parseResult.Errors.Count == 0 && parseResult.Table.Conflicts.Count == 0);

        var grammar = GrammarCatalog.Get(grammarSelector.SelectedIndex);
        var lrResult = LrParser.Parse(grammar, result.Tokens);
        PopulateLrResults(lrResult);
        foreach (var conflict in lrResult.Build.Conflicts)
        {
            var actions = string.Join(", ", conflict.Actions.Select(action => action.ToString()));
            errorsGrid.Rows.Add("LR(1)", 0, 0,
                $"{conflict.Type} conflict in state {conflict.State} on {conflict.Terminal}: {actions}");
            errorsGrid.Rows[errorsGrid.Rows.Count - 1].DefaultCellStyle.ForeColor = ErrorRed;
        }
        foreach (var error in lrResult.Errors)
        {
            errorsGrid.Rows.Add("LR(1)", error.Line, error.Column,
                $"Expected: {error.Expected}; Found: {error.Found}. {error.Message}");
            errorsGrid.Rows[errorsGrid.Rows.Count - 1].DefaultCellStyle.ForeColor = ErrorRed;
        }
        SetPhaseStatus("LR(1)", lrResult.Accepted && lrResult.Errors.Count == 0 && lrResult.Build.Conflicts.Count == 0);

        if (!parseResult.Accepted || parseResult.Errors.Count > 0 || parseResult.Table.Conflicts.Count > 0 ||
            !lrResult.Accepted || lrResult.Errors.Count > 0 || lrResult.Build.Conflicts.Count > 0) return;

        var semanticAnalyzer = new SemanticAnalyzer(grammar.Name);
        var semanticParse = LrParser.Parse(grammar, result.Tokens, semanticAnalyzer);
        var semantic = semanticAnalyzer.Result;
        PopulateSemanticResults(semantic);
        symbolGrid?.Rows.Clear();
        if (symbolGrid is not null)
        {
            foreach (var symbol in semantic.Symbols)
                symbolGrid.Rows.Add(symbol.Name, symbol.Type, symbol.Scope, symbol.Line, symbol.Offset);
        }
        foreach (var error in semantic.Errors)
        {
            errorsGrid.Rows.Add("Semantic", error.Line, error.Column, error.Message);
            errorsGrid.Rows[errorsGrid.Rows.Count - 1].DefaultCellStyle.ForeColor = ErrorRed;
        }
        SetPhaseStatus("Semantic", semanticParse.Accepted && semantic.Succeeded);
        if (!semanticParse.Accepted || !semantic.Succeeded) return;

        var optimization = Optimizer.Optimize(semantic.Instructions);
        PopulateOptimizationResults(optimization);
        SetPhaseStatus("Optimisation", true);
        if (!parseResult.Accepted || parseResult.Errors.Count > 0 || parseResult.Table.Conflicts.Count > 0) return;
        var code = new CodeGenerator().Generate(optimization, semantic);
        PopulateCodeResults(code);
        foreach (var error in code.Simulation.Errors)
        {
            errorsGrid.Rows.Add("Code", 0, 0, error.Message);
            errorsGrid.Rows[errorsGrid.Rows.Count - 1].DefaultCellStyle.ForeColor = ErrorRed;
        }
        SetPhaseStatus("Code", code.Succeeded);
    }

    private void PopulateCodeResults(CodeGenerationResult result)
    {
        assemblyGrid?.Rows.Clear();
        if (assemblyGrid is not null)
            foreach (var instruction in result.Assembly)
                assemblyGrid.Rows.Add(instruction.Number, instruction.Operation, instruction.Operand1,
                    instruction.Operand2, instruction.Result, instruction.Type);
        descriptorGrid?.Rows.Clear();
        if (descriptorGrid is not null)
            foreach (var row in result.DescriptorTrace)
                descriptorGrid.Rows.Add(row.Step, row.Action, row.Registers, row.Addresses);
        if (simulatorText is not null)
        {
            simulatorText.Text = result.Simulation.Output.Count == 0
                ? "<no simulator output>"
                : string.Join(Environment.NewLine, result.Simulation.Output);
            if (result.Simulation.Errors.Count > 0)
            {
                simulatorText.AppendText(Environment.NewLine + Environment.NewLine + "Errors:" + Environment.NewLine +
                    string.Join(Environment.NewLine, result.Simulation.Errors.Select(error => error.Message)));
            }
        }
    }

    private void PopulateOptimizationResults(OptimizationResult result)
    {
        if (optimizationBeforeText is not null)
            optimizationBeforeText.Text = FormatCode(result.Before);
        if (optimizationAfterText is not null)
            optimizationAfterText.Text = FormatCode(result.After);
        if (optimizationMessage is not null)
            optimizationMessage.Text = result.Message;
        optimizationChangesGrid?.Rows.Clear();
        if (optimizationChangesGrid is not null)
        {
            foreach (var change in result.Changes)
                optimizationChangesGrid.Rows.Add(change.Line, change.Before, change.After, change.Rule);
        }
    }

    private static string FormatCode(IEnumerable<ThreeAddressInstruction> code)
    {
        var lines = code.Select(instruction => $"{instruction.Number}: {Optimizer.Format(instruction)}").ToList();
        return lines.Count == 0 ? "<no three-address code>" : string.Join(Environment.NewLine, lines);
    }

    private void PopulateSemanticResults(SemanticResult result)
    {
        if (result.Root is not null) astDiagram?.ShowTreeRecursive(ToDiagramNode(result.Root, "ast"));
        if (semanticRulesText is not null)
        {
            semanticRulesText.Text = string.Join(Environment.NewLine, result.TranslationRules);
            if (result.PairCount > 0 || result.MaximumDepth > 0)
                semanticRulesText.AppendText($"\r\n\r\nBalanced-parentheses pairs: {result.PairCount}\r\nMaximum nesting depth: {result.MaximumDepth}");
        }
        if (semanticTreeView is not null)
        {
            semanticTreeView.Nodes.Clear();
            if (result.Root is not null)
            {
                var root = new TreeNode(result.Root.Label);
                AddAstNodes(root, result.Root);
                semanticTreeView.Nodes.Add(root);
                root.Expand();
            }
        }
        semanticTraceGrid?.Rows.Clear();
        if (semanticTraceGrid is not null)
            foreach (var row in result.Trace) semanticTraceGrid.Rows.Add(row.Step, row.Production, row.Attributes);
        tacGrid?.Rows.Clear();
        if (tacGrid is not null)
            foreach (var instruction in result.Instructions)
                tacGrid.Rows.Add(instruction.Number, instruction.Operation, instruction.Argument1, instruction.Argument2, instruction.Result);
    }

    private static void AddAstNodes(TreeNode parent, AstNode source)
    {
        foreach (var child in source.Children)
        {
            var node = new TreeNode(child.Label);
            AddAstNodes(node, child);
            parent.Nodes.Add(node);
        }
    }

    private void PopulateLlResults(LlParseResult result)
    {
        if (llGrammarText is not null)
        {
            llGrammarText.Text = "ORIGINAL GRAMMAR\r\n================\r\n" + result.OriginalGrammar.Format()
                + "\r\n\r\nTRANSFORMED GRAMMAR\r\n===================\r\n" + result.TransformedGrammar.Format();
        }
        firstFollowGrid?.Rows.Clear();
        if (firstFollowGrid is not null)
        {
            foreach (var nonTerminal in result.TransformedGrammar.NonTerminals)
            {
                var first = string.Join(", ", result.Table.Sets.First[nonTerminal].OrderBy(value => value));
                var follow = string.Join(", ", result.Table.Sets.Follow[nonTerminal].OrderBy(value => value));
                firstFollowGrid.Rows.Add(nonTerminal, first, follow);
            }
        }
        parseTableGrid?.Rows.Clear();
        if (parseTableGrid is not null)
        {
            foreach (var entry in result.Table.Entries.OrderBy(entry => entry.Key.NonTerminal).ThenBy(entry => entry.Key.Terminal))
            {
                var production = string.Join(" / ", entry.Value.Select(value => value.ToString()));
                parseTableGrid.Rows.Add(entry.Key.NonTerminal, entry.Key.Terminal, production);
            }
        }
        llTraceGrid?.Rows.Clear();
        if (llTraceGrid is not null)
        {
            foreach (var row in result.Trace) llTraceGrid.Rows.Add(row.Step, row.Stack, row.Input, row.Action);
        }
        if (parseTreeView is not null)
        {
            parseTreeView.Nodes.Clear();
            var root = new TreeNode(result.Root.Label);
            AddTreeNodes(root, result.Root);
            parseTreeView.Nodes.Add(root);
            root.Expand();
        }
        llTreeDiagram?.ShowTreeRecursive(ToDiagramNode(result.Root, "ll"));
    }

    private void PopulateLrResults(LrParseResult result)
    {
        if (lrGrammarText is not null)
        {
            lrGrammarText.Text = "AUGMENTED GRAMMAR\r\n==================\r\n" +
                string.Join(Environment.NewLine, result.Build.Productions.Select(production =>
                    $"{production.Number}: {production}"));
        }
        var graph = new DiagramModel { StartNode = "I0" };
        foreach (var state in result.Build.States)
        {
            var items = state.Items.GroupBy(item => (item.ProductionNumber, item.Dot));
            var lines = items.Select(group =>
            {
                var production = result.Build.Productions.Single(value => value.Number == group.Key.ProductionNumber);
                var right = production.Right.ToList();
                right.Insert(group.Key.Dot, "·");
                var lookaheads = string.Join(",", group.Select(item => item.Lookahead).Distinct().OrderBy(value => value, StringComparer.Ordinal));
                return $"{production.Left} -> {string.Join(' ', right)}, {{{lookaheads}}}";
            });
            var accepting = state.Items.Any(item => item.ProductionNumber == 0 && item.Dot == result.Build.Productions[0].Right.Count);
            graph.Nodes.Add(new DiagramNode($"I{state.Number}", $"I{state.Number}\n{string.Join("\n", lines)}", accepting));
        }
        graph.Edges.AddRange(result.Build.Transitions.Select(edge => new DiagramEdge($"I{edge.FromState}", $"I{edge.ToState}", edge.Symbol)));
        lrDiagram?.ShowGraph(graph);
        lrStatesGrid?.Rows.Clear();
        if (lrStatesGrid is not null)
        {
            foreach (var state in result.Build.States)
            {
                var items = string.Join(Environment.NewLine, state.Items.Select(item => FormatLrItem(item, result.Build)));
                lrStatesGrid.Rows.Add($"I{state.Number}", items);
            }
        }
        lrTableGrid?.Rows.Clear();
        if (lrTableGrid is not null)
        {
            foreach (var action in result.Build.Actions.OrderBy(entry => entry.Key.State).ThenBy(entry => entry.Key.Terminal))
                lrTableGrid.Rows.Add(action.Key.State, action.Key.Terminal, action.Value, "");
            foreach (var @goto in result.Build.Gotos.Where(entry => result.Build.NonTerminals.Contains(entry.Key.Symbol))
                .OrderBy(entry => entry.Key.State).ThenBy(entry => entry.Key.Symbol))
                lrTableGrid.Rows.Add(@goto.Key.State, @goto.Key.Symbol, "", @goto.Value);
        }
        lrTraceGrid?.Rows.Clear();
        if (lrTraceGrid is not null)
        {
            foreach (var row in result.Trace) lrTraceGrid.Rows.Add(row.Step, row.Stack, row.Input, row.Action);
        }
        if (lrTreeView is not null)
        {
            lrTreeView.Nodes.Clear();
            var root = new TreeNode(result.Root.Label);
            AddTreeNodes(root, result.Root);
            lrTreeView.Nodes.Add(root);
            root.Expand();
        }
        lrTreeDiagram?.ShowTreeRecursive(ToDiagramNode(result.Root, "lr"));
    }

    private static string FormatLrItem(LrItem item, LrBuildResult build)
    {
        var production = build.Productions.Single(value => value.Number == item.ProductionNumber);
        var right = production.Right.ToList();
        right.Insert(item.Dot, "·");
        return $"{production.Left} -> {string.Join(' ', right)}, {{{item.Lookahead}}}";
    }

    private void PopulateLexerDiagram(LexerResult result)
    {
        var graph = new DiagramModel { StartNode = "0" };
        graph.Nodes.AddRange(result.DfaStates.Select(state => new DiagramNode(
            state.Number.ToString(), $"{state.Number}\n{state.Label}", state.IsAccepting, true)));
        graph.Edges.AddRange(result.DfaTransitions.Select(edge => new DiagramEdge(
            edge.From.ToString(), edge.To.ToString(), edge.Label)));
        lexerDiagram?.ShowGraph(graph);
    }

    private void UpdateLexerPathHighlight()
    {
        if (latestLexerResult is null || tokenGrid is null || tokenGrid.SelectedRows.Count == 0) return;
        var index = tokenGrid.SelectedRows[0].Index;
        if (index < 0 || index >= latestLexerResult.Tokens.Count) return;
        var path = latestLexerResult.Tokens[index].DfaPath;
        var edges = path.Zip(path.Skip(1), (from, to) => (from, to));
        var graph = new DiagramModel { StartNode = "0" };
        graph.Nodes.AddRange(latestLexerResult.DfaStates.Select(state => new DiagramNode(
            state.Number.ToString(), $"{state.Number}\n{state.Label}", state.IsAccepting, true)));
        graph.Edges.AddRange(latestLexerResult.DfaTransitions.Select(edge => new DiagramEdge(
            edge.From.ToString(), edge.To.ToString(), edge.Label)));
        lexerDiagram?.ShowGraph(graph, edges);
    }

    private static DiagramNode ToDiagramNode(ParseTreeNode source, string prefix)
    {
        var next = 0;
        DiagramNode Convert(ParseTreeNode node)
        {
            var result = new DiagramNode($"{prefix}{next++}", node.Label);
            foreach (var child in node.Children) result.Children.Add(Convert(child));
            return result;
        }
        return Convert(source);
    }

    private static DiagramNode ToDiagramNode(AstNode source, string prefix)
    {
        var next = 0;
        DiagramNode Convert(AstNode node)
        {
            var result = new DiagramNode($"{prefix}{next++}", node.Label);
            foreach (var child in node.Children) result.Children.Add(Convert(child));
            return result;
        }
        return Convert(source);
    }

    private static void AddTreeNodes(TreeNode parent, ParseTreeNode source)
    {
        foreach (var child in source.Children)
        {
            var node = new TreeNode(child.Label);
            AddTreeNodes(node, child);
            parent.Nodes.Add(node);
        }
    }

    private void ClearResults()
    {
        latestLexerResult = null;
        lexerDiagram?.ClearDiagram();
        lrDiagram?.ClearDiagram();
        llTreeDiagram?.ClearDiagram();
        lrTreeDiagram?.ClearDiagram();
        astDiagram?.ClearDiagram();
        errorsGrid.Rows.Clear();
        tokenGrid?.Rows.Clear();
        symbolGrid?.Rows.Clear();
        llGrammarText?.Clear();
        llTreeDiagram?.ClearDiagram();
        firstFollowGrid?.Rows.Clear();
        parseTableGrid?.Rows.Clear();
        llTraceGrid?.Rows.Clear();
        parseTreeView?.Nodes.Clear();
        lrGrammarText?.Clear();
        lrDiagram?.ClearDiagram();
        lrTreeDiagram?.ClearDiagram();
        lrStatesGrid?.Rows.Clear();
        lrTableGrid?.Rows.Clear();
        lrTraceGrid?.Rows.Clear();
        lrTreeView?.Nodes.Clear();
        semanticRulesText?.Clear();
        astDiagram?.ClearDiagram();
        semanticTreeView?.Nodes.Clear();
        semanticTraceGrid?.Rows.Clear();
        tacGrid?.Rows.Clear();
        optimizationBeforeText?.Clear();
        optimizationAfterText?.Clear();
        optimizationChangesGrid?.Rows.Clear();
        if (optimizationMessage is not null) optimizationMessage.Text = string.Empty;
        assemblyGrid?.Rows.Clear();
        descriptorGrid?.Rows.Clear();
        simulatorText?.Clear();
        foreach (var status in phaseStatuses.Values)
        {
            var phase = status.Text[..status.Text.IndexOf(':')].Trim();
            status.Text = phase + ": pending";
            status.ForeColor = Color.FromArgb(100, 100, 100);
        }
    }

    private void SetPhaseStatus(string phase, bool succeeded)
    {
        if (!phaseStatuses.TryGetValue(phase, out var status)) return;
        status.Text = $"{phase}: {(succeeded ? "pass" : "fail")}";
        status.ForeColor = succeeded ? SuccessGreen : ErrorRed;
    }

    private void ShowNotImplemented(string message)
    {
        ClearResults();
        errorsGrid.Rows.Add("Compiler", 0, 0, message);
        errorsGrid.Rows[0].DefaultCellStyle.ForeColor = ErrorRed;
    }

    private void UpdateLineNumbers()
    {
        var count = Math.Max(1, sourceEditor.Lines.Length);
        var builder = new StringBuilder();
        for (var i = 1; i <= count; i++) builder.Append(i).AppendLine();
        lineNumbers.Text = builder.ToString();
    }

    private static Dictionary<string, string> CreateGrammarDescriptions() => new()
    {
        ["0"] = "P → AList;  AList → AList A | A  (assignments and expressions)",
        ["1"] = "S → ( S ) S | ε  (balanced parentheses)",
        ["2"] = "P → DList;  D → Type IdList;  Type → int | float  (declarations)",
        ["3"] = "P → StmtList;  Stmt → D | A | ( StmtList )  (combined language)"
    };

    private static Dictionary<string, (string Valid, string Invalid)> CreateExamples() => new()
    {
        ["0"] = ("x = 2 + 3 * 4;\ny = x - 1;", "x = 2 + ;"),
        ["1"] = ("(()())()", "(()"),
        ["2"] = ("int a, b;\nfloat rate;", "int a, ;"),
        ["3"] = ("int x;\nx = 2 + 3;\n( x = x * 2; )", "y = 4;")
    };
}
