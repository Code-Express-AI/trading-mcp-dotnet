using TradingDataGenerator.Rag;

namespace XTests.DataGenerator;

public class When_Analyst_Reports_Are_Loaded
{
    private static readonly DateTime EndDate = new(2026, 12, 12);

    private static int OneTokenAWord(string text) => text.Split((char[])[' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Length;

    private const string Report = """
        ---
        title: Energy demand this winter
        author: Hamish Grant, Energy Research
        daysBeforeEnd: 15
        status: Published
        sector: Energy
        ---

        # Energy demand this winter

        ## Summary

        Gas storage is fuller than usual.

        ## Our view

        Neutral on the sector.
        """;

    [Fact]
    public void it_should_read_the_front_matter_and_date_the_report_before_the_end_of_the_data()
    {
        var report = AnalystReportLoader.Parse("energy-winter-demand.md", Report, EndDate, OneTokenAWord);

        Assert.Equal(
            ("energy-winter-demand.md", "Energy demand this winter", "Hamish Grant, Energy Research", new DateTime(2026, 11, 27), "Published", "Energy"),
            (report.FileName, report.Title, report.Author, report.ReportDate, report.Status, report.Sector));
    }

    [Fact]
    public void it_should_chunk_the_markdown_after_the_front_matter()
    {
        var report = AnalystReportLoader.Parse("energy-winter-demand.md", Report, EndDate, OneTokenAWord);

        Assert.Equal(
        [
            "Energy demand this winter > Summary\n\nGas storage is fuller than usual.",
            "Energy demand this winter > Our view\n\nNeutral on the sector."
        ], report.Chunks.Select(chunk => chunk.Text));
    }

    [Theory]
    [InlineData("status: Published", "status: Final", "energy.md: status must be Draft or Published, not 'Final'.")]
    [InlineData("sector: Energy\n", "", "energy.md: the front matter has no 'sector'.")]
    [InlineData("daysBeforeEnd: 15", "daysBeforeEnd: soon", "energy.md: daysBeforeEnd must be a whole number of days, 0 or more.")]
    [InlineData("---\ntitle", "title", "energy.md: the file must start with front matter between two '---' lines.")]
    public void it_should_name_the_file_and_the_problem_when_the_front_matter_is_wrong(string find, string replace, string message)
    {
        var exception = Assert.Throws<InvalidDataException>(
            () => AnalystReportLoader.Parse("energy.md", Report.Replace(find, replace), EndDate, OneTokenAWord));

        Assert.Equal(message, exception.Message);
    }

    // The real files, as copied to the output folder: every one parses, and there are drafts as well as published ones.
    [Fact]
    public void it_should_parse_every_report_in_the_data_folder()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Data", "AnalystReports"), "*.md");

        var reports = files.Select(file => AnalystReportLoader.Parse(Path.GetFileName(file), File.ReadAllText(file), EndDate, OneTokenAWord)).ToList();

        Assert.Equal(10, reports.Count);
        Assert.Contains(reports, report => report.Status == "Draft");
        Assert.All(reports, report => Assert.NotEmpty(report.Chunks));
    }
}
