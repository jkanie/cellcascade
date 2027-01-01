using System.Collections.Frozen;
using System.Text;

namespace CellCascade;

/// <summary>The built-in functions. Names ignore case.</summary>
public static class Functions
{
    private const int Many = 255;

    private static readonly FrozenDictionary<string, (int Min, int Max)> Arity = new Dictionary<string, (int, int)>
    {
        ["SUM"] = (1, Many),
        ["AVERAGE"] = (1, Many),
        ["MIN"] = (1, Many),
        ["MAX"] = (1, Many),
        ["PRODUCT"] = (1, Many),
        ["COUNT"] = (1, Many),
        ["COUNTA"] = (1, Many),
        ["AND"] = (1, Many),
        ["OR"] = (1, Many),
        ["XOR"] = (1, Many),
        ["NOT"] = (1, 1),
        ["IF"] = (2, 3),
        ["IFERROR"] = (2, 2),
        ["ABS"] = (1, 1),
        ["ROUND"] = (2, 2),
        ["ROUNDUP"] = (2, 2),
        ["ROUNDDOWN"] = (2, 2),
        ["INT"] = (1, 1),
        ["TRUNC"] = (1, 2),
        ["EVEN"] = (1, 1),
        ["ODD"] = (1, 1),
        ["FACT"] = (1, 1),
        ["GCD"] = (1, Many),
        ["LCM"] = (1, Many),
        ["SIGN"] = (1, 1),
        ["SQRT"] = (1, 1),
        ["POWER"] = (2, 2),
        ["EXP"] = (1, 1),
        ["LN"] = (1, 1),
        ["LOG"] = (1, 2),
        ["LOG10"] = (1, 1),
        ["PI"] = (0, 0),
        ["DEGREES"] = (1, 1),
        ["RADIANS"] = (1, 1),
        ["SIN"] = (1, 1),
        ["COS"] = (1, 1),
        ["TAN"] = (1, 1),
        ["MOD"] = (2, 2),
        ["QUOTIENT"] = (2, 2),
        ["COMBIN"] = (2, 2),
        ["PERMUT"] = (2, 2),
        ["CONCAT"] = (1, Many),
        ["LEN"] = (1, 1),
        ["UPPER"] = (1, 1),
        ["LOWER"] = (1, 1),
        ["LEFT"] = (1, 2),
        ["RIGHT"] = (1, 2),
        ["MID"] = (3, 3),
        ["TRIM"] = (1, 1),
        ["FIND"] = (2, 3),
        ["SUBSTITUTE"] = (3, 4),
        ["SEARCH"] = (2, 3),
        ["REPLACE"] = (4, 4),
        ["PROPER"] = (1, 1),
        ["REPT"] = (2, 2),
        ["VLOOKUP"] = (3, 4),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names of the built-in functions, in alphabetical order.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. Arity.Keys.Order(StringComparer.Ordinal)];

    /// <summary>
    /// Refuses a call with the wrong number of arguments, as Excel refuses to enter one.
    /// An unknown name passes, because Excel takes it and shows #NAME? in the cell.
    /// </summary>
    public static void CheckArity(string name, int count, int position)
    {
        if (Arity.TryGetValue(name, out var arity) && (count < arity.Min || count > arity.Max))
        {
            var wanted = arity.Min == arity.Max ? $"{arity.Min}" : arity.Max == Many ? $"at least {arity.Min}" : $"{arity.Min} to {arity.Max}";
            var noun = arity.Min == 1 && arity.Max is 1 or Many ? "argument" : "arguments";
            throw new FormulaException($"{name} at position {position + 1} takes {wanted} {noun}, not {count}.");
        }
    }

