using Microsoft.Extensions.Configuration;
using MimeKit;
using Serilog;
using System.Text.RegularExpressions;

namespace Application.Emails;

/// <summary>
/// Writes emails to a folder instead of sending them.
/// </summary>
/// <remarks>
/// Selected by <c>EmailConnection:Mode = Local</c>. Nothing leaves the machine, no SMTP server is
/// needed, and - the point of it - the verification and reset links are pulled out and logged so
/// they can be clicked straight from the console. Chasing a token through a mail catcher's UI is
/// the slowest part of testing these flows.
/// <para>
/// Each message is written twice: a <c>.html</c> that opens in a browser exactly as the recipient
/// would see it, and a <c>.eml</c> carrying the full MIME structure for checking headers and the
/// plain-text alternative. Swap <c>Mode</c> to <c>Smtp</c> and
/// <see cref="SmtpEmailDispatcher"/> takes over with no other change.
/// </para>
/// </remarks>
public class FileEmailDispatcher : IEmailDispatcher
{
    /// <summary>Pulls the action link out of the plain-text part so it can be logged.</summary>
    private static readonly Regex LinkPattern = new(@"https?://\S+", RegexOptions.Compiled);

    private readonly IConfiguration _configuration;

    public FileEmailDispatcher(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private string OutputDirectory =>
        _configuration["EmailConnection:LocalDirectory"] is { Length: > 0 } configured
            ? configured
            : Path.Combine(AppContext.BaseDirectory, "SentEmails");

    public async Task SendAsync(MimeMessage message, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(OutputDirectory);

        var recipient = message.To.Mailboxes.FirstOrDefault()?.Address ?? "unknown";
        var stem = $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}_{Sanitise(recipient)}_{Sanitise(message.Subject)}";

        var emlPath = Path.Combine(OutputDirectory, stem + ".eml");
        await using (var stream = File.Create(emlPath))
        {
            await message.WriteToAsync(stream, cancellationToken);
        }

        var html = message.BodyParts
            .OfType<TextPart>()
            .FirstOrDefault(p => p.ContentType.MediaSubtype.Equals("html", StringComparison.OrdinalIgnoreCase))?.Text;

        if (html is not null)
        {
            await File.WriteAllTextAsync(Path.Combine(OutputDirectory, stem + ".html"), html, cancellationToken);
        }

        var text = message.BodyParts
            .OfType<TextPart>()
            .FirstOrDefault(p => p.ContentType.MediaSubtype.Equals("plain", StringComparison.OrdinalIgnoreCase))?.Text;

        // The whole reason to prefer this over a mail catcher: the link lands in the console.
        var link = text is null ? null : LinkPattern.Match(text).Value;

        if (!string.IsNullOrEmpty(link))
        {
            Log.Information("[LocalEmail] \"{Subject}\" for {To} -> {Path}\n    LINK: {Link}",
                message.Subject, recipient, emlPath, link);
        }
        else
        {
            Log.Information("[LocalEmail] \"{Subject}\" for {To} -> {Path}",
                message.Subject, recipient, emlPath);
        }
    }

    private static string Sanitise(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "message";
        }

        var cleaned = new string(value.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());

        return cleaned.Length <= 60 ? cleaned : cleaned[..60];
    }
}
