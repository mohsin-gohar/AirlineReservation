using System.Net;
using System.Net.Sockets;
using System.Text;
using AirlineReservation.Data;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

/// <summary>
/// Verifies the real SMTP transport against a local in-process SMTP capture server (no external
/// credentials/network). Confirms sender, recipient, subject and reset-link content are emitted.
/// </summary>
public class Phase33SmtpSendTests
{
    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string DecodeBody(string raw)
    {
        var lines = raw.Replace("\r\n", "\n").Split('\n');
        var bodyStart = Array.IndexOf(lines, string.Empty);
        if (bodyStart < 0) bodyStart = Array.FindIndex(lines, l => l.StartsWith("MIME-Version", StringComparison.OrdinalIgnoreCase));
        if (bodyStart < 0) return raw;
        var content = string.Join("\n", lines.Skip(bodyStart + 1));
        // Strip leading header lines if we landed on MIME; then take base64 payload lines.
        if (raw.Contains("Content-Transfer-Encoding: base64", StringComparison.OrdinalIgnoreCase))
        {
            var payload = string.Join("", lines.Skip(bodyStart + 1).Where(l => !string.IsNullOrWhiteSpace(l)));
            // If base64 payload contains '=' padding inside, trim trailing non-base64.
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(payload)); } catch { /* fall through */ }
        }
        // Quoted-printable soft line breaks.
        return content.Replace("=\n", "").Replace("=\r\n", "");
    }

    [Fact]
    public async Task SendPasswordResetAsync_SendsEmailWithResetLinkAndRecipient()
    {
        var port = FreePort();
        var captured = new StringBuilder();
        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            var reader = new StreamReader(stream);
            var writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\r\n" };
            await writer.WriteLineAsync("220 localhost test SMTP");
            var inData = false;
            string? line;
            while ((line = await reader.ReadLineAsync()) is not null)
            {
                if (inData)
                {
                    if (line == ".") { inData = false; await writer.WriteLineAsync("250 OK"); }
                    else captured.AppendLine(line);
                }
                else if (line.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase) || line.StartsWith("HELO", StringComparison.OrdinalIgnoreCase))
                    await writer.WriteLineAsync("250 localhost");
                else if (line.StartsWith("MAIL FROM", StringComparison.OrdinalIgnoreCase)) await writer.WriteLineAsync("250 OK");
                else if (line.StartsWith("RCPT TO", StringComparison.OrdinalIgnoreCase)) await writer.WriteLineAsync("250 OK");
                else if (line.Equals("DATA", StringComparison.OrdinalIgnoreCase)) { inData = true; await writer.WriteLineAsync("354 End data"); }
                else if (line.Equals("QUIT", StringComparison.OrdinalIgnoreCase)) { await writer.WriteLineAsync("221 Bye"); break; }
                else await writer.WriteLineAsync("250 OK");
            }
        });

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [SmtpSettings.HostKey] = "127.0.0.1",
            [SmtpSettings.PortKey] = port.ToString(),
            [SmtpSettings.UserKey] = "",
            [SmtpSettings.PasswordKey] = "",
            [SmtpSettings.SenderKey] = "no-reply@example.com",
            [SmtpSettings.EnableSslKey] = "false",
            ["App:PublicBaseUrl"] = "http://localhost:5000"
        }).Build();

        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;
        await using var db = new ApplicationDbContext(dbOptions);
        var delivery = new SmtpNotificationDelivery(db, config, NullLogger<SmtpNotificationDelivery>.Instance);

        var result = await delivery.SendPasswordResetAsync("recipient@example.com", "pwd-reset:1:abc123");

        // Drain server task (client already disposed; server breaks on QUIT).
        var completed = await Task.WhenAny(serverTask, Task.Delay(TimeSpan.FromSeconds(15)));
        if (completed != serverTask) throw new TimeoutException("Local SMTP server did not receive QUIT.");
        await serverTask;

        Assert.True(result.Success, result.Error);
        var raw = captured.ToString();
        Assert.Contains("no-reply@example.com", raw);
        Assert.Contains("recipient@example.com", raw);
        Assert.Contains("SkyPulse password reset", raw);
        // Decode the transfer-encoded body (SmtpClient uses base64/QP) to check reset link content.
        var body = DecodeBody(raw);
        Assert.Contains("Account/ResetPassword", body);
        Assert.Contains("token", body);
        Assert.Contains("pwd-reset", body);
    }
}
