using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OnePay;

/// <summary>A webhook whose signature has been checked.</summary>
public sealed record WebhookEvent
{
    /// <summary>Store it and ignore an id you have already handled.</summary>
    public string Id { get; init; } = "";
    public string Type { get; init; } = "";
    public long Created { get; init; }
    public JsonElement Data { get; init; }

    /// <summary>The invoice of an invoice.* event.</summary>
    public Invoice Invoice() => Read<Invoice>("invoice.");
    /// <summary>The deposit of a deposit.received event.</summary>
    public Deposit Deposit() => Read<Deposit>("deposit.");

    private T Read<T>(string prefix) =>
        (Type ?? "").StartsWith(prefix, StringComparison.Ordinal) && Data.ValueKind == JsonValueKind.Object
            ? Data.Deserialize<T>(OnePayClient.Json)!
            : throw new OnePayException("Webhook: " + Type + " carries no such data.");
}

public static class Webhook
{
    /// <summary>
    /// Check a webhook and return its event, or throw <see cref="OnePayException"/>: answer 401 then.
    /// Pass the raw body, before any JSON parsing.
    /// </summary>
    /// <param name="rawBody">The request body, byte for byte.</param>
    /// <param name="header">Gives a header by name: <c>n => Request.Headers[n]</c>.</param>
    /// <param name="secret">The webhook secret from the dashboard.</param>
    /// <param name="toleranceSeconds">How old a webhook may be.</param>
    public static WebhookEvent Verify(ReadOnlySpan<byte> rawBody, Func<string, string?> header, string secret, int toleranceSeconds = 300)
    {
        if (string.IsNullOrEmpty(secret)) throw new OnePayException("Webhook: the secret is empty.");
        var ts = header("X-01Pay-Timestamp") ?? "";
        var sig = header("X-01Pay-Signature") ?? "";
        if (ts.Length is < 9 or > 12 || !long.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out var at) || !sig.StartsWith("v1=", StringComparison.Ordinal))
            throw new OnePayException("Webhook: missing signature headers.");
        if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - at) > toleranceSeconds) throw new OnePayException("Webhook: timestamp outside the allowed window.");

        var head = Encoding.UTF8.GetBytes(ts + ".");
        var signed = new byte[head.Length + rawBody.Length];
        head.CopyTo(signed, 0);
        rawBody.CopyTo(signed.AsSpan(head.Length));
        var want = "v1=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed)).ToLowerInvariant();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(want), Encoding.UTF8.GetBytes(sig))) throw new OnePayException("Webhook: bad signature.");

        WebhookEvent? ev = null;
        try { ev = JsonSerializer.Deserialize<WebhookEvent>(rawBody, OnePayClient.Json); } catch (JsonException) { /* refused below */ }
        if (ev is null || string.IsNullOrEmpty(ev.Id) || ev.Id != header("X-01Pay-Event-Id")) throw new OnePayException("Webhook: event id mismatch.");
        return ev;
    }

    /// <summary>The same for a body read as a UTF-8 string.</summary>
    public static WebhookEvent Verify(string rawBody, Func<string, string?> header, string secret, int toleranceSeconds = 300) =>
        Verify(Encoding.UTF8.GetBytes(rawBody), header, secret, toleranceSeconds);
}