    internal static CellValue Call(CallExpr call, IValueSource source)
    {
        var args = call.Arguments;
        return call.Name switch
        {
            "SUM" => Aggregate(args, source, values => values.Sum()),
            "AVERAGE" => Aggregate(args, source, values => values.Count == 0 ? double.NaN : values.Average(), emptyIsDivideByZero: true),
            "MIN" => Aggregate(args, source, values => values.Count == 0 ? 0 : values.Min()),
            "MAX" => Aggregate(args, source, values => values.Count == 0 ? 0 : values.Max()),
            "PRODUCT" => Aggregate(args, source, values => values.Count == 0 ? 0 : values.Aggregate(1.0, (product, value) => product * value)),
            "COUNT" => Count(args, source),
            "COUNTA" => CountA(args, source),
            "AND" => Logical(args, source, (trues, tested) => trues == tested),
            "OR" => Logical(args, source, (trues, _) => trues > 0),
            // XOR is TRUE when an odd number of its values are TRUE, as Microsoft documents it.
            "XOR" => Logical(args, source, (trues, _) => trues % 2 == 1),
            "NOT" => Not(args[0], source),
            "IF" => If(args, source),
            "IFERROR" => IfError(args, source),
            "ABS" => NumberFunction(args[0], source, Math.Abs),
            "ROUND" => Round(args, source, Rounding.HalfAwayFromZero),
            "ROUNDUP" => Round(args, source, Rounding.AwayFromZero),
            "ROUNDDOWN" => Round(args, source, Rounding.TowardZero),
            "INT" => NumberFunction(args[0], source, Math.Floor),
            // TRUNC drops digits toward 0, so with num_digits it is ROUNDDOWN. Without it, num_digits is 0.
            "EVEN" => NumberFunction(args[0], source, Even),
            "ODD" => NumberFunction(args[0], source, Odd),
            "FACT" => NumberFunction(args[0], source, Fact),
            "GCD" => WholeNumbers(args, source, Gcd),
            "LCM" => WholeNumbers(args, source, Lcm),
            "TRUNC" => args.Count == 1 ? NumberFunction(args[0], source, Math.Truncate) : Round(args, source, Rounding.TowardZero),
            "SIGN" => NumberFunction(args[0], source, number => Math.Sign(number)),
            // Math.Sqrt gives NaN below 0, which CellValue.Of turns into #NUM!, as SQRT does in Excel.
            "SQRT" => NumberFunction(args[0], source, Math.Sqrt),
            "POWER" => PowerFunction(args, source),
            // A result that overflows (EXP(1000)) or a log of 0 or below is not finite, and CellValue.Of makes it #NUM!.
            "EXP" => NumberFunction(args[0], source, Math.Exp),
            "LN" => NumberFunction(args[0], source, Math.Log),
            // As with LN, a log of 0 or below is not finite and becomes #NUM!.
            "LOG10" => NumberFunction(args[0], source, Math.Log10),
            "LOG" => Log(args, source),
            "PI" => CellValue.Of(Math.PI),
            // An angle too large to hold once converted is #NUM!, as for EXP.
            "DEGREES" => NumberFunction(args[0], source, angle => angle * 180 / Math.PI),
            "RADIANS" => NumberFunction(args[0], source, angle => angle * Math.PI / 180),
            // The angle is in radians, as in Excel: RADIANS turns degrees into radians 1st.
            "SIN" => NumberFunction(args[0], source, Math.Sin),
            "COS" => NumberFunction(args[0], source, Math.Cos),
            "TAN" => NumberFunction(args[0], source, Math.Tan),
            "MOD" => Mod(args, source),
            "QUOTIENT" => Quotient(args, source),
            "COMBIN" => Choose(args, source, ordered: false),
            "PERMUT" => Choose(args, source, ordered: true),
            "CONCAT" => Concat(args, source),
            "LEN" => TextFunction(args[0], source, text => CellValue.Of(text.Length)),
            "UPPER" => TextFunction(args[0], source, text => CellValue.Of(text.ToUpperInvariant())),
            "LOWER" => TextFunction(args[0], source, text => CellValue.Of(text.ToLowerInvariant())),
            "LEFT" => Take(args, source, fromEnd: false),
            "RIGHT" => Take(args, source, fromEnd: true),
            "MID" => Mid(args, source),
            "TRIM" => TextFunction(args[0], source, text => CellValue.Of(Trim(text))),
            "FIND" => Find(args, source),
            "SUBSTITUTE" => Substitute(args, source),
            "SEARCH" => Search(args, source),
            "REPLACE" => Replace(args, source),
            "PROPER" => TextFunction(args[0], source, text => CellValue.Of(Proper(text))),
            "REPT" => Rept(args, source),
            "VLOOKUP" => VLookup(args, source),
            _ => CellValue.Error(ErrorKind.Name),
        };
    }

    /// <summary>The cells of an argument that is a range or a single cell reference, else null.</summary>
    private static IEnumerable<CellValue>? CellsOf(Expr arg, IValueSource source) => arg switch
    {
        RangeExpr range => range.Cells().Select(source.ValueAt),
        CellExpr cell => [source.ValueAt(cell.Address)],
        _ => null,
    };

