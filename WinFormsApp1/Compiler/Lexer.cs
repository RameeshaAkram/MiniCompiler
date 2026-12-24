namespace WinFormsApp1.Compiler;

public enum TokenKind
{
    Identifier,
    Number,
    IntKeyword,
    FloatKeyword,
    Assign,
    Plus,
    Minus,
    Multiply,
    Divide,
    LeftParenthesis,
    RightParenthesis,
    Semicolon,
    Comma,
    EndOfInput
}

public sealed record Token(TokenKind Kind, string Lexeme, int Line, int Column, int Offset)
{
    public IReadOnlyList<int> DfaPath { get; init; } = [];
}

public sealed record LexicalError(int Line, int Column, int Offset, string Message);

public sealed record SymbolTableEntry(string Name, string Type, string Scope, int Line, int Offset);

public sealed record LexerDfaState(int Number, string Label, bool IsAccepting);

public sealed record LexerDfaTransition(int From, int To, string Label);

public sealed class LexerResult
{
    public List<Token> Tokens { get; } = [];
    public List<SymbolTableEntry> Symbols { get; } = [];
    public List<LexicalError> Errors { get; } = [];
    public IReadOnlyList<LexerDfaState> DfaStates { get; } =
    [
        new(0, "Start", false), new(1, "Identifier / keyword", true),
        new(2, "Integer", true), new(3, "Decimal point", false),
        new(4, "Float", true), new(5, "Operator / delimiter", true)
    ];
    public IReadOnlyList<LexerDfaTransition> DfaTransitions { get; } =
    [
        new(0, 1, "letter | _"), new(1, 1, "letter | digit | _"),
        new(0, 2, "digit"), new(2, 2, "digit"), new(2, 3, "."),
        new(3, 4, "digit"), new(4, 4, "digit"),
        new(0, 5, "= + - * / ( ) ; ,")
    ];
    public bool Succeeded => Errors.Count == 0;
}

public sealed class DfaLexer
{
    private static readonly Dictionary<char, TokenKind> SingleCharacterTokens = new()
    {
        ['='] = TokenKind.Assign,
        ['+'] = TokenKind.Plus,
        ['-'] = TokenKind.Minus,
        ['*'] = TokenKind.Multiply,
        ['/'] = TokenKind.Divide,
        ['('] = TokenKind.LeftParenthesis,
        [')'] = TokenKind.RightParenthesis,
        [';'] = TokenKind.Semicolon,
        [','] = TokenKind.Comma
    };

    private static readonly Dictionary<string, TokenKind> Keywords = new(StringComparer.Ordinal)
    {
        ["int"] = TokenKind.IntKeyword,
        ["float"] = TokenKind.FloatKeyword
    };

    public LexerResult Scan(string? source)
    {
        var result = new LexerResult();
        source ??= string.Empty;

        var index = 0;
        var line = 1;
        var column = 1;

        while (index < source.Length)
        {
            var current = source[index];

            if (current is ' ' or '\t' or '\f')
            {
                Advance(current, ref index, ref line, ref column);
                continue;
            }

            if (current is '\r' or '\n')
            {
                ConsumeNewLine(source, ref index, ref line, ref column);
                continue;
            }

            var tokenLine = line;
            var tokenColumn = column;
            var tokenOffset = index;

            if (IsIdentifierStart(current))
            {
                var start = index;
                while (index < source.Length && IsIdentifierPart(source[index]))
                    Advance(source[index], ref index, ref line, ref column);

                var lexeme = source[start..index];
                var kind = Keywords.GetValueOrDefault(lexeme, TokenKind.Identifier);
                result.Tokens.Add(new Token(kind, lexeme, tokenLine, tokenColumn, tokenOffset) { DfaPath = [0, 1] });
                if (kind == TokenKind.Identifier)
                    result.Symbols.Add(new SymbolTableEntry(lexeme, "Identifier", "Global", tokenLine, tokenOffset));
                continue;
            }

            if (char.IsDigit(current))
            {
                ScanNumber(source, ref index, ref line, ref column, tokenLine, tokenColumn, tokenOffset, result);
                continue;
            }

            if (SingleCharacterTokens.TryGetValue(current, out var tokenKind))
            {
                result.Tokens.Add(new Token(tokenKind, current.ToString(), tokenLine, tokenColumn, tokenOffset) { DfaPath = [0, 5] });
                Advance(current, ref index, ref line, ref column);
                continue;
            }

            result.Errors.Add(new LexicalError(tokenLine, tokenColumn, tokenOffset, $"Unexpected character '{current}'."));
            Advance(current, ref index, ref line, ref column);
        }

        result.Tokens.Add(new Token(TokenKind.EndOfInput, "<EOF>", line, column, index));
        return result;
    }

    private static void ScanNumber(string source, ref int index, ref int line, ref int column,
        int tokenLine, int tokenColumn, int tokenOffset, LexerResult result)
    {
        var start = index;
        var hasDecimalPoint = false;
        while (index < source.Length && char.IsDigit(source[index]))
            Advance(source[index], ref index, ref line, ref column);

        if (index < source.Length && source[index] == '.')
        {
            hasDecimalPoint = true;
            Advance('.', ref index, ref line, ref column);
            if (index >= source.Length || !char.IsDigit(source[index]))
            {
                result.Errors.Add(new LexicalError(tokenLine, tokenColumn, tokenOffset,
                    "A decimal point must be followed by at least one digit."));
            }
            while (index < source.Length && char.IsDigit(source[index]))
                Advance(source[index], ref index, ref line, ref column);
        }

        if (index < source.Length && (source[index] == '.' || IsIdentifierStart(source[index])))
        {
            while (index < source.Length && (source[index] == '.' || IsIdentifierPart(source[index])))
                Advance(source[index], ref index, ref line, ref column);
            result.Errors.Add(new LexicalError(tokenLine, tokenColumn, tokenOffset,
                "Malformed numeric literal."));
            return;
        }

        var lexeme = source[start..index];
        result.Tokens.Add(new Token(TokenKind.Number, lexeme, tokenLine, tokenColumn, tokenOffset)
        {
            DfaPath = hasDecimalPoint ? [0, 2, 3, 4] : [0, 2]
        });
    }

    private static bool IsIdentifierStart(char value) => char.IsLetter(value) || value == '_';

    private static bool IsIdentifierPart(char value) => char.IsLetterOrDigit(value) || value == '_';

    private static void ConsumeNewLine(string source, ref int index, ref int line, ref int column)
    {
        if (source[index] == '\r' && index + 1 < source.Length && source[index + 1] == '\n') index++;
        index++;
        line++;
        column = 1;
    }

    private static void Advance(char value, ref int index, ref int line, ref int column)
    {
        index++;
        if (value == '\n')
        {
            line++;
            column = 1;
        }
        else
        {
            column++;
        }
    }
}
