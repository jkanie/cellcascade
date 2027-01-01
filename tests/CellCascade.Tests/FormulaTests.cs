namespace CellCascade.Tests;

public class FormulaTests
{
    [Theory]
    [InlineData("=1+2*3", "7")]
    [InlineData("=(1+2)*3", "9")]
    [InlineData("=-2^2", "4")]
    [InlineData("=2^3^2", "64")]
    [InlineData("=2^-1", "0.5")]
    [InlineData("=50%", "0.5")]
    [InlineData("=-50%*2", "-1")]
    [InlineData("=10-2-3", "5")]
    [InlineData("=12/3/2", "2")]
    [InlineData("=\"a\"&1+1", "a2")]
    [InlineData("=1+1=2", "TRUE")]
    [InlineData("=1e3", "1000")]
    [InlineData("=.5", "0.5")]
    [InlineData("=1/3", "0.333333333333333")]
    [InlineData("=10^20", "1E+20")]
    [InlineData("=\"say \"\"hi\"\"\"", "say \"hi\"")]
    [InlineData("= 1 + 2 ", "3")]
    public void Follows_Excel_operator_order(string formula, string expected)
    {
        Assert.Equal(expected, Eval.Display(formula));
    }

    [Theory]
    [InlineData("=\"A\"=\"a\"", "TRUE")]
    [InlineData("=1<\"a\"", "TRUE")]
    [InlineData("=\"z\"<TRUE", "TRUE")]
    [InlineData("=FALSE<TRUE", "TRUE")]
    [InlineData("=2>=2", "TRUE")]
    [InlineData("=\"b\"<>\"B\"", "FALSE")]
    [InlineData("=A1=0", "TRUE")]
    [InlineData("=A1=\"\"", "TRUE")]
    public void Compares_across_types_as_Excel_does(string formula, string expected)
    {
        Assert.Equal(expected, Eval.Display(formula));
    }

    [Theory]
    [InlineData("=1/0", "#DIV/0!")]
    [InlineData("=0^0", "#NUM!")]
    [InlineData("=0^-1", "#DIV/0!")]
    [InlineData("=(-8)^(1/3)", "#NUM!")]
    [InlineData("=10^400", "#NUM!")]
    [InlineData("=\"x\"+1", "#VALUE!")]
    [InlineData("=A1:A2", "#VALUE!")]
    [InlineData("=FOO(1)", "#NAME?")]
    [InlineData("=(1/0)+(\"x\"+1)", "#DIV/0!")]
    [InlineData("=(\"x\"+1)+(1/0)", "#VALUE!")]
    public void Gives_error_values(string formula, string expected)
    {
        Assert.Equal(expected, Eval.Display(formula));
    }

    [Theory]
    [InlineData("=\"3\"+1", "4")]
    [InlineData("=\"50%\"+0", "0.5")]
    [InlineData("=\" 2.5% \"*100", "2.5")]
    [InlineData("=TRUE+1", "2")]
    [InlineData("=A1", "0")]
    [InlineData("=A1&\"x\"", "x")]
    [InlineData("=1&TRUE", "1TRUE")]
    public void Turns_values_into_the_type_an_operator_needs(string formula, string expected)
    {
        Assert.Equal(expected, Eval.Display(formula));
    }

    [Fact]
    public void Reads_a_percent_in_text_as_typed_input_reads_it()
    {
        // '50% is text in the cell. In arithmetic it is 0.5, as the typed number 50% is.
        Assert.Equal("1", Eval.Display("=A1*2", ("A1", "'50%")));
        Assert.Equal("#VALUE!", Eval.Display("=A1*2", ("A1", "'%")));
    }

    [Fact]
    public void Reads_absolute_references_like_plain_ones()
    {
        Assert.Equal("6", Eval.Display("=$A$1+A$1+$A1", ("A1", "2")));
    }

    [Theory]
    [InlineData("=1+")]
    [InlineData("=(1")]
    [InlineData("=SUM(")]
    [InlineData("=\"abc")]
    [InlineData("=NOT(1,2)")]
    [InlineData("=IF(1)")]
    [InlineData("=VLOOKUP(1,A1:B2)")]
    [InlineData("=A0")]
    [InlineData("=1 2")]
    [InlineData("=FOO")]
    [InlineData("=A1:")]
    [InlineData("=A1:A200000")]
    [InlineData("=1#")]
    [InlineData("=$A")]
    [InlineData("=")]
    [InlineData("=   ")]
    public void Refuses_formulas_that_cannot_be_read(string formula)
    {
        var sheet = new Sheet();
        var error = Assert.Throws<FormulaException>(() => sheet.Set(CellAddress.Parse("B2"), formula));
        Assert.StartsWith("B2: ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Takes_a_range_of_100000_cells_but_not_more()
    {
        Assert.Equal("0", Eval.Display("=SUM(A1:A100000)"));
        Assert.Throws<FormulaException>(() => Eval.Display("=SUM(A1:A100001)"));
    }

    [Theory]
    [InlineData("(", ")")]
    [InlineData("ABS(", ")")]
    [InlineData("-", "")]
    public void Takes_64_levels_of_brackets_calls_signs_but_not_65(string open, string close)
    {
        string Nested(int levels) => "=" + string.Concat(Enumerable.Repeat(open, levels)) + "1" + string.Concat(Enumerable.Repeat(close, levels));

        Assert.Equal("1", Eval.Display(Nested(Parser.MaxNesting)));
        var error = Assert.Throws<FormulaException>(() => Eval.Display(Nested(Parser.MaxNesting + 1)));
        Assert.Contains("nests deeper than 64 levels", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_brackets_nested_to_the_input_limit_without_a_stack_overflow()
    {
        // 4,095 brackets fill the 8,192 characters. Before the nesting limit, this formula ended the process.
        var formula = "=" + new string('(', 4_095) + "1" + new string(')', 4_095);
        Assert.Equal(Parser.MaxInputLength, formula.Length);
        var error = OnSmallStack(() => Assert.Throws<FormulaException>(() => Eval.Display(formula)));
        Assert.Contains("position 65", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("+1", 4_095, "4096")]
    [InlineData("&1", 4_095, "1111")]
    [InlineData("^1", 4_095, "1")]
    [InlineData("=1", 4_095, "FALSE")]
    [InlineData("%", 8_190, "0")]
    public void Works_out_an_operator_chain_as_long_as_the_input_allows(string link, int count, string start)
    {
        // A chain such as 1+1+1+... nests 1 node per operator. The evaluator walks it with a loop, so even a 256 KB
        // stack is enough.
        var formula = "=1" + string.Concat(Enumerable.Repeat(link, count));
        Assert.True(formula.Length <= Parser.MaxInputLength);
        var display = OnSmallStack(() => Eval.Display(formula));
        Assert.StartsWith(start, display, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_the_left_most_error_in_a_long_chain()
    {
        var formula = "=1" + string.Concat(Enumerable.Repeat("+1", 2_000)) + "+1/0" + string.Concat(Enumerable.Repeat("+\"x\"", 500));
        Assert.Equal("#DIV/0!", OnSmallStack(() => Eval.Display(formula)));
    }

    private static T OnSmallStack<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    result = work();
                }
                catch (Exception e)
                {
                    failure = e;
                }
            },
            256 * 1024);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw failure;
        }

        return result;
    }

    [Fact]
    public void Names_the_position_of_a_fault()
    {
        var error = Assert.Throws<FormulaException>(() => Parser.Parse("1+*2"));
        Assert.Contains("position 3", error.Message, StringComparison.Ordinal);
    }
}
