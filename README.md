[![Crypto payment gateway SDK for C# and .NET by 01Pay](.github/banner.png)](https://01pay.io)

# Crypto payment gateway SDK for C# and .NET

Accept USDT, USDC, Bitcoin, Ethereum, Solana and other coins from .NET. The SDK opens a payment page or an invoice in a chosen coin and checks signed webhooks. .NET 8, 9 and 10, async calls, no NuGet dependencies.

[Download](https://github.com/01pay-io/crypto-payment-gateway-dotnet/releases/latest) · [API reference](https://app.01pay.io/docs) · [Create an account](https://app.01pay.io/?lang=en#register) · [01pay.io](https://01pay.io)

## Install

```bash
git clone https://github.com/01pay-io/crypto-payment-gateway-dotnet.git onepay
dotnet add reference onepay/OnePay.csproj
```

Keep the `onepay` folder next to your project, not inside it. The package is not on NuGet yet.

## Take a payment

```csharp
using OnePay;

// One client for the whole app
var pay = new OnePayClient(Environment.GetEnvironmentVariable("ONEPAY_API_KEY")!);

var checkout = await pay.CreateCheckoutAsync(new CheckoutParams("A-1001", 49.90m)
{
    Description = "Pro plan, 1 month",
    SuccessUrl = "https://shop.example/thanks",
});
// send the buyer to checkout.PayUrl
```

## Prices in another currency

If your prices are not in dollars, send them as they are. 01Pay converts the price at the current rate when the order is opened, and the buyer sees your price and the exact amount in the coin.

```csharp
var checkout = await pay.CreateCheckoutAsync(new CheckoutParams("A-1002", 1000m, "CZK"));
```

When the order is paid, compare `PriceAmount` and `PriceCurrency` of the payment with your order. `CurrenciesAsync()` lists the currencies available now.

## Handle the webhook (ASP.NET Core)

```csharp
app.MapPost("/hooks/01pay", async (HttpRequest req) =>
{
    using var body = new MemoryStream();
    await req.Body.CopyToAsync(body);
    WebhookEvent ev;
    try { ev = Webhook.Verify(body.ToArray(), n => req.Headers[n], webhookSecret); }
    catch (OnePayException) { return Results.Unauthorized(); }

    if (ev.Type == "invoice.paid")
    {
        // Ask the API again, then compare the amount with your order
        var inv = await pay.GetInvoiceAsync(ev.Invoice().Id);
        if (inv.IsPaid && inv.AmountUsd >= OrderTotal(inv.OrderId)) MarkPaid(inv.OrderId); // must do nothing the second time
    }
    return Results.Ok();
});
```

## Show the address on your own page

```csharp
var coins = await pay.CoinsAsync();
var invoice = await pay.PickCoinAsync(checkout.Id, "tron", "trc20/usdt");
// invoice.Address, invoice.Amount, invoice.Memo
```

## A permanent address for every customer

```csharp
var wallet = await pay.StaticWalletAsync("user-42", "evm"); // or "tron"
// every transfer to wallet.Addresses[0].Address arrives as a deposit.received webhook
```

## Games and Unity

Keep the API key on your game server. Never put it into the game itself: players can take it out. Let the server create the checkout and give the game only `PayUrl` to open in the browser.

## Test without money

Create a test key (`01p_test_…`) in the [dashboard](https://app.01pay.io), under **API keys**. It comes with its own webhook secret. Create a payment as usual, then finish it with one request, or with a button on the payment page:

```bash
curl -s https://app.01pay.io/v1/test/payments/chk_… \
  -H "Authorization: Bearer $ONEPAY_TEST_KEY" -H "Content-Type: application/json" \
  -d '{"result":"paid"}'
```

You get the same signed webhook as for a real payment. Before you launch, replace both the key and the secret with live ones.

## All methods

| Task | Call | API |
|---|---|---|
| Open a hosted payment page | `CreateCheckoutAsync()` | `POST /v1/checkouts` |
| Read a checkout | `GetCheckoutAsync()` | `GET /v1/checkouts/:id` |
| Pick a coin on your own page | `PickCoinAsync()` | `POST /v1/checkouts/:id/coin` |
| Coins, networks and minimums | `CoinsAsync()` | `GET /v1/coins` |
| Currencies a price may be in | `CurrenciesAsync()` | `GET /v1/currencies` |
| Invoice in a chosen coin (H2H) | `CreateInvoiceAsync()` | `POST /v1/invoices` |
| Read an invoice | `GetInvoiceAsync()` | `GET /v1/invoices/:id` |
| Find invoices | `ListInvoicesAsync()` | `GET /v1/invoices` |
| Permanent address for a customer | `StaticWalletAsync()` | `POST /v1/static-wallets` |
| Issued addresses of a customer | `GetStaticWalletAsync()` | `GET /v1/static-wallets` |
| Deposits to permanent addresses | `StaticDepositsAsync()` | `GET /v1/static-wallets/deposits` |
| Balance | `BalancesAsync()` | `GET /v1/balances` |
| Saved withdrawal addresses | `AddressesAsync()` | `GET /v1/addresses` |
| Request a withdrawal | `CreatePayoutAsync()` | `POST /v1/payouts` |
| Withdrawal status | `GetPayoutAsync()` | `GET /v1/payouts/:id` |

Withdrawals go only to addresses you saved in the dashboard and need a key with the "Withdraw" permission. Errors come as `OnePayException` with `Status` and `Code`.

## Payment statuses

| Status | Meaning |
|---|---|
| `pending` | No confirmed payment yet |
| `partial` | Less arrived; the buyer can add the rest to the same address |
| `paid`, `overpaid` | Paid. Deliver the order |
| `expired` | The time to pay ran out |
| `late` | Money arrived after that: it is on your balance, the order is not paid |

## Three rules

- **The API key stays on your server.** Never in a browser, a mobile app or a public repository.
- **The buyer coming back is not proof of payment.** Ask the API.
- **Verify every webhook** against the raw body, before any JSON parsing. The function for it is in this SDK.

## Coins and minimum amounts

| Coin | Network | Invoices from |
|---|---|---|
| USDT, USDC | Polygon | $1 |
| USDT, USDC, BNB | BNB Smart Chain | $2 |
| USDT, USDC, SOL | Solana | $2 |
| USDC, ETH | Base | $1 / $2 |
| USDT | TRON (TRC-20) | $10 |
| BTC | Bitcoin Lightning | $1 |
| BTC | Bitcoin | $20 |
| LTC, DOGE, BCH, DASH | own networks | $5 |
| ETH | Ethereum | $20 |

The [full list](https://01pay.io/accept/) has more than 30 coins on 24 networks. `GET /v1/coins` returns the ones that are available now.

## FAQ

### Does it support .NET Framework?

No, .NET 8 or newer. From an older app call the [REST API](https://app.01pay.io/docs) directly.

### Is the client thread-safe?

Yes. Register one `OnePayClient` as a singleton.

### How much does 01Pay cost?

The SDK is free. The fee is 0.4% of each credited payment, with no monthly cost. See [pricing](https://01pay.io/pricing/).

## Help

Bugs and ideas: open an issue, without API keys and customer data. Your account or a payment: [support@01pay.io](mailto:support@01pay.io). Vulnerabilities: see [SECURITY.md](SECURITY.md).

## More from 01Pay

- Shops: [WooCommerce](https://github.com/01pay-io/woocommerce-crypto-payment-gateway) · [PrestaShop](https://github.com/01pay-io/prestashop-crypto-payment-gateway) · [Magento 2](https://github.com/01pay-io/magento-2-crypto-payment-gateway) · [OpenCart](https://github.com/01pay-io/opencart-crypto-payment-gateway) · [Easy Digital Downloads](https://github.com/01pay-io/easy-digital-downloads-crypto-payment-gateway) · [Paid Memberships Pro](https://github.com/01pay-io/paid-memberships-pro-crypto-payment-gateway)
- Hosting billing: [WHMCS](https://github.com/01pay-io/whmcs-crypto-payment-gateway) · [Blesta](https://github.com/01pay-io/blesta-crypto-payment-gateway) · [WISECP](https://github.com/01pay-io/wisecp-crypto-payment-gateway) · [FOSSBilling](https://github.com/01pay-io/fossbilling-crypto-payment-gateway) · [Paymenter](https://github.com/01pay-io/paymenter-crypto-payment-gateway)
- Forums and game servers: [XenForo](https://github.com/01pay-io/xenforo-crypto-payment-gateway) · [Invision Community](https://github.com/01pay-io/invision-community-crypto-payment-gateway) · [Azuriom](https://github.com/01pay-io/azuriom-crypto-payment-gateway)
- SDKs: [Node.js and TypeScript](https://github.com/01pay-io/crypto-payment-gateway-nodejs) · [Python](https://github.com/01pay-io/crypto-payment-gateway-python) · [PHP](https://github.com/01pay-io/crypto-payment-gateway-php) · [Laravel](https://github.com/01pay-io/crypto-payment-gateway-laravel) · [Go](https://github.com/01pay-io/crypto-payment-gateway-go) · [Java and Kotlin](https://github.com/01pay-io/crypto-payment-gateway-java) · [Ruby](https://github.com/01pay-io/crypto-payment-gateway-ruby)
- Telegram bots: [Python](https://github.com/01pay-io/telegram-crypto-payments-python) · [Node.js](https://github.com/01pay-io/telegram-crypto-payments-nodejs)
- [MCP server for AI agents](https://github.com/01pay-io/crypto-payments-mcp-server) · [Postman collection](https://github.com/01pay-io/crypto-payment-api-postman)

## License

[MIT](LICENSE). Made by [01Pay](https://01pay.io).
