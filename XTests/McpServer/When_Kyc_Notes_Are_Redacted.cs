using TradingMcp.Rag;

namespace XTests.McpServer;

public class When_Kyc_Notes_Are_Redacted
{
    [Fact]
    public void it_should_redact_every_personal_detail_in_the_first_note()
    {
        var redacted = Redactor.Redact(
            "Annual KYC review. Passport P1234567 checked, expires 2031. DOB 06/14/1985. Contact +1 202-555-0143, " +
            "giovanny.thompson@example.com. Source of funds: salary and an inheritance. No concerns.");

        Assert.Equal(
            "Annual KYC review. Passport [passport] checked, expires 2031. DOB [date]. Contact [phone], " +
            "[email]. Source of funds: salary and an inheritance. No concerns.",
            redacted);
    }

    [Theory]
    [InlineData("DOB 6/14/85.", "DOB [date].")]
    [InlineData("Born 1985-06-14.", "Born [date].")]
    [InlineData("Call (202) 555-0143.", "Call [phone].")]
    [InlineData("Call 202.555.0143.", "Call [phone].")]
    [InlineData("Call 202-555-0143.", "Call [phone].")]
    [InlineData("Passport 123456789.", "Passport [passport].")]
    [InlineData("Passport AB123456.", "Passport [passport].")]
    [InlineData("Email ann.lee+kyc@mail.example.com now.", "Email [email] now.")]
    public void it_should_redact_each_kind_of_detail(string text, string expected)
    {
        Assert.Equal(expected, Redactor.Redact(text));
    }

    [Theory]
    [InlineData("Passport expires 2031.")]
    [InlineData("Holds 1,200 shares of BRIP.")]
    [InlineData("Source of funds: an inheritance from her late father's vineyard.")]
    public void it_should_leave_text_without_personal_details_alone(string text)
    {
        Assert.Equal(text, Redactor.Redact(text));
    }
}
