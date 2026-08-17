using MimeKit;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace StrategicBaboon.IntegrationTests;

/// <summary>
/// A minimal in-process SMTP server that accepts one message and hands it back parsed.
/// </summary>
/// <remarks>
/// Hand-rolled rather than a package: it needs to speak just enough of RFC 5321 for MailKit to
/// complete a session, and that is about sixty lines. A real socket is the point - it exercises
/// MailKit's connect, send and disconnect, and proves the composed message survives being
/// serialised, transfer-encoded, put on the wire and parsed back.
/// </remarks>
public sealed class FakeSmtpServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly TaskCompletionSource<MimeMessage> _received =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Task? _loop;

    public FakeSmtpServer()
    {
        // Port 0 asks the OS for a free one, so parallel runs cannot collide.
        _listener = new TcpListener(IPAddress.Loopback, 0);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Envelope recipients as given in RCPT TO, separate from the message headers.</summary>
    public List<string> EnvelopeRecipients { get; } = new();

    public string? EnvelopeSender { get; private set; }

    public void Start()
    {
        _listener.Start();
        _loop = Task.Run(AcceptOneAsync);
    }

    /// <summary>Waits for a message to arrive, or gives up so a broken test fails rather than hangs.</summary>
    public async Task<MimeMessage> WaitForMessageAsync(TimeSpan timeout)
    {
        var completed = await Task.WhenAny(_received.Task, Task.Delay(timeout));

        if (completed != _received.Task)
        {
            throw new TimeoutException($"No message reached the SMTP server within {timeout.TotalSeconds:N0}s.");
        }

        return await _received.Task;
    }

    private async Task AcceptOneAsync()
    {
        try
        {
            using var client = await _listener.AcceptTcpClientAsync(_cts.Token);
            await using var stream = client.GetStream();

            using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true)
            {
                AutoFlush = true,
                NewLine = "\r\n",
            };

            await writer.WriteLineAsync("220 localhost FakeSmtp ready");

            string? line;
            while ((line = await reader.ReadLineAsync(_cts.Token)) is not null)
            {
                if (line.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("HELO", StringComparison.OrdinalIgnoreCase))
                {
                    // Multi-line greeting: every line but the last uses the hyphen form. No
                    // STARTTLS is advertised, so MailKit stays in plaintext.
                    await writer.WriteLineAsync("250-localhost");
                    await writer.WriteLineAsync("250-8BITMIME");
                    await writer.WriteLineAsync("250 HELP");
                }
                else if (line.StartsWith("MAIL FROM:", StringComparison.OrdinalIgnoreCase))
                {
                    EnvelopeSender = Address(line);
                    await writer.WriteLineAsync("250 2.1.0 Ok");
                }
                else if (line.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase))
                {
                    EnvelopeRecipients.Add(Address(line));
                    await writer.WriteLineAsync("250 2.1.5 Ok");
                }
                else if (line.Equals("DATA", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");

                    var body = await ReadDataAsync(reader);

                    await writer.WriteLineAsync("250 2.0.0 Ok: queued");

                    using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(body));
                    _received.TrySetResult(MimeMessage.Load(buffer));
                }
                else if (line.Equals("QUIT", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("221 2.0.0 Bye");
                    break;
                }
                else
                {
                    // NOOP, RSET and anything else MailKit tries: accept it and move on.
                    await writer.WriteLineAsync("250 2.0.0 Ok");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Torn down before a client connected.
        }
        catch (Exception ex)
        {
            _received.TrySetException(ex);
        }
    }

    private async Task<string> ReadDataAsync(StreamReader reader)
    {
        var body = new StringBuilder();

        string? line;
        while ((line = await reader.ReadLineAsync(_cts.Token)) is not null)
        {
            if (line == ".")
            {
                break;
            }

            // Undo dot-stuffing: a body line starting with '.' is sent doubled so it cannot be
            // mistaken for the terminator.
            body.AppendLine(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line);
        }

        return body.ToString();
    }

    private static string Address(string command)
    {
        var open = command.IndexOf('<');
        var close = command.IndexOf('>');

        return open >= 0 && close > open
            ? command[(open + 1)..close]
            : command[(command.IndexOf(':') + 1)..].Trim();
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();

        _listener.Stop();

        if (_loop is not null)
        {
            try
            {
                await _loop;
            }
            catch
            {
                // Shutdown races are not test failures.
            }
        }

        _cts.Dispose();
    }
}
