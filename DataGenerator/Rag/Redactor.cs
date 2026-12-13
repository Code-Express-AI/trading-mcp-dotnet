using System.Text.RegularExpressions;

namespace TradingDataGenerator.Rag;

// Removes personal details with a fixed shape from KYC notes: email addresses, dates, phone numbers and passport
// numbers. Free text, such as a source of funds, can't be found reliably by a pattern, so it stays.
// The server redacts on the way out, and the data generator redacts before embedding, so a vector never carries
// a passport number either.
// The same code is repeated in McpServer/Rag/Redactor.cs. When_Rag_Code_Is_Repeated fails if the two differ.
internal static partial class Redactor
{
    public static string Redact(string text)
    {
        // Emails first, because they can contain digits that look like the other patterns.
        text = Email().Replace(text, "[email]");
        text = Date().Replace(text, "[date]");
        text = Phone().Replace(text, "[phone]");
        return Passport().Replace(text, "[passport]");
    }

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex Email();

    // 06/14/1985, 6/14/85 or 1985-06-14. A year on its own ("expires 2031") isn't a date of birth, so it stays.
    [GeneratedRegex(@"\b(\d{1,2}/\d{1,2}/\d{2,4}|\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex Date();

    // US numbers with separators: +1 202-555-0143, (202) 555-0143, 202.555.0143.
    [GeneratedRegex(@"(\+1[\s.-]?)?(\(\d{3}\)|\b\d{3})[\s.-]\d{3}[\s.-]\d{4}\b")]
    private static partial Regex Phone();

    // One or two letters and 6 to 8 digits (P1234567), or 9 digits.
    [GeneratedRegex(@"\b([A-Z]{1,2}\d{6,8}|\d{9})\b")]
    private static partial Regex Passport();
}