    /// <summary>
    /// SUM, AVERAGE, MIN, MAX, PRODUCT. In a range or a cell reference, only numbers count. An error stops the sum.
    /// A value typed straight into the call is turned into a number, so SUM("3", TRUE) is 4.
    /// </summary>
    private static CellValue Aggregate(IReadOnlyList<Expr> args, IValueSource source, Func<List<double>, double> combine, bool emptyIsDivideByZero = false)
    {
        var numbers = new List<double>();
        foreach (var arg in args)
        {
            var cells = CellsOf(arg, source);
            if (cells is not null)
            {
                foreach (var value in cells)
                {
                    switch (value)
                    {
                        case ErrorValue:
                            return value;
                        case NumberValue n:
                            numbers.Add(n.Number);
                            break;
                    }
                }

                continue;
            }

            if (!Evaluator.TryNumber(Evaluator.Evaluate(arg, source), out var number, out var error))
            {
                return error!;
            }

            numbers.Add(number);
        }

        if (emptyIsDivideByZero && numbers.Count == 0)
        {
            return CellValue.Error(ErrorKind.DivideByZero);
        }

        return CellValue.Of(combine(numbers));
    }

    /// <summary>COUNT: numbers in ranges and references, plus typed values that can be read as a number.</summary>
    private static CellValue Count(IReadOnlyList<Expr> args, IValueSource source)
    {
        var count = 0;
        foreach (var arg in args)
        {
            var cells = CellsOf(arg, source);
            if (cells is not null)
            {
                count += cells.Count(value => value is NumberValue);
            }
            else if (Evaluator.TryNumber(Evaluator.Evaluate(arg, source), out _, out _))
            {
                count++;
            }
        }

        return CellValue.Of(count);
    }

    /// <summary>COUNTA: every cell that is not blank (errors included), plus every typed value.</summary>
    private static CellValue CountA(IReadOnlyList<Expr> args, IValueSource source)
    {
        var count = 0;
        foreach (var arg in args)
        {
            var cells = CellsOf(arg, source);
            count += cells is not null ? cells.Count(value => value is not BlankValue) : 1;
        }

        return CellValue.Of(count);
    }

    /// <summary>
    /// AND, OR, XOR. In ranges, text and blank cells are skipped. With no value to test, the result is #VALUE!.
    /// decide gets the count of TRUE values and the count of values tested.
    /// </summary>
    private static CellValue Logical(IReadOnlyList<Expr> args, IValueSource source, Func<int, int, bool> decide)
    {
        var tested = 0;
        var trues = 0;
        foreach (var arg in args)
        {
            var cells = CellsOf(arg, source);
            IEnumerable<CellValue> values = cells is not null
                ? cells.Where(value => value is not TextValue and not BlankValue)
                : [Evaluator.Evaluate(arg, source)];
            foreach (var value in values)
            {
                if (!Evaluator.TryBool(value, out var flag, out var error))
                {
                    return error!;
                }

                tested++;
                trues += flag ? 1 : 0;
            }
        }

        return tested > 0 ? CellValue.Of(decide(trues, tested)) : CellValue.Error(ErrorKind.Value);
    }

    private static CellValue Not(Expr arg, IValueSource source) =>
        Evaluator.TryBool(Scalar(arg, source), out var flag, out var error) ? CellValue.Of(!flag) : error!;

    /// <summary>IF evaluates only the branch that it returns, so an error in the other branch does no harm.</summary>
    private static CellValue If(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryBool(Scalar(args[0], source), out var condition, out var error))
        {
            return error!;
        }

        if (condition)
        {
            return Scalar(args[1], source);
        }

