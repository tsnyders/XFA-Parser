using DynamicPdfForms.Model;

namespace DynamicPdfForms.Rules;

public sealed class EvaluationContext
{
    private readonly Dictionary<string, string> _values;
    public IReadOnlyDictionary<string, string> Values => _values;

    public EvaluationContext(Dictionary<string, string>? values = null)
        => _values = values ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public string? GetValue(string name) => _values.TryGetValue(name, out var v) ? v : null;
    public void SetValue(string name, string value) => _values[name] = value;
}

public sealed record EvaluationResult(bool Success, string? Value, string? Error);

public sealed class ExpressionEvaluator
{
    private List<ExpressionToken> _tokens = new();
    private int _pos;
    private EvaluationContext _ctx = new();

    public EvaluationResult Evaluate(string expression, EvaluationContext ctx)
    {
        if (string.IsNullOrWhiteSpace(expression))
            return new EvaluationResult(false, null, "Empty expression");

        try
        {
            _ctx = ctx;
            var lexer = new ExpressionLexer(expression);
            _tokens = lexer.Tokenize();
            _pos = 0;
            var result = ParseExpression();
            return new EvaluationResult(true, result?.ToString() ?? "", null);
        }
        catch (NotSupportedException ex)
        {
            return new EvaluationResult(false, null, $"Unsupported: {ex.Message}");
        }
        catch (Exception ex)
        {
            return new EvaluationResult(false, null, $"Error: {ex.Message}");
        }
    }

    private object? ParseExpression() => ParseOr();

    private object? ParseOr()
    {
        var left = ParseAnd();
        while (Current().Type is TokenType.Or or TokenType.Keyword && Current().Value.Equals("or", StringComparison.OrdinalIgnoreCase))
        {
            Advance();
            var right = ParseAnd();
            left = ToBool(left) || ToBool(right);
        }
        return left;
    }

    private object? ParseAnd()
    {
        var left = ParseComparison();
        while (Current().Type is TokenType.And or TokenType.Keyword && Current().Value.Equals("and", StringComparison.OrdinalIgnoreCase))
        {
            Advance();
            var right = ParseComparison();
            left = ToBool(left) && ToBool(right);
        }
        return left;
    }

    private object? ParseComparison()
    {
        var left = ParseAddSub();
        while (Current().Type is TokenType.Equals or TokenType.NotEquals or TokenType.LessThan
               or TokenType.GreaterThan or TokenType.LessEqual or TokenType.GreaterEqual)
        {
            var op = Advance();
            var right = ParseAddSub();
            var cmp = Compare(left, right);
            left = op.Type switch
            {
                TokenType.Equals => cmp == 0,
                TokenType.NotEquals => cmp != 0,
                TokenType.LessThan => cmp < 0,
                TokenType.GreaterThan => cmp > 0,
                TokenType.LessEqual => cmp <= 0,
                TokenType.GreaterEqual => cmp >= 0,
                _ => false,
            };
        }
        return left;
    }

    private object? ParseAddSub()
    {
        var left = ParseMulDiv();
        while (Current().Type is TokenType.Plus or TokenType.Minus)
        {
            var op = Advance();
            var right = ParseMulDiv();
            if (op.Type == TokenType.Plus)
            {
                // String concat or numeric add
                if (IsNumeric(left) && IsNumeric(right))
                    left = ToDouble(left) + ToDouble(right);
                else
                    left = ToString(left) + ToString(right);
            }
            else left = ToDouble(left) - ToDouble(right);
        }
        return left;
    }

    private object? ParseMulDiv()
    {
        var left = ParseUnary();
        while (Current().Type is TokenType.Multiply or TokenType.Divide)
        {
            var op = Advance();
            var right = ParseUnary();
            if (op.Type == TokenType.Multiply) left = ToDouble(left) * ToDouble(right);
            else
            {
                var denom = ToDouble(right);
                if (Math.Abs(denom) < 1e-10) throw new DivideByZeroException("Division by zero");
                left = ToDouble(left) / denom;
            }
        }
        return left;
    }

    private object? ParseUnary()
    {
        if (Current().Type == TokenType.Minus) { Advance(); return -ToDouble(ParsePrimary()); }
        if (Current().Type == TokenType.Not) { Advance(); return !ToBool(ParsePrimary()); }
        if (Current().Type == TokenType.Keyword && Current().Value.Equals("not", StringComparison.OrdinalIgnoreCase))
        { Advance(); return !ToBool(ParsePrimary()); }
        return ParsePrimary();
    }

    private object? ParsePrimary()
    {
        var tok = Current();

        if (tok.Type == TokenType.Number)
        {
            Advance();
            return double.TryParse(tok.Value, out var d) ? d : 0.0;
        }

        if (tok.Type == TokenType.String)
        {
            Advance();
            var s = tok.Value;
            if (s.Length >= 2 && (s[0] == '"' || s[0] == '\''))
                s = s[1..^1];
            return s;
        }

