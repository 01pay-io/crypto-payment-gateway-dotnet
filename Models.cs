using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace OnePay;

/// <summary>What to open a checkout for. The buyer picks the coin on the 01Pay page.</summary>
public sealed record CheckoutParams(string OrderId, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] decimal AmountUsd)
{
    /// <summary>A price in your shop's own currency, for example 1000 "CZK". It is turned into dollars once, when the checkout is opened.</summary>
    public CheckoutParams(string orderId, decimal priceAmount, string priceCurrency) : this(orderId, 0m) { PriceAmount = priceAmount; PriceCurrency = priceCurrency; }
    public decimal? PriceAmount { get; }
    public string? PriceCurrency { get; }
    public string? Description { get; init; }
    /// <summary>Offer only these coins, "network:ticker", for example "tron:trc20/usdt". Every coin that is on by default.</summary>
    public IReadOnlyList<string>? Coins { get; init; }
    public string? SuccessUrl { get; init; }
    public string? CancelUrl { get; init; }
    public string? CallbackUrl { get; init; }
}

/// <summary>An invoice in a coin chosen up front. Network and Coin are <see cref="OnePay.Coin.Chain"/> and <see cref="OnePay.Coin.Ticker"/>.</summary>
public sealed record InvoiceParams(string OrderId, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] decimal AmountUsd, string Network, string Coin)
{
    /// <summary>A price in your shop's own currency, for example 1000 "CZK". It is turned into dollars once, when the invoice is opened.</summary>
    public InvoiceParams(string orderId, decimal priceAmount, string priceCurrency, string network, string coin) : this(orderId, 0m, network, coin) { PriceAmount = priceAmount; PriceCurrency = priceCurrency; }
    public decimal? PriceAmount { get; }
    public string? PriceCurrency { get; }
    public string? Description { get; init; }
    public string? SuccessUrl { get; init; }
    public string? CallbackUrl { get; init; }
}

/// <summary>A currency a price may be in, and the dollars for one unit of it.</summary>
public sealed record Currency
{
    [JsonPropertyName("currency")] public string Code { get; init; } = "";
    public decimal Usd { get; init; }
}

public sealed record Coin
{
    /// <summary>Pass it as the network.</summary>
    public string Chain { get; init; } = "";
    /// <summary>The name to show, for example "BNB Chain".</summary>
    public string Network { get; init; } = "";
    /// <summary>Pass it as the coin.</summary>
    public string Ticker { get; init; } = "";
    [JsonPropertyName("coin")] public string Name { get; init; } = "";
    public int Decimals { get; init; }
    [JsonPropertyName("minUsd")] public decimal MinUsd { get; init; }
    public bool Native { get; init; }
    /// <summary>Set on networks where the buyer must add a code to the transfer.</summary>
    public string? Memo { get; init; }
}

