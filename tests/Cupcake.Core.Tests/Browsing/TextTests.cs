using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Notebooks.Entities;
using Xunit;

namespace Cupcake.Core.Tests.Browsing;

public sealed class TextTests
{
    private static readonly DateTimeOffset Now = new(2027, 3, 10, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, "0s", "00:00")]
    [InlineData(-5, "0s", "00:00")]
    [InlineData(61, "1m 1s", "01:01")]
    [InlineData(3600, "1h", "1:00:00")]
    [InlineData(93784, "1d 2h 3m 4s", "26:03:04")]
    public void DurationsAreWrittenShortAndAsAClock(int seconds, string compact, string clock)
    {
        Assert.Equal(compact, Durations.Compact(seconds));
        Assert.Equal(clock, Durations.Clock(seconds));
    }

    [Theory]
    [InlineData("2027-03-10T11:59:30Z", "Just now")]
    [InlineData("2027-03-10T11:59:00Z", "1 minute ago")]
    [InlineData("2027-03-08T12:00:00Z", "2 days ago")]
    [InlineData("2027-03-10T15:00:00Z", "In 3 hours")]
    [InlineData("2027-03-03T12:00:00Z", "3 Mar 2027, 12:00")]
    [InlineData("not a date", "not a date")]
    [InlineData(null, "")]
    public void TimesAreRelativeWithinAWeek(string? value, string expected) => Assert.Equal(expected, Moments().Relative(value));

    [Theory]
    [InlineData("2027-03-09T09:00:00Z", "2027-03-09T10:30:00Z", "9 Mar 2027, 09:00 \u2013 10:30")]
    [InlineData("2027-03-09T23:00:00Z", "2027-03-10T01:00:00Z", "9 Mar 2027, 23:00 \u2013 10 Mar 2027, 01:00")]
    [InlineData("2027-03-09T09:00:00Z", null, "9 Mar 2027, 09:00 \u2013 In progress")]
    [InlineData("2027-03-11T09:00:00Z", null, "11 Mar 2027, 09:00")]
    [InlineData(null, null, "No time set")]
    public void RangesLeaveOutTheRepeatedDay(string? start, string? end, string expected) => Assert.Equal(expected, Moments().Range(start, end));

    [Fact]
    public void HtmlBecomesParagraphsWithStyles()
    {
        var text = HtmlReader.Read(
            """
            <head><title>x</title></head><style>p { color: red }</style><!-- <b>no</b> -->
            <h2>Wash</h2><p>Add  <b>5 <i>mL</i></b> &amp;
            mix</p><ol><li>One</li><li>Two<ul><li>Inner</li></ul></li></ol>
            <a href="https://example.org/a?b=1&amp;c=2">Guide</a><a href="javascript:alert(1)"> bad</a><script>if (a < b) {}</script>
            """);

        Assert.Equal("Wash\nAdd 5 mL & mix\n1. One\n2. Two\n\u2022 Inner\nGuide bad", text.PlainText);
        Assert.True(text.Paragraphs[0].IsHeading);
        Assert.Equal(
            [new RichRun("Add "), new RichRun("5 ", RunStyles.Bold), new RichRun("mL", RunStyles.Bold | RunStyles.Italic), new RichRun(" & mix")],
            text.Paragraphs[1].Runs);
        Assert.Equal(1, text.Paragraphs[4].Indent);
        Assert.Equal(["https://example.org/a?b=1&c=2", null], text.Paragraphs[5].Runs.Select(run => run.Link));
    }

    [Theory]
    [InlineData("first\nsecond", "first\nsecond")]
    [InlineData("pH < 7 and > 3", "pH < 7 and > 3")]
    [InlineData("a<b", "a<b")]
    [InlineData("a<br>b<br/>c", "a\nb\nc")]
    [InlineData("<p>open <b>never closed", "open never closed")]
    [InlineData("before<!-- never closed", "before<!-- never closed")]
    [InlineData("<p>&nbsp;</p>", "")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void AwkwardTextIsReadAsWell(string? html, string expected) => Assert.Equal(expected, HtmlReader.PlainText(html));

    [Theory]
    [InlineData("TiO<sub>2</sub>", "TiO₂")]
    [InlineData("10<sup>\u22123</sup> M", "10⁻³ M")]
    [InlineData("V<sub>max</sub>", "Vmax")]
    public void SmallDigitsStaySmall(string html, string expected) => Assert.Equal(expected, HtmlReader.PlainText(html));

    [Fact]
    public void StepTokensAreReplacedByTheReagentTheyName()
    {
        var use = new CachedStepReagent
        {
            ServerId = 4, StepClientId = Guid.NewGuid(), ReagentClientId = Guid.NewGuid(), Quantity = 2.5, Scalable = true, ScalableFactor = 3,
        };
        var reagents = new[] { new StepReagentUse(use, new CachedReagent { Name = "Tris <8>", Unit = "mL" }) };

        var text = StepText.Render(
            $"<p>Add %4.quantity% %4.UNIT% of %{use.ClientId}.name% (%4.scaled_quantity%), then %9.name% to 50% of 4.quantity%</p>", reagents);

        Assert.Equal("Add 2.5 mL of Tris <8> (7.5), then Missing reagent to 50% of 4.quantity%", text.PlainText);
        Assert.Equal(
            [TokenKind.Quantity, TokenKind.Unit, TokenKind.Name, TokenKind.ScaledQuantity, TokenKind.Missing],
            text.Paragraphs[0].Runs.Select(run => run.Token).Where(token => token != TokenKind.None));
        Assert.True(StepText.HasMissingReagents(text));
        Assert.Equal(text, StepText.Render(
            $"<p>Add %4.quantity% %4.UNIT% of %{use.ClientId}.name% (%4.scaled_quantity%), then %9.name% to 50% of 4.quantity%</p>", reagents));
    }

    [Fact]
    public void TranscriptsLoseTheirCues()
    {
        Assert.Equal(
            "Spin it\n42", Transcripts.PlainText("WEBVTT\n\n1\n00:00.000 --> 00:01.000\nSpin it\n\n2\n00:01.000 --> 00:02.000\n42\n"));
        Assert.Equal("Plain words", Transcripts.PlainText(" Plain words "));
    }

    [Fact]
    public void CalculatorNotesShowEachCalculation()
    {
        var arithmetic = CalculatorNotes.Read(
            "calculator",
            """
            [{"inputPromptFirstValue": 6, "inputPromptSecondValue": 1.5, "operation": "*", "result": 9, "scratched": true},
             {"inputPromptFirstValue": 100, "inputPromptSecondValue": 0, "operation": "log10", "result": 2},
             {"inputPromptFirstValue": 2e13, "inputPromptSecondValue": 1, "operation": "-", "result": 1e-11}]
            """);
        Assert.Equal(
            [
                new Calculation("6 × 1.5 = 9", true),
                new Calculation("log10(100) = 2", false),
                new Calculation("2.000000e+13 \u2212 1 = 1.000000e-11", false),
            ],
            arithmetic);
        var molarity = CalculatorNotes.Read(
            "mcalculator",
            """
            [{"data": {"concentration": 1, "concentrationUnit": "M", "volume": 2, "volumeUnit": "L", "molecularWeight": 58.44, "weightUnit": "g"},
              "operationType": "massFromVolumeAndConcentration", "result": 116.88},
             {"data": {"weight": null}, "operationType": "dynamic", "calculatedField": "other", "result": 1}]
            """);
        Assert.Equal(
            ["Mass = Concentration × Volume × MW = 1.000 M × 2.000 L × 58.440 g/mol = 116.880 g", "Result: 1.000"],
            molarity.Select(entry => entry.Text));
        Assert.Empty(CalculatorNotes.Read("calculator", "not json"));
        Assert.Empty(CalculatorNotes.Read("calculator", "{}"));
    }

    [Fact]
    public void SketchesNeedASizeAndStrokes()
    {
        var sketch = SketchDrawing.Read(
            """{"width": 300, "height": 200.5, "strokes": [{"points": [{"x": 1, "y": 2}], "color": "#ff0000", "width": 3}], "backgroundColor": "#fff"}""");

        Assert.Equal(new SketchPoint(1, 2), sketch!.Strokes[0].Points[0]);
        Assert.Null(SketchDrawing.Read("""{"width": 0, "height": 10, "strokes": []}"""));
        Assert.Null(SketchDrawing.Read("""{"width": 10, "height": 10}"""));
        Assert.Null(SketchDrawing.Read("oops"));
    }

    [Theory]
    [InlineData("<p>Add <strong>5 &lt; 6 &amp; <em>mix</em></strong></p><h3>Next</h3>")]
    [InlineData("<ul><li>One<ol><li>Inner</li><li>Second</li></ol></li><li>Two</li></ul><p>After</p>")]
    [InlineData("<ol><li>One</li></ol><p>Pause</p><ol start=\"2\"><li>Two</li></ol>")]
    [InlineData("<p>H<sub>2</sub>O, <u>10<sup>3</sup></u> <s>old</s> <a href=\"https://a.example/?b=1&amp;c=2\">link</a> %12.name%</p>")]
    public void EditedTextIsWrittenBackAsTheSameMarkup(string html)
    {
        var read = HtmlReader.Read(html);
        Assert.Equal(read, HtmlReader.Read(HtmlWriter.Write(read)));
    }

    [Fact]
    public void PlainTextBecomesParagraphs() =>
        Assert.Equal("<p>Spin &lt; 5 min</p><p>Cool</p>", HtmlWriter.Write(HtmlReader.Read("Spin < 5 min\n\nCool")));

    [Theory]
    [InlineData("Default", 3, 0)]
    [InlineData("", 5, 2)]
    [InlineData(" ", 0, 1)]
    public void RequiredCellsAreCountedPerSample(string value, int samples, int expected)
    {
        var column = new CachedMetadataColumn
        {
            ServerId = 1, MetadataTableServerId = 1, Name = "organism", Type = "characteristics", Mandatory = true, Value = value,
            Modifiers = [new MetadataColumnModifier("1-2, 5", "yeast"), new MetadataColumnModifier("2, 900000000-2000000000, x", "")],
        };
        var hidden = new CachedMetadataColumn
        {
            ServerId = 2, MetadataTableServerId = 1, Name = "x", Type = "characteristics", Mandatory = true, Hidden = true,
        };

        Assert.Equal(expected, MetadataSummary.EmptyRequiredCells([column, hidden], samples));
    }

    private static Moments Moments() => new(new FixedClock(Now), CultureInfo.InvariantCulture);
}
