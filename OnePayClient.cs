using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OnePay;

/// <summary>An error of the API (<see cref="Status"/> &gt; 0) or of a local check (0).</summary>
public sealed class OnePayException : Exception
{
    public int Status { get; }
    /// <summary>Short machine-readable code, for example <c>too_small</c>.</summary>
    public string? Code { get; }
    public OnePayException(string message, int status = 0, string? code = null, Exception? inner = null) : base(message, inner)
    {
        Status = status;
        Code = code;
    }
}

/// <summary>
/// 01Pay API client for .NET 8+. No packages needed. Create one and share it: it is thread-safe.
/// Safe by default: HTTPS only (except localhost), no redirects, 20 s timeout, responses capped at 1 MB,
/// ids checked before they go into a URL.
/// </summary>
public sealed class OnePayClient : IDisposable
{
    public const string Version = "1.7.0";
    public const string DefaultUrl = "https://app.01pay.io";
    private const int MaxBytes = 1 << 20;

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private static readonly Regex KeyRe = new(@"\A(?:01p|cg)_(live|test)_[A-Za-z0-9_-]{40}\z", RegexOptions.CultureInvariant);
    private static readonly Regex IdRe = new(@"\A(?:(?:inv|chk|po|pay|wl)_[A-Za-z0-9]{6,40}|c[a-z0-9]{20,30})\z", RegexOptions.CultureInvariant);
    private static readonly Regex IdemRe = new(@"\A[A-Za-z0-9_-]{8,64}\z", RegexOptions.CultureInvariant);
    private static readonly Regex UsdRe = new(@"\A[0-9]+(\.[0-9]{1,2})?\z", RegexOptions.CultureInvariant);

    private readonly HttpClient _http;