public sealed record Checkout
{
    public string Id { get; init; } = "";
    public string OrderId { get; init; } = "";
    /// <summary>open, pending, confirming, partial, paid, overpaid, late, expired, underpaid_closed.</summary>
    public string Status { get; init; } = "";
    public decimal AmountUsd { get; init; }
    /// <summary>Set on an order opened in another currency: its price and the rate used, dollars for one unit.</summary>
    public decimal? PriceAmount { get; init; }
    public string? PriceCurrency { get; init; }
    public decimal? PriceRate { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string>? Coins { get; init; }
    public bool CanChangeCoin { get; init; }
    public Invoice? Invoice { get; init; }
    public string PayUrl { get; init; } = "";
    public DateTimeOffset? ExpiresAt { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public bool Test { get; init; }
    /// <summary>Paid in full. "late" and "partial" are not.</summary>
    [JsonIgnore] public bool IsPaid => Status is "paid" or "overpaid";
}

public sealed record Invoice
{
    public string Id { get; init; } = "";
    public string OrderId { get; init; } = "";
    public string? CheckoutId { get; init; }
    public string Status { get; init; } = "";
    public string? Description { get; init; }
    public decimal AmountUsd { get; init; }
    /// <summary>Set on an order opened in another currency: its price and the rate used, dollars for one unit.</summary>
    public decimal? PriceAmount { get; init; }
    public string? PriceCurrency { get; init; }
    public decimal? PriceRate { get; init; }
    public string Network { get; init; } = "";
    public string NetworkName { get; init; } = "";
    public string Coin { get; init; } = "";
    public string Ticker { get; init; } = "";
    /// <summary>What the buyer must send, in the coin. Show it exactly as it is.</summary>
    public string Amount { get; init; } = "";
    public string AmountUnits { get; init; } = "";
    public string Received { get; init; } = "";
    /// <summary>Seen on the network, not confirmed yet.</summary>
    public string? Seen { get; init; }
    public string Address { get; init; } = "";
    /// <summary>If set, the buyer must add it to the transfer.</summary>
    public string? Memo { get; init; }
    public string? MemoName { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
    public DateTimeOffset? PaidAt { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public string PayUrl { get; init; } = "";
    public bool Test { get; init; }
    /// <summary>In the invoice.paid webhook only.</summary>
    public string? CreditedUsd { get; init; }
    public string? FeeUsd { get; init; }
    public string? NetUsd { get; init; }
    /// <summary>Paid in full. "late" and "partial" are not.</summary>
    [JsonIgnore] public bool IsPaid => Status is "paid" or "overpaid";
}

public sealed record StaticWallet
{
    public string CustomerId { get; init; } = "";
    public DateTimeOffset? CreatedAt { get; init; }
    public IReadOnlyList<StaticAddress> Addresses { get; init; } = Array.Empty<StaticAddress>();
}

public sealed record StaticAddress
{
    public string Network { get; init; } = "";
    public string NetworkName { get; init; } = "";
    public string Address { get; init; } = "";
    public IReadOnlyList<string> Coins { get; init; } = Array.Empty<string>();
    public decimal MinAmountUsd { get; init; }
}

/// <summary>One deposit to a permanent address; also the data of the deposit.received webhook. Credit your customer once per <see cref="Id"/>.</summary>
public sealed record Deposit
{
    public string Id { get; init; } = "";
    public string CustomerId { get; init; } = "";
    public string Network { get; init; } = "";
    public string NetworkName { get; init; } = "";
    public string Coin { get; init; } = "";
    public string Address { get; init; } = "";
    public string Amount { get; init; } = "";
    public string AmountUsd { get; init; } = "";
    public string FeeUsd { get; init; } = "";
    public string NetUsd { get; init; } = "";
    public IReadOnlyList<string>? Txids { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
}

public sealed record Balances
{
    public IReadOnlyList<Balance> Items { get; init; } = Array.Empty<Balance>();
    public IReadOnlyList<WithdrawOption> Withdraw { get; init; } = Array.Empty<WithdrawOption>();
}

public sealed record Balance
{
    public string Currency { get; init; } = "";
    public string Amount { get; init; } = "";
}

public sealed record WithdrawOption
{
    public string Network { get; init; } = "";
    public string Coin { get; init; } = "";
    public decimal FeeUsd { get; init; }
    public decimal MinUsd { get; init; }
}

public sealed record PayoutAddress
{
    public string Id { get; init; } = "";
    public string Network { get; init; } = "";
    public string Address { get; init; } = "";
    public string? Label { get; init; }
    public DateTimeOffset? UsableAt { get; init; }
}

public sealed record Payout
{
    public string Id { get; init; } = "";
    /// <summary>review, queued, signing, sent, confirmed, failed or rejected.</summary>
    public string Status { get; init; } = "";
    public string? Network { get; init; }
    public string Coin { get; init; } = "";
    public string Amount { get; init; } = "";
    public string Fee { get; init; } = "";
    public string Address { get; init; } = "";
    public string? TxHash { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
}
