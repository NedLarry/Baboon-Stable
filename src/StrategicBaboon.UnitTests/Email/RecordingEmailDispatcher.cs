using Application.Emails;
using MimeKit;

namespace StrategicBaboon.UnitTests.Email;

/// <summary>
/// Captures messages instead of sending them, so composition can be asserted without a mail
/// server. Hand-written rather than a mocking framework: there is one method, and the tests
/// want to inspect the captured <see cref="MimeMessage"/> rather than verify call counts.
/// </summary>
public class RecordingEmailDispatcher : IEmailDispatcher
{
    public List<MimeMessage> Sent { get; } = new();

    public MimeMessage Last => Sent.Count > 0
        ? Sent[^1]
        : throw new InvalidOperationException("Nothing was sent.");

    /// <summary>Set to have the transport fail, standing in for an SMTP outage.</summary>
    public Exception? ThrowOnSend { get; set; }

    public Task SendAsync(MimeMessage message, CancellationToken cancellationToken = default)
    {
        if (ThrowOnSend is not null)
        {
            throw ThrowOnSend;
        }

        Sent.Add(message);

        return Task.CompletedTask;
    }

    /// <summary>The rendered HTML part of the last message.</summary>
    public string LastHtml => PartText(Last, "html");

    /// <summary>The plain-text alternative of the last message.</summary>
    public string LastText => PartText(Last, "plain");

    private static string PartText(MimeMessage message, string subtype)
    {
        var part = message.BodyParts
            .OfType<TextPart>()
            .FirstOrDefault(p => p.ContentType.MediaSubtype.Equals(subtype, StringComparison.OrdinalIgnoreCase));

        return part?.Text ?? string.Empty;
    }
}
