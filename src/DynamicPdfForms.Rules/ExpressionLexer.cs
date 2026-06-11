namespace DynamicPdfForms.Rules;

public sealed class ExpressionLexer
{
    private readonly string _input;
    private int _pos;

    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "if", "then", "else", "endif", "end", "for", "in", "do", "endfor",
        "and", "or", "not", "true", "false", "null", "return",
        "sum", "avg", "min", "max", "count", "round", "int", "str",
        "len", "substr", "concat", "upper", "lower", "trim",
    };

    public ExpressionLexer(string input) => _input = input ?? string.Empty;

    public List<ExpressionToken> Tokenize()
    {
        var tokens = new List<ExpressionToken>();
        _pos = 0;
        while (_pos < _input.Length)
        {
            SkipWhitespace();
            if (_pos >= _input.Length) break;

            var start = _pos;
            var ch = _input[_pos];

            if (char.IsDigit(ch) || (ch == '-' && _pos + 1 < _input.Length && char.IsDigit(_input[_pos + 1]) && (tokens.Count == 0 || tokens[^1].Type == TokenType.LParen || tokens[^1].Type == TokenType.Plus || tokens[^1].Type == TokenType.Minus || tokens[^1].Type == TokenType.Equals || tokens[^1].Type == TokenType.Comma)))
            {
                tokens.Add(ReadNumber(start));
            }
            else if (ch == '"' || ch == '\'')
            {
                tokens.Add(ReadString(start));
            }
            else if (char.IsLetter(ch) || ch == '_' || ch == '$')
            {
                tokens.Add(ReadIdentifier(start));
            }
            else
            {
                tokens.Add(ReadSymbol(start));
            }
        }
        tokens.Add(new ExpressionToken(TokenType.EOF, "", _pos));
        return tokens;
    }

    private void SkipWhitespace() { while (_pos < _input.Length && char.IsWhiteSpace(_input[_pos])) _pos++; }

    private ExpressionToken ReadNumber(int start)
    {
        if (_input[_pos] == '-') _pos++;
        while (_pos < _input.Length && (char.IsDigit(_input[_pos]) || _input[_pos] == '.')) _pos++;
        return new ExpressionToken(TokenType.Number, _input[start.._pos], start);
    }

    private ExpressionToken ReadString(int start)
    {
        var quote = _input[_pos++];
        while (_pos < _input.Length && _input[_pos] != quote)
        {
            if (_input[_pos] == '\\') _pos++;
            _pos++;
        }
        if (_pos < _input.Length) _pos++;
        return new ExpressionToken(TokenType.String, _input[start.._pos], start);
    }

    private ExpressionToken ReadIdentifier(int start)
    {
        while (_pos < _input.Length && (char.IsLetterOrDigit(_input[_pos]) || _input[_pos] == '_' || _input[_pos] == '$' || _input[_pos] == '[' || _input[_pos] == ']')) _pos++;
        var value = _input[start.._pos];
        var type = Keywords.Contains(value) ? TokenType.Keyword : TokenType.Identifier;
        return new ExpressionToken(type, value, start);
    }

    private ExpressionToken ReadSymbol(int start)
    {
        var ch = _input[_pos++];
        if (_pos < _input.Length)
        {
            var two = _input.Substring(start, Math.Min(2, _input.Length - start));
            switch (two)
            {
                case "!=": case "<>": _pos++; return new ExpressionToken(TokenType.NotEquals, two, start);
                case "<=": _pos++; return new ExpressionToken(TokenType.LessEqual, two, start);
                case ">=": _pos++; return new ExpressionToken(TokenType.GreaterEqual, two, start);
                case "&&": _pos++; return new ExpressionToken(TokenType.And, two, start);
                case "||": _pos++; return new ExpressionToken(TokenType.Or, two, start);
            }
        }
        return ch switch
        {
            '+' => new ExpressionToken(TokenType.Plus, "+", start),
            '-' => new ExpressionToken(TokenType.Minus, "-", start),
            '*' => new ExpressionToken(TokenType.Multiply, "*", start),
            '/' => new ExpressionToken(TokenType.Divide, "/", start),
            '(' => new ExpressionToken(TokenType.LParen, "(", start),
            ')' => new ExpressionToken(TokenType.RParen, ")", start),
            ',' => new ExpressionToken(TokenType.Comma, ",", start),
            '.' => new ExpressionToken(TokenType.Dot, ".", start),
            '=' => new ExpressionToken(TokenType.Equals, "=", start),
            '<' => new ExpressionToken(TokenType.LessThan, "<", start),
            '>' => new ExpressionToken(TokenType.GreaterThan, ">", start),
            '!' => new ExpressionToken(TokenType.Not, "!", start),
            _ => new ExpressionToken(TokenType.Unknown, ch.ToString(), start),
        };
    }
}
