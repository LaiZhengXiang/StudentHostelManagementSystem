using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace StudentHostelSystem.Services;

public class PayPalService(IConfiguration cf, IHttpClientFactory httpClientFactory)
{
    public string ClientId => cf["PayPal:ClientId"] ?? "";
    public string Secret => cf["PayPal:Secret"] ?? "";
    public string BaseUrl => cf["PayPal:BaseUrl"] ?? "https://api-m.sandbox.paypal.com";
    public string Currency => cf["PayPal:Currency"] ?? "MYR";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId) &&
        !ClientId.Contains("YOUR_PAYPAL", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(Secret) &&
        !Secret.Contains("YOUR_PAYPAL", StringComparison.OrdinalIgnoreCase);

    private async Task<string> GetAccessTokenAsync()
    {
        var client = httpClientFactory.CreateClient();
        var authBytes = Encoding.ASCII.GetBytes($"{ClientId}:{Secret}");
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", Convert.ToBase64String(authBytes));

        var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")]);
        var res = await client.PostAsync($"{BaseUrl}/v1/oauth2/token", content);
        var json = await res.Content.ReadAsStringAsync();

        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"PayPal OAuth failed ({res.StatusCode}): {json}");

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("access_token").GetString() ?? "";
    }

    public async Task<string> CreateOrderAsync(decimal amount, string referenceId, string description)
    {
        string token = await GetAccessTokenAsync();
        var client = httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var body = new
        {
            intent = "CAPTURE",
            purchase_units = new[]
            {
                new
                {
                    reference_id = referenceId,
                    description,
                    amount = new
                    {
                        currency_code = Currency,
                        value = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    }
                }
            }
        };

        var res = await client.PostAsync(
            $"{BaseUrl}/v2/checkout/orders",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));

        var json = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"PayPal CreateOrder failed ({res.StatusCode}): {json}");

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("id").GetString() ?? "";
    }

    // Redirect flow: creates an order and returns the PayPal Sandbox approval page URL.
    public async Task<(string OrderId, string ApproveUrl)> CreateRedirectOrderAsync(
        decimal amount, string referenceId, string description, string returnUrl, string cancelUrl)
    {
        string token = await GetAccessTokenAsync();
        var client = httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var body = new
        {
            intent = "CAPTURE",
            purchase_units = new[]
            {
                new
                {
                    reference_id = referenceId,
                    description,
                    amount = new
                    {
                        currency_code = Currency,
                        value = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    }
                }
            },
            payment_source = new
            {
                paypal = new
                {
                    experience_context = new
                    {
                        brand_name = "Hostel Management",
                        user_action = "PAY_NOW",
                        landing_page = "LOGIN",
                        return_url = returnUrl,
                        cancel_url = cancelUrl
                    }
                }
            }
        };

        var res = await client.PostAsync(
            $"{BaseUrl}/v2/checkout/orders",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));

        var json = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"PayPal CreateOrder failed ({res.StatusCode}): {json}");

        using var doc = JsonDocument.Parse(json);
        string orderId = doc.RootElement.GetProperty("id").GetString() ?? "";
        string approveUrl = "";
        foreach (var link in doc.RootElement.GetProperty("links").EnumerateArray())
        {
            string rel = link.GetProperty("rel").GetString() ?? "";
            if (rel == "payer-action" || rel == "approve")
            {
                approveUrl = link.GetProperty("href").GetString() ?? "";
                break;
            }
        }

        if (string.IsNullOrEmpty(approveUrl))
            throw new InvalidOperationException("PayPal did not return an approval link.");

        return (orderId, approveUrl);
    }

    public async Task<(bool Success, string TransactionId, string Error)> CaptureOrderAsync(string orderId)
    {
        try
        {
            string token = await GetAccessTokenAsync();
            var client = httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var res = await client.PostAsync(
                $"{BaseUrl}/v2/checkout/orders/{Uri.EscapeDataString(orderId)}/capture",
                new StringContent("{}", Encoding.UTF8, "application/json"));

            var json = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
                return (false, "", $"PayPal Capture failed ({res.StatusCode}): {json}");

            using var doc = JsonDocument.Parse(json);
            string status = doc.RootElement.GetProperty("status").GetString() ?? "";
            if (!string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
                return (false, "", $"Unexpected PayPal capture status: {status}");

            string captureId = orderId;
            if (doc.RootElement.TryGetProperty("purchase_units", out var units) && units.GetArrayLength() > 0)
            {
                var firstUnit = units[0];
                if (firstUnit.TryGetProperty("payments", out var payments) &&
                    payments.TryGetProperty("captures", out var captures) &&
                    captures.GetArrayLength() > 0)
                {
                    captureId = captures[0].GetProperty("id").GetString() ?? orderId;
                }
            }

            return (true, captureId, "");
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }
}