    /// <param name="apiKey">01p_live_… or 01p_test_…</param>
    /// <param name="baseUrl">The 01Pay address.</param>
    /// <param name="timeout">For a whole request, 20 seconds by default.</param>
    public OnePayClient(string apiKey, string baseUrl = DefaultUrl, TimeSpan? timeout = null)
    {
        if (apiKey is null || !KeyRe.IsMatch(apiKey)) throw new OnePayException("Malformed API key: expected 01p_live_… or 01p_test_….");
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var u) || u.Host.Length == 0) throw new OnePayException("baseUrl is not a URL.");
        var local = u.Host is "localhost" or "127.0.0.1" or "[::1]";
        if (u.Scheme != "https" && !(local && u.Scheme == "http")) throw new OnePayException("baseUrl must be https://");
        if (u.UserInfo.Length > 0 || u.Query.Length > 0 || u.Fragment.Length > 0 || u.AbsolutePath != "/") throw new OnePayException("baseUrl must be a plain origin.");
        _http = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            BaseAddress = u,
            Timeout = timeout ?? TimeSpan.FromSeconds(20),
            MaxResponseContentBufferSize = MaxBytes,
        };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("01pay-dotnet/" + Version);
    }

    public void Dispose() => _http.Dispose();

    // ── coins ──

    public async Task<IReadOnlyList<Coin>> CoinsAsync(CancellationToken ct = default) =>
        (await Call<Items<Coin>>(HttpMethod.Get, "/v1/coins", ct: ct).ConfigureAwait(false)).List;

    /// <summary>The currencies a price may be in now.</summary>
    public async Task<IReadOnlyList<Currency>> CurrenciesAsync(CancellationToken ct = default) =>
        (await Call<Items<Currency>>(HttpMethod.Get, "/v1/currencies", ct: ct).ConfigureAwait(false)).List;

    // ── hosted checkout: send the buyer to PayUrl ──

    /// <summary>Open a checkout. The same OrderId returns the same checkout.</summary>
    public Task<Checkout> CreateCheckoutAsync(CheckoutParams p, CancellationToken ct = default) => Call<Checkout>(HttpMethod.Post, "/v1/checkouts", p, ct: ct);

    public Task<Checkout> GetCheckoutAsync(string id, CancellationToken ct = default) => Call<Checkout>(HttpMethod.Get, "/v1/checkouts/" + Id(id), ct: ct);

    /// <summary>H2H: open the invoice for the coin the buyer picked on your own page.</summary>
    public Task<Invoice> PickCoinAsync(string checkoutId, string network, string coin, CancellationToken ct = default) =>
        Call<Invoice>(HttpMethod.Post, "/v1/checkouts/" + Id(checkoutId) + "/coin", new { network, coin }, ct: ct);

    // ── invoices (H2H with the coin chosen up front) ──

    public Task<Invoice> CreateInvoiceAsync(InvoiceParams p, CancellationToken ct = default) => Call<Invoice>(HttpMethod.Post, "/v1/invoices", p, ct: ct);

    public Task<Invoice> GetInvoiceAsync(string id, CancellationToken ct = default) => Call<Invoice>(HttpMethod.Get, "/v1/invoices/" + Id(id), ct: ct);

    public async Task<IReadOnlyList<Invoice>> ListInvoicesAsync(string? orderId = null, string? status = null, int? limit = null, CancellationToken ct = default) =>
        (await Call<Items<Invoice>>(HttpMethod.Get, "/v1/invoices" + Query(("order_id", orderId), ("status", status), ("limit", limit?.ToString())), ct: ct).ConfigureAwait(false)).List;

    // ── permanent deposit addresses: one per customer, every deposit credited ──

    /// <summary>The customer's address on a network (tron, or evm for all EVM networks); always the same for the same customer.</summary>
    public Task<StaticWallet> StaticWalletAsync(string customerId, string network, CancellationToken ct = default) =>
        Call<StaticWallet>(HttpMethod.Post, "/v1/static-wallets", new { customer_id = customerId, network }, ct: ct);

    public Task<StaticWallet> GetStaticWalletAsync(string customerId, CancellationToken ct = default) =>
        string.IsNullOrEmpty(customerId) ? throw new OnePayException("customerId is empty.") : Call<StaticWallet>(HttpMethod.Get, "/v1/static-wallets" + Query(("customer_id", customerId)), ct: ct);

    public async Task<IReadOnlyList<Deposit>> StaticDepositsAsync(string? customerId = null, int? limit = null, DateTimeOffset? before = null, CancellationToken ct = default) =>
        (await Call<Items<Deposit>>(HttpMethod.Get, "/v1/static-wallets/deposits" + Query(("customer_id", customerId), ("limit", limit?.ToString()), ("before", before?.UtcDateTime.ToString("O"))), ct: ct).ConfigureAwait(false)).List;

    // ── balance and withdrawals ──

    public Task<Balances> BalancesAsync(CancellationToken ct = default) => Call<Balances>(HttpMethod.Get, "/v1/balances", ct: ct);

    public async Task<IReadOnlyList<PayoutAddress>> AddressesAsync(CancellationToken ct = default) =>
        (await Call<Items<PayoutAddress>>(HttpMethod.Get, "/v1/addresses", ct: ct).ConfigureAwait(false)).List;

    /// <summary>Withdraw to one of your whitelisted addresses. Reuse the same idempotencyKey when you retry.</summary>
    public Task<Payout> CreatePayoutAsync(string addressId, string amountUsd, string idempotencyKey, string? coin = null, CancellationToken ct = default)
    {
        if (idempotencyKey is null || !IdemRe.IsMatch(idempotencyKey)) throw new OnePayException("idempotencyKey: 8–64 letters, digits, - or _.");
        if (amountUsd is null || !UsdRe.IsMatch(amountUsd)) throw new OnePayException("amountUsd: a string like \"125.50\".");
        return Call<Payout>(HttpMethod.Post, "/v1/payouts", new { address_id = addressId, amount_usd = amountUsd, coin }, idempotencyKey, ct);
    }

    public Task<Payout> GetPayoutAsync(string id, CancellationToken ct = default) => Call<Payout>(HttpMethod.Get, "/v1/payouts/" + Id(id), ct: ct);

    // ── inside ──

    private static string Id(string id) => id is not null && IdRe.IsMatch(id) ? id : throw new OnePayException("Malformed id.");

    private static string Query(params (string Name, string? Value)[] q)
    {
        var s = new StringBuilder();
        foreach (var (name, value) in q)
            if (value is not null) s.Append(s.Length == 0 ? '?' : '&').Append(name).Append('=').Append(Uri.EscapeDataString(value));
        return s.ToString();
    }

    private async Task<T> Call<T>(HttpMethod method, string path, object? body = null, string? idempotencyKey = null, CancellationToken ct = default) where T : class
    {
        using var req = new HttpRequestMessage(method, path);
        if (body is not null) req.Content = new StringContent(JsonSerializer.Serialize(body, body.GetType(), Json), Encoding.UTF8, "application/json");
        if (idempotencyKey is not null) req.Headers.Add("Idempotency-Key", idempotencyKey);
        int status;
        byte[] raw;
        try
        {
            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            status = (int)res.StatusCode;
            raw = await res.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e) { throw new OnePayException("Network error: " + e.Message, 0, null, e); }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested) { throw new OnePayException("Network error: the request timed out.", 0, null, e); }
        if (status >= 400)
        {
            ApiError? err = null;
            try { err = JsonSerializer.Deserialize<ApiError>(raw, Json); } catch (JsonException) { /* not JSON: the status is enough */ }
            throw new OnePayException(err?.Message ?? "HTTP " + status, status, err?.Error);
        }
        if (status >= 300) throw new OnePayException("Redirects are not followed.", status);
        try { return JsonSerializer.Deserialize<T>(raw, Json) ?? throw new OnePayException("Response is not JSON.", status); }
        catch (JsonException e) { throw new OnePayException("Response is not JSON.", status, null, e); }
    }

    private sealed class ApiError { public string? Error { get; init; } public string? Message { get; init; } }
    private sealed class Items<T> { [JsonPropertyName("items")] public List<T> List { get; init; } = new(); }
}