        if (tok.Type == TokenType.Keyword)
        {
            Advance();
            var kw = tok.Value.ToLowerInvariant();
            // Function-like keywords that take a ( next
            if (Current().Type == TokenType.LParen)
            {
                Advance(); // consume (
                return kw == "sum" ? EvaluateSum() : EvaluateFunction(kw);
            }
            return kw switch
            {
                "true" => true,
                "false" => false,
                "null" => null,
                "if" => EvaluateIf(),
                _ => throw new NotSupportedException($"Keyword '{tok.Value}' not supported"),
            };
        }

        if (tok.Type == TokenType.Identifier)
        {
            Advance();
            var name = tok.Value;
            // Check for function call
            if (Current().Type == TokenType.LParen)
            {
                Advance(); // consume (
                return EvaluateFunction(name);
            }
            // Field reference
            var val = _ctx.GetValue(name);
            return val;
        }

        if (tok.Type == TokenType.LParen)
        {
            Advance();
            var expr = ParseExpression();
            Expect(TokenType.RParen);
            return expr;
        }

        if (tok.Type == TokenType.EOF) return null;

        Advance();
        return null;
    }

    private object? EvaluateIf()
    {
        var cond = ParseExpression();
        // then keyword
        if (Current().Type == TokenType.Keyword && Current().Value.Equals("then", StringComparison.OrdinalIgnoreCase))
            Advance();
        var thenVal = ParseExpression();
        object? elseVal = null;
        if (Current().Type == TokenType.Keyword && Current().Value.Equals("else", StringComparison.OrdinalIgnoreCase))
        {
            Advance();
            elseVal = ParseExpression();
        }
        // Skip endif
        if (Current().Type == TokenType.Keyword && Current().Value.Equals("endif", StringComparison.OrdinalIgnoreCase))
            Advance();
        return ToBool(cond) ? thenVal : elseVal;
    }

    private object? EvaluateSum()
    {
        // sum(field1, field2, ...)
        double total = 0;
        if (Current().Type != TokenType.RParen)
        {
            total += ToDouble(ParseExpression());
            while (Current().Type == TokenType.Comma)
            {
                Advance();
                total += ToDouble(ParseExpression());
            }
        }
        Expect(TokenType.RParen);
        return total;
    }

    private object? EvaluateFunction(string name)
    {
        var args = new List<object?>();
        if (Current().Type != TokenType.RParen)
        {
            args.Add(ParseExpression());
            while (Current().Type == TokenType.Comma) { Advance(); args.Add(ParseExpression()); }
        }
        Expect(TokenType.RParen);

        return name.ToLowerInvariant() switch
        {
            "sum" => args.Sum(a => ToDouble(a)),
            "avg" => args.Count == 0 ? 0.0 : args.Sum(a => ToDouble(a)) / args.Count,
            "min" => args.Count == 0 ? 0.0 : args.Min(a => ToDouble(a)),
            "max" => args.Count == 0 ? 0.0 : args.Max(a => ToDouble(a)),
            "count" => (double)args.Count,
            "round" => args.Count >= 1 ? Math.Round(ToDouble(args[0]), args.Count >= 2 ? (int)ToDouble(args[1]) : 0) : 0.0,
            "int" => args.Count >= 1 ? Math.Truncate(ToDouble(args[0])) : 0.0,
            "str" => args.Count >= 1 ? ToString(args[0]) : "",
            "len" => args.Count >= 1 ? (double)ToString(args[0]).Length : 0.0,
            "upper" => args.Count >= 1 ? ToString(args[0]).ToUpperInvariant() : "",
            "lower" => args.Count >= 1 ? ToString(args[0]).ToLowerInvariant() : "",
            "trim" => args.Count >= 1 ? ToString(args[0]).Trim() : "",
            "concat" => string.Concat(args.Select(a => ToString(a))),
            "isnull" => args.Count >= 1 && args[0] == null,
            "isempty" => args.Count >= 1 && string.IsNullOrEmpty(ToString(args[0])),
            _ => throw new NotSupportedException($"Function '{name}' is not supported in safe mode"),
        };
    }

    private ExpressionToken Current() => _pos < _tokens.Count ? _tokens[_pos] : new ExpressionToken(TokenType.EOF, "", 0);
    private ExpressionToken Advance() { var t = Current(); if (_pos < _tokens.Count) _pos++; return t; }
    private void Expect(TokenType type) { if (Current().Type == type) Advance(); }

    private static double ToDouble(object? val) => val switch
    {
        double d => d,
        bool b => b ? 1 : 0,
        string s => double.TryParse(s, out var d) ? d : 0,
        null => 0,
        _ => 0,
    };

    private static bool ToBool(object? val) => val switch
    {
        bool b => b,
        double d => d != 0,
        string s => !string.IsNullOrEmpty(s) && s != "0" && !s.Equals("false", StringComparison.OrdinalIgnoreCase),
        null => false,
        _ => false,
    };

    private static string ToString(object? val) => val switch
    {
        null => "",
        double d => d.ToString("G"),
        bool b => b.ToString().ToLowerInvariant(),
        _ => val.ToString() ?? "",
    };

    private static bool IsNumeric(object? val) => val is double || (val is string s && double.TryParse(s, out _));

    private static int Compare(object? left, object? right)
    {
        if (IsNumeric(left) && IsNumeric(right))
            return ToDouble(left).CompareTo(ToDouble(right));
        return string.Compare(ToString(left), ToString(right), StringComparison.Ordinal);
    }
}
