using AccountingERP.Shared.Help;

namespace AccountingERP.UnitTests.Shared;

public class HelpParserTests
{
    private const string Sample =
        "title: عنوان آزمایشی\ngroup: گروه آزمایشی\norder: 7\n---\n" +
        "متن اول\nادامهٔ همان بند.\n\n" +
        "## زیرعنوان\n" +
        "- مورد یک\n- مورد دو\n" +
        "1. قدم اول\n2. قدم دوم\n" +
        "> نکتهٔ یک\n> ادامهٔ نکته\n\n" +
        "بند پایانی";

    [Fact]
    public void ParseTopic_ReadsTheHeaderAndKeepsTheBody()
    {
        var topic = HelpParser.ParseTopic("sample", Sample);

        Assert.NotNull(topic);
        Assert.Equal("sample", topic!.Key);
        Assert.Equal("عنوان آزمایشی", topic.Title);
        Assert.Equal("گروه آزمایشی", topic.Group);
        Assert.Equal(7, topic.Order);
        Assert.StartsWith("متن اول", topic.Body);
    }

    [Fact]
    public void ParseTopic_ReturnsNull_WhenThereIsNoSeparatorLine()
    {
        Assert.Null(HelpParser.ParseTopic("broken", "title: x\ngroup: y\nمتن بدون جداکننده"));
    }

    [Fact]
    public void ParseTopic_UsesDefaults_WhenHeaderFieldsAreMissing()
    {
        var topic = HelpParser.ParseTopic("plain", "x: y\n---\nمتن");

        Assert.NotNull(topic);
        Assert.Equal("plain", topic!.Title);
        Assert.Equal("سایر", topic.Group);
        Assert.Equal(999, topic.Order);
    }

    [Fact]
    public void ParseTopic_AcceptsWindowsLineEndingsAndABom()
    {
        var topic = HelpParser.ParseTopic("windows", "\uFEFFtitle: ویندوز\r\ngroup: گروه\r\norder: 3\r\n---\r\nمتن");

        Assert.NotNull(topic);
        Assert.Equal("ویندوز", topic!.Title);
        Assert.Equal(3, topic.Order);
        Assert.Equal("متن", topic.Body);
    }

    [Fact]
    public void ParseBody_BuildsTheBlocksInOrder()
    {
        var body = HelpParser.ParseTopic("sample", Sample)!.Body;

        var blocks = HelpParser.ParseBody(body);

        Assert.Equal(
            new[]
            {
                HelpBlockKinds.Paragraph, HelpBlockKinds.Sub, HelpBlockKinds.Bullet, HelpBlockKinds.Bullet,
                HelpBlockKinds.Step, HelpBlockKinds.Step, HelpBlockKinds.Note, HelpBlockKinds.Paragraph
            },
            blocks.Select(block => block.Kind).ToArray());
    }

    [Fact]
    public void ParseBody_JoinsLinesOfOneParagraphAndOneNote()
    {
        var blocks = HelpParser.ParseBody(HelpParser.ParseTopic("sample", Sample)!.Body);

        Assert.Equal("متن اول ادامهٔ همان بند.", blocks[0].Text);
        Assert.Equal("نکتهٔ یک ادامهٔ نکته", blocks[6].Text);
        Assert.Equal("بند پایانی", blocks[7].Text);
    }

    [Fact]
    public void ParseBody_NumbersTheStepsWithPersianDigits()
    {
        var blocks = HelpParser.ParseBody("1. اول\n2. دوم\n10. دهم");

        Assert.Equal(new[] { "۱", "۲", "۱۰" }, blocks.Select(block => block.Number).ToArray());
        Assert.Equal("دهم", blocks[2].Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\n")]
    public void ParseBody_OfNothing_GivesNoBlocks(string body)
    {
        Assert.Empty(HelpParser.ParseBody(body));
    }

    [Fact]
    public void ParseBody_DoesNotTreatANumberInsideAParagraphAsAStep()
    {
        var blocks = HelpParser.ParseBody("در سال ۱۴۰۵ کار شروع شد.\n2024. نه گام است");

        Assert.Single(blocks);
        Assert.Equal(HelpBlockKinds.Paragraph, blocks[0].Kind);
    }
}