        return args.Count > 2 ? Scalar(args[2], source) : CellValue.False;
    }

    /// <summary>IFERROR evaluates its 2nd argument only when the 1st gives an error.</summary>
    private static CellValue IfError(IReadOnlyList<Expr> args, IValueSource source)
    {
        var value = Scalar(args[0], source);
        return value is ErrorValue ? Scalar(args[1], source) : value;
    }

    private static CellValue NumberFunction(Expr arg, IValueSource source, Func<double, double> function) =>
        Evaluator.TryNumber(Scalar(arg, source), out var number, out var error) ? CellValue.Of(function(number)) : error!;

    private static CellValue TextFunction(Expr arg, IValueSource source, Func<string, CellValue> function) =>
        Evaluator.TryText(Scalar(arg, source), out var text, out var error) ? function(text) : error!;

    /// <summary>
    /// LEFT and RIGHT take num_chars characters (1 when it is left out) from the start or the end of the text, or all
    /// of it when num_chars is longer. A fraction is cut toward 0, and a count below 0 gives #VALUE!.
    /// </summary>
    private static CellValue Take(IReadOnlyList<Expr> args, IValueSource source, bool fromEnd)
    {
        if (!Evaluator.TryText(Scalar(args[0], source), out var text, out var error))
        {
            return error!;
        }

        var count = 1.0;
        if (args.Count == 2 && !Evaluator.TryNumber(Scalar(args[1], source), out count, out error))
        {
            return error!;
        }

        if (count < 0)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        var n = (int)Math.Min(Math.Truncate(count), text.Length);
        return CellValue.Of(fromEnd ? text[^n..] : text[..n]);
    }

    /// <summary>
    /// MID(text, start_num, num_chars) counts from 1. A start past the end gives empty text, a start below 1 or a
    /// negative count gives #VALUE!, and a count past the end stops at the end, as Microsoft documents.
    /// </summary>
    private static CellValue Mid(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryText(Scalar(args[0], source), out var text, out var error))
        {
            return error!;
        }

        if (!Evaluator.TryNumber(Scalar(args[1], source), out var start, out error))
        {
            return error!;
        }

        if (!Evaluator.TryNumber(Scalar(args[2], source), out var count, out error))
        {
            return error!;
        }

        start = Math.Truncate(start);
        count = Math.Truncate(count);
        if (start < 1 || count < 0)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        if (start > text.Length)
        {
            return CellValue.Of(string.Empty);
        }

        var from = (int)start - 1;
        return CellValue.Of(text.Substring(from, (int)Math.Min(count, text.Length - from)));
    }

    /// <summary>
    /// FIND(find_text, within_text, start_num) gives the position (from 1) of the 1st find_text in within_text at or
    /// after start_num (1 when it is left out). Case counts, and ? and * are plain characters. As Microsoft
    /// documents, a start_num that is not above 0 or is past the length of within_text gives #VALUE!, an empty
    /// find_text matches at start_num, and text that is not found gives #VALUE!. A fraction is cut toward 0.
    /// </summary>
    private static CellValue Find(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryText(Scalar(args[0], source), out var find, out var error)
            || !Evaluator.TryText(Scalar(args[1], source), out var within, out error))
        {
            return error!;
        }

        var start = 1.0;
        if (args.Count == 3 && !Evaluator.TryNumber(Scalar(args[2], source), out start, out error))
        {
            return error!;
        }

        start = Math.Truncate(start);
        if (start < 1 || start > within.Length)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        var at = within.IndexOf(find, (int)start - 1, StringComparison.Ordinal);
        return at < 0 ? CellValue.Error(ErrorKind.Value) : CellValue.Of(at + 1);
    }

    /// <summary>
    /// SEARCH(find_text, within_text, start_num) is FIND without case, and with wild-cards in find_text: ? matches
    /// any 1 character and * any run of characters, while ~ before ? or * matches that character itself. The start
    /// rules and the #VALUE! cases are those of FIND, as Microsoft documents for SEARCH.
    /// </summary>
    private static CellValue Search(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryText(Scalar(args[0], source), out var find, out var error)
            || !Evaluator.TryText(Scalar(args[1], source), out var within, out error))
        {
            return error!;
        }

        var start = 1.0;
        if (args.Count == 3 && !Evaluator.TryNumber(Scalar(args[2], source), out start, out error))
        {
            return error!;
        }

        start = Math.Truncate(start);
        if (start < 1 || start > within.Length)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        var index = WildcardIndex(find, within, (int)start - 1);
        return index >= 0 ? CellValue.Of(index + 1) : CellValue.Error(ErrorKind.Value);
    }

    /// <summary>
    /// The index where SEARCH's find_text 1st matches within, from index start, or -1. Case is ignored as = ignores it
    /// (ordinal, upper case of the invariant culture). ? matches any 1 character and * any run, and ~ before ? or * or ~
    /// matches that character itself. The parts between the * marks are found 1 after the other, each at its earliest
    /// place. The earliest place of the 1st part is then where the match starts, because a later start leaves the other
    /// parts less room. A regular expression did this before, but find_text such as *a*a*a*a*a*a*b made it back-track
    /// past its 1 second time-out on 8,000 characters, and the time-out came out of the sheet as an exception.
    /// </summary>
    internal static int WildcardIndex(string find, string within, int start)
    {
        // Each part is a list of pieces: a run of plain text, or a run of ? marks (Text null, Length the count).
        var parts = new List<List<(string? Text, int Length)>> { new() };
        var run = new StringBuilder();
        void EndRun()
        {
            if (run.Length > 0)
            {
                parts[^1].Add((run.ToString(), run.Length));
                run.Clear();
            }
        }

        for (var i = 0; i < find.Length; i++)
        {
            var c = find[i];
            if (c == '~' && i + 1 < find.Length && find[i + 1] is '?' or '*' or '~')
            {
                run.Append(find[++i]);
            }
            else if (c == '?')
            {
                EndRun();
                if (parts[^1] is [.., (null, var count)])
                {
                    parts[^1][^1] = (null, count + 1);
                }
                else
                {
                    parts[^1].Add((null, 1));
                }
            }
            else if (c == '*')
            {
                EndRun();
                parts.Add([]);
            }
            else
            {
                run.Append(c);
            }
        }

        EndRun();
        var first = -1;
        var next = start;
        foreach (var part in parts)
        {
            var at = IndexOfPart(within, part, next);
            if (at < 0)
            {
                return -1;
            }

            first = first < 0 ? at : first;
            next = at + part.Sum(piece => piece.Length);
        }

        return first;
    }

    private static int IndexOfUpper(string within, List<(string? Text, int Length)> part, int length, int from)
    {
        // Only the places of plain text need a look: a ? matches whatever is there.
        var places = new List<int>();
        var chars = new List<char>();
        var at = 0;
        foreach (var piece in part)
        {
            for (var k = 0; k < piece.Length; k++, at++)
            {
                if (piece.Text is not null)
                {
                    places.Add(at);
                    chars.Add(char.ToUpperInvariant(piece.Text[k]));
                }
            }
        }

        var text = within.ToUpperInvariant();
        var placeAt = places.ToArray();
        var charAt = chars.ToArray();
        for (var i = from; i + length <= text.Length; i++)
        {
            var j = 0;
            while (j < placeAt.Length && text[i + placeAt[j]] == charAt[j])
            {
                j++;
            }

            if (j == placeAt.Length)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The earliest index, from index from, where every piece of part matches within in turn.</summary>
    private static int IndexOfPart(string within, List<(string? Text, int Length)> part, int from)
    {
        if (part.Count == 0)
        {
            return from;
        }

        if (part is [(string only, _)])
        {
            return within.IndexOf(only, from, StringComparison.OrdinalIgnoreCase);
        }

        var length = part.Sum(piece => piece.Length);
        if (!within.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF') && !part.Any(piece => piece.Text?.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF') == true))
        {
            // With no surrogate pairs, ordinal ignore-case is 1 upper-case character against another, so plain arrays
            // of upper-case characters give the same answer much faster than 1 compare call per piece.
            return IndexOfUpper(within, part, length, from);
        }

        for (var i = from; i + length <= within.Length; i++)
        {
            var at = i;
            var matches = true;
            foreach (var piece in part)
            {
                if (piece.Text is not null && !within.AsSpan(at, piece.Length).Equals(piece.Text, StringComparison.OrdinalIgnoreCase))
                {
                    matches = false;
                    break;
                }

                at += piece.Length;
            }

            if (matches)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// PROPER(text): as Microsoft documents it, a letter that follows a character other than a letter (or starts the
    /// text) becomes upper case, and every other letter becomes lower case.
    /// </summary>
    internal static string Proper(string text)
    {
        var chars = text.ToCharArray();
        var afterLetter = false;
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsLetter(chars[i]))
            {
                chars[i] = afterLetter ? char.ToLowerInvariant(chars[i]) : char.ToUpperInvariant(chars[i]);
                afterLetter = true;
            }
            else
            {
                afterLetter = false;
            }
        }

        return new string(chars);
    }

    /// <summary>
    /// REPT(text, number_times) repeats text. As Microsoft documents it, 0 gives "", a fraction is cut toward 0, and a
    /// result longer than 32,767 characters gives #VALUE!. A negative number_times gives #VALUE! too.
    /// </summary>
    private static CellValue Rept(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryText(Scalar(args[0], source), out var text, out var error)
            || !Evaluator.TryNumber(Scalar(args[1], source), out var times, out error))
        {
            return error!;
        }

        times = Math.Truncate(times);
        if (times < 0 || times * text.Length > CellValue.MaxTextLength)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        return CellValue.Of(text.Length == 0 ? text : string.Concat(Enumerable.Repeat(text, (int)times)));
    }

    /// <summary>
    /// REPLACE(old_text, start_num, num_chars, new_text) puts new_text in place of num_chars characters of old_text
    /// from position start_num (from 1). A start past the end adds new_text at the end, and a span past the end stops
    /// there. A start_num below 1 or a num_chars below 0 gives #VALUE!. Fractions are cut toward 0.
    /// </summary>
    private static CellValue Replace(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryText(Scalar(args[0], source), out var text, out var error)
            || !Evaluator.TryNumber(Scalar(args[1], source), out var start, out error)
            || !Evaluator.TryNumber(Scalar(args[2], source), out var count, out error)
            || !Evaluator.TryText(Scalar(args[3], source), out var replacement, out error))
        {
            return error!;
        }

        start = Math.Truncate(start);
        count = Math.Truncate(count);
        if (start < 1 || count < 0)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        var from = (int)Math.Min(start - 1, text.Length);
        var to = (int)Math.Min(from + count, text.Length);
        return CellValue.Of(string.Concat(text.AsSpan(0, from), replacement, text.AsSpan(to)));
    }

    /// <summary>
    /// SUBSTITUTE(text, old_text, new_text, instance_num) puts new_text in place of every old_text, or only of the
    /// instance_num-th 1 (counted from 1, each match after the end of the last) when it is given. Case counts. An empty old_text, or an
    /// instance that is not there, leaves the text as it is. An instance_num below 1 gives #VALUE!, and a fraction is
    /// cut toward 0.
    /// </summary>
    private static CellValue Substitute(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryText(Scalar(args[0], source), out var text, out var error)
            || !Evaluator.TryText(Scalar(args[1], source), out var old, out error)
            || !Evaluator.TryText(Scalar(args[2], source), out var replacement, out error))
        {
            return error!;
        }

        if (args.Count < 4)
        {
            if (old.Length == 0)
            {
                return CellValue.Of(text);
            }

            // Count first: 32,767 a's with each a made 32,767 characters long would need 2 GB before the length check.
            var count = 0;
            for (var found = text.IndexOf(old, StringComparison.Ordinal); found >= 0; found = text.IndexOf(old, found + old.Length, StringComparison.Ordinal))
            {
                count++;
            }

            return text.Length + ((long)count * (replacement.Length - old.Length)) > CellValue.MaxTextLength
                ? CellValue.Error(ErrorKind.Value)
                : CellValue.Of(text.Replace(old, replacement, StringComparison.Ordinal));
        }

        if (!Evaluator.TryNumber(Scalar(args[3], source), out var instance, out error))
        {
            return error!;
        }

        instance = Math.Truncate(instance);
        if (instance < 1)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        if (old.Length == 0)
        {
            return CellValue.Of(text);
        }

        var at = -old.Length;
        for (var seen = 0; seen < instance; seen++)
        {
            at = text.IndexOf(old, at + old.Length, StringComparison.Ordinal);
            if (at < 0)
            {
                return CellValue.Of(text);
            }
        }

        return CellValue.Of(string.Concat(text.AsSpan(0, at), replacement, text.AsSpan(at + old.Length)));
    }

    /// <summary>TRIM drops the spaces (character 32 only) at both ends and leaves 1 space between words.</summary>
    private static string Trim(string text) =>
        string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private enum Rounding
    {
        HalfAwayFromZero,
        AwayFromZero,
        TowardZero,
    }

    /// <summary>
    /// ROUND rounds half away from 0, as Excel does, so ROUND(2.5, 0) is 3 and ROUND(-2.5, 0) is -3.
    /// ROUNDUP rounds away from 0, so ROUNDUP(-3.14159, 1) is -3.2. ROUNDDOWN rounds toward 0, so
    /// ROUNDDOWN(-3.14159, 1) is -3.1. A negative 2nd argument rounds to the left of the decimal point.
    /// </summary>
    private static CellValue Round(IReadOnlyList<Expr> args, IValueSource source, Rounding rounding)
    {
        if (!Evaluator.TryNumber(Scalar(args[0], source), out var number, out var error))
        {
            return error!;
        }

        if (!Evaluator.TryNumber(Scalar(args[1], source), out var places, out error))
        {
            return error!;
        }

        var digits = (int)Math.Truncate(Math.Clamp(places, -308, 308));
        if (digits > 15)
        {
            return CellValue.Of(number);
        }

        var mode = rounding switch
        {
            Rounding.HalfAwayFromZero => MidpointRounding.AwayFromZero,
            Rounding.TowardZero => MidpointRounding.ToZero,
            _ => number < 0 ? MidpointRounding.ToNegativeInfinity : MidpointRounding.ToPositiveInfinity,
        };

        // A double holds 1.005 as 1.00499999..., which rounds to 1. The decimal conversion keeps 15 digits,
        // which gives exactly 1.005, so ROUND(1.005, 2) is 1.01, as in Excel. For the same reason,
        // ROUNDUP(0.1 + 0.2, 1) is 0.3, not 0.4.
        if (digits >= 0)
        {
            if (Math.Abs(number) < 7.9e27)
            {
                return CellValue.Of((double)Math.Round((decimal)number, digits, mode));
            }

            return CellValue.Of(Math.Round(number, digits, mode));
        }

        var factor = Math.Pow(10, -digits);
        return CellValue.Of(Math.Round(number / factor, mode) * factor);
    }

    /// <summary>MOD(number, divisor) has the sign of the divisor, as in Excel, so MOD(-3, 2) is 1. A divisor of 0 gives #DIV/0!.</summary>
    /// <summary>POWER(number, power) is the same as number^power.</summary>
    private static CellValue PowerFunction(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryNumber(Scalar(args[0], source), out var number, out var error))
        {
            return error!;
        }

        return Evaluator.TryNumber(Scalar(args[1], source), out var power, out error) ? Evaluator.Power(number, power) : error!;
    }

    /// <summary>
    /// LOG(number, base) with base 10 when it is left out, as Microsoft documents. A number or base of 0 or below is
    /// #NUM!, as with LN. A base of 1 divides by LN(1), which is 0, so it is #DIV/0!.
    /// </summary>
    private static CellValue Log(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryNumber(Scalar(args[0], source), out var number, out var error))
        {
            return error!;
        }

        if (args.Count == 1)
        {
            return CellValue.Of(Math.Log10(number));
        }

        if (!Evaluator.TryNumber(Scalar(args[1], source), out var logBase, out error))
        {
            return error!;
        }

        if (number <= 0 || logBase <= 0)
        {
            return CellValue.Error(ErrorKind.Number);
        }

        return logBase == 1 ? CellValue.Error(ErrorKind.DivideByZero) : CellValue.Of(Math.Log(number) / Math.Log(logBase));
    }

    private static CellValue Mod(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryNumber(Scalar(args[0], source), out var number, out var error))
        {
            return error!;
        }

        if (!Evaluator.TryNumber(Scalar(args[1], source), out var divisor, out error))
        {
            return error!;
        }

        if (divisor == 0)
        {
            return CellValue.Error(ErrorKind.DivideByZero);
        }

        return CellValue.Of(number - (divisor * Math.Floor(number / divisor)));
    }

    /// <summary>EVEN rounds away from 0 to an even whole number: EVEN(1.5) is 2, EVEN(-1) is -2, EVEN(2) stays 2.</summary>
    private static double Even(double x)
    {
        var away = Math.Ceiling(Math.Abs(x) / 2) * 2;
        return x < 0 ? -away : away;
    }

    /// <summary>ODD rounds away from 0 to an odd whole number: ODD(2) is 3, ODD(-2) is -3, and ODD(0) is 1.</summary>
    private static double Odd(double x)
    {
        var away = Math.Ceiling(Math.Abs(x));
        if (away % 2 == 0)
        {
            away += 1;
        }

        return x < 0 ? -away : away;
    }

    /// <summary>
    /// FACT gives the factorial of the whole part of its number, so FACT(1.9) is 1. Below 0 it gives NaN, and from 171
    /// on the product does not fit in a double. CellValue.Of makes both #NUM!.
    /// </summary>
    private static double Fact(double x)
    {
        if (x < 0)
        {
            return double.NaN;
        }

        var n = Math.Floor(x);
        var product = 1.0;
        for (var i = 2.0; i <= n && !double.IsInfinity(product); i++)
        {
            product *= i;
        }

        return product;
    }

    /// <summary>
    /// GCD and LCM take the numbers as SUM does, each cut to its whole part. Below 0 or from 2^53 on, a number gives
    /// #NUM!, as Microsoft documents, and so does an LCM from 2^53 on. With no number at all, the result is #VALUE!.
    /// </summary>
    private static CellValue WholeNumbers(IReadOnlyList<Expr> args, IValueSource source, Func<List<long>, double> combine)
    {
        var none = false;
        var result = Aggregate(args, source, values =>
        {
            none = values.Count == 0;
            if (values.Any(v => v < 0 || v >= WholeLimit))
            {
                return double.NaN;
            }

            return combine(values.Select(v => (long)Math.Truncate(v)).ToList());
        });
        return none && result is not ErrorValue ? CellValue.Error(ErrorKind.Value) : result;
    }

    private const double WholeLimit = 9007199254740992; // 2^53

    private static long Euclid(long a, long b) => b == 0 ? a : Euclid(b, a % b);

    private static double Gcd(List<long> values) => values.Aggregate(0L, Euclid);

    private static double Lcm(List<long> values)
    {
        if (values.Contains(0))
        {
            return 0;
        }

        long lcm = 1;
        foreach (var v in values)
        {
            var next = (double)(lcm / Euclid(lcm, v)) * v;
            if (next >= WholeLimit)
            {
                return double.NaN;
            }

            lcm = (long)next;
        }

        return lcm;
    }

    /// <summary>QUOTIENT(numerator, denominator): the whole part of the division, toward 0, so QUOTIENT(-10,3) is -3.</summary>
    private static CellValue Quotient(IReadOnlyList<Expr> args, IValueSource source)
    {
        if (!Evaluator.TryNumber(Scalar(args[0], source), out var numerator, out var error))
        {
            return error!;
        }

        if (!Evaluator.TryNumber(Scalar(args[1], source), out var denominator, out error))
        {
            return error!;
        }

        if (denominator == 0)
        {
            return CellValue.Error(ErrorKind.DivideByZero);
        }

        return CellValue.Of(Math.Truncate(numerator / denominator));
    }

    /// <summary>
    /// COMBIN and PERMUT: the ways to choose k of n things, without or with their order. As Microsoft documents,
    /// both numbers are cut to whole numbers, and k below 0 or above n gives #NUM!, as does n below 0 (COMBIN) or
    /// n of 0 or below (PERMUT). A result too large for a double is #NUM! too.
    /// </summary>
    private static CellValue Choose(IReadOnlyList<Expr> args, IValueSource source, bool ordered)
    {
        if (!Evaluator.TryNumber(Scalar(args[0], source), out var number, out var error))
        {
            return error!;
        }

        if (!Evaluator.TryNumber(Scalar(args[1], source), out var chosen, out error))
        {
            return error!;
        }

        var n = Math.Truncate(number);
        var k = Math.Truncate(chosen);
        if (k < 0 || n < k || (ordered ? n <= 0 : n < 0))
        {
            return CellValue.Error(ErrorKind.Number);
        }

        // Each step multiplies by the next factor of n! / (n - k)!, divided by i for COMBIN, which keeps the product
        // a whole number after every step and stops once it can no longer be held.
        var take = ordered ? k : Math.Min(k, n - k);
        var result = 1.0;
        for (var i = 1.0; i <= take && !double.IsInfinity(result); i++)
        {
            result = ordered ? result * (n - i + 1) : result * (n - i + 1) / i;
        }

        return CellValue.Of(Math.Round(result));
    }

    private static CellValue Concat(IReadOnlyList<Expr> args, IValueSource source)
    {
        var text = new System.Text.StringBuilder();
        foreach (var arg in args)
        {
            var values = CellsOf(arg, source) ?? [Evaluator.Evaluate(arg, source)];
            foreach (var value in values)
            {
                if (value is ErrorValue)
                {
                    return value;
                }

                text.Append(value.Display);
                if (text.Length > CellValue.MaxTextLength)
                {
                    // Stop here: a range of 100,000 long texts would build gigabytes before the length check.
                    return CellValue.Error(ErrorKind.Value);
                }
            }
        }

        return CellValue.Of(text.ToString());
    }

    /// <summary>
    /// VLOOKUP(value, range, column, [approximate]). An exact lookup returns the 1st row whose key equals the value.
    /// An approximate lookup (the default, as in Excel) needs the keys sorted from low to high. It returns the
    /// last row whose key is not greater than the value. Keys of another type are skipped.
    /// </summary>
    private static CellValue VLookup(IReadOnlyList<Expr> args, IValueSource source)
    {
        var lookup = Scalar(args[0], source);
        if (lookup is ErrorValue)
        {
            return lookup;
        }

        RangeExpr? range = args[1] switch
        {
            RangeExpr r => r,
            CellExpr c => new RangeExpr(c.Address, c.Address),
            _ => null,
        };
        if (range is null)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        if (!Evaluator.TryNumber(Scalar(args[2], source), out var columnNumber, out var error))
        {
            return error!;
        }

        var column = (int)Math.Truncate(columnNumber);
        if (column < 1)
        {
            return CellValue.Error(ErrorKind.Value);
        }

        if (column > range.Width)
        {
            return CellValue.Error(ErrorKind.Reference);
        }

        var approximate = true;
        if (args.Count > 3 && !Evaluator.TryBool(Scalar(args[3], source), out approximate, out error))
        {
            return error!;
        }

        if (lookup is BlankValue)
        {
            lookup = CellValue.Of(0);
        }

        int? found = null;
        for (var row = range.From.Row; row <= range.To.Row; row++)
        {
            var key = source.ValueAt(new CellAddress(range.From.Column, row));
            if (key is ErrorValue or BlankValue || key.GetType() != lookup.GetType())
            {
                continue;
            }

            var order = Evaluator.Compare(key, lookup);
            if (order == 0)
            {
                found = row;
                if (!approximate)
                {
                    break;
                }
            }
            else if (approximate && order < 0)
            {
                found = row;
            }
            else if (approximate && order > 0)
            {
                break;
            }
        }

        if (found is null)
        {
            return CellValue.Error(ErrorKind.NotAvailable);
        }

        return source.ValueAt(new CellAddress(range.From.Column + column - 1, found.Value));
    }

    /// <summary>A value for a place that takes 1 value: a 1-cell reference gives that cell. A wider range gives #VALUE!.</summary>
    private static CellValue Scalar(Expr arg, IValueSource source) => Evaluator.Evaluate(arg, source);
}
