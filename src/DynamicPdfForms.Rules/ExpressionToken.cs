namespace DynamicPdfForms.Rules;

public enum TokenType
{
    Number, String, Identifier, Plus, Minus, Multiply, Divide,
    LParen, RParen, Comma, Dot, Equals, NotEquals, LessThan, GreaterThan,
    LessEqual, GreaterEqual, And, Or, Not, Keyword, EOF, Unknown,
}

public sealed record ExpressionToken(TokenType Type, string Value, int Position);
