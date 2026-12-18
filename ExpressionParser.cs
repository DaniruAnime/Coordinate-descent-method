using System;
using System.Collections.Generic;
using System.Globalization;

namespace CoordinateDescentWinFormsMono
{
    /// <summary>Parser for arithmetic expressions in x and y. Multiplication must be explicit.</summary>
    public sealed class ExpressionParser
    {
        private readonly string text;
        private int position;

        private ExpressionParser(string expression)
        {
            if (expression == null) throw new ArgumentNullException("expression");
            text = expression.Replace(',', '.');
            position = 0;
        }

        public static Func<double, double, double> Parse(string expression)
        {
            ExpressionParser parser = new ExpressionParser(expression);
            Func<double, double, double> result = parser.ParseExpression();
            parser.SkipWhiteSpace();
            if (parser.position != parser.text.Length)
                throw parser.Error("Неожиданный символ '" + parser.text[parser.position] + "'.");
            return result;
        }

        private Func<double, double, double> ParseExpression()
        {
            Func<double, double, double> left = ParseTerm();
            while (true)
            {
                SkipWhiteSpace();
                if (Match('+'))
                {
                    Func<double, double, double> right = ParseTerm();
                    Func<double, double, double> previous = left;
                    left = (x, y) => previous(x, y) + right(x, y);
                }
                else if (Match('-'))
                {
                    Func<double, double, double> right = ParseTerm();
                    Func<double, double, double> previous = left;
                    left = (x, y) => previous(x, y) - right(x, y);
                }
                else return left;
            }
        }

        private Func<double, double, double> ParseTerm()
        {
            Func<double, double, double> left = ParseUnary();
            while (true)
            {
                SkipWhiteSpace();
                if (Match('*'))
                {
                    Func<double, double, double> right = ParseUnary();
                    Func<double, double, double> previous = left;
                    left = (x, y) => previous(x, y) * right(x, y);
                }
                else if (Match('/'))
                {
                    Func<double, double, double> right = ParseUnary();
                    Func<double, double, double> previous = left;
                    left = (x, y) => previous(x, y) / right(x, y);
                }
                else return left;
            }
        }

        private Func<double, double, double> ParseUnary()
        {
            SkipWhiteSpace();
            if (Match('+')) return ParseUnary();
            if (Match('-'))
            {
                Func<double, double, double> operand = ParseUnary();
                return (x, y) => -operand(x, y);
            }
            return ParsePower();
        }

        private Func<double, double, double> ParsePower()
        {
            Func<double, double, double> left = ParsePrimary();
            SkipWhiteSpace();
            if (Match('^'))
            {
                Func<double, double, double> right = ParseUnary();
                Func<double, double, double> previous = left;
                return (x, y) => Math.Pow(previous(x, y), right(x, y));
            }
            return left;
        }

        private Func<double, double, double> ParsePrimary()
        {
            SkipWhiteSpace();
            if (Match('('))
            {
                Func<double, double, double> inside = ParseExpression();
                SkipWhiteSpace();
                if (!Match(')')) throw Error("Ожидалась закрывающая скобка ')' .");
                return inside;
            }

            if (position < text.Length && (char.IsDigit(text[position]) || text[position] == '.'))
                return ParseNumber();

            if (position < text.Length && (char.IsLetter(text[position]) || text[position] == '_'))
                return ParseIdentifier();

            throw Error("Ожидалось число, переменная или выражение в скобках.");
        }

        private Func<double, double, double> ParseNumber()
        {
            int start = position;
            bool hasExponent = false;
            while (position < text.Length)
            {
                char c = text[position];
                if (char.IsDigit(c) || c == '.') { position++; continue; }
                if ((c == 'e' || c == 'E') && !hasExponent)
                {
                    hasExponent = true;
                    position++;
                    if (position < text.Length && (text[position] == '+' || text[position] == '-')) position++;
                    continue;
                }
                break;
            }

            string token = text.Substring(start, position - start);
            double value;
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
                throw Error("Некорректное число '" + token + "'.");
            return (x, y) => value;
        }

        private Func<double, double, double> ParseIdentifier()
        {
            int start = position;
            while (position < text.Length && (char.IsLetterOrDigit(text[position]) || text[position] == '_')) position++;
            string name = text.Substring(start, position - start).ToLowerInvariant();

            if (name == "x") return (x, y) => x;
            if (name == "y") return (x, y) => y;
            if (name == "pi") return (x, y) => Math.PI;
            if (name == "e") return (x, y) => Math.E;

            SkipWhiteSpace();
            if (!Match('(')) throw Error("Неизвестное имя '" + name + "'. Для функции нужны скобки, например sin(x).");
            Func<double, double, double> argument = ParseExpression();
            SkipWhiteSpace();
            if (!Match(')')) throw Error("Ожидалась ')' после аргумента функции '" + name + "'.");

            switch (name)
            {
                case "sin": return (x, y) => Math.Sin(argument(x, y));
                case "cos": return (x, y) => Math.Cos(argument(x, y));
                case "tan": return (x, y) => Math.Tan(argument(x, y));
                case "asin": return (x, y) => Math.Asin(argument(x, y));
                case "acos": return (x, y) => Math.Acos(argument(x, y));
                case "atan": return (x, y) => Math.Atan(argument(x, y));
                case "sqrt": return (x, y) => Math.Sqrt(argument(x, y));
                case "abs": return (x, y) => Math.Abs(argument(x, y));
                case "exp": return (x, y) => Math.Exp(argument(x, y));
                case "ln":
                case "log": return (x, y) => Math.Log(argument(x, y));
                case "log10": return (x, y) => Math.Log10(argument(x, y));
                case "sinh": return (x, y) => Math.Sinh(argument(x, y));
                case "cosh": return (x, y) => Math.Cosh(argument(x, y));
                case "tanh": return (x, y) => Math.Tanh(argument(x, y));
                default: throw Error("Функция '" + name + "' не поддерживается.");
            }
        }

        private bool Match(char expected)
        {
            if (position < text.Length && text[position] == expected) { position++; return true; }
            return false;
        }

        private void SkipWhiteSpace()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
        }

        private FormatException Error(string message)
        {
            return new FormatException(message + " Позиция: " + (position + 1) + ".");
        }
    }
}
