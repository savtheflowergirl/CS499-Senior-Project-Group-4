using System.Net.Http.Json;

namespace HorizonLunaris.Web.Services;

public class CsrfTokenHandler(IHttpClientFactory httpClientFactory) : DelegatingHandler
{
    private sealed record CsrfTokenResponse(string Token);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Method == HttpMethod.Post ||
            request.Method == HttpMethod.Put ||
            request.Method == HttpMethod.Delete)
        {
            var tokenClient = httpClientFactory.CreateClient("HorizonApiCsrf");
            using var tokenResponse = await tokenClient.GetAsync("api/antiforgery/token", cancellationToken);
            tokenResponse.EnsureSuccessStatusCode();

            var payload = await tokenResponse.Content.ReadFromJsonAsync<CsrfTokenResponse>(cancellationToken);
            if (!string.IsNullOrWhiteSpace(payload?.Token))
            {
                request.Headers.Remove("X-CSRF-TOKEN");
                request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", payload.Token);
            }

            if (tokenResponse.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                var csrfCookie = setCookies
                    .Select(c => c.Split(';')[0].Trim())
                    .FirstOrDefault(c => c.StartsWith("HorizonLunaris.CSRF=", StringComparison.Ordinal));

                if (!string.IsNullOrWhiteSpace(csrfCookie))
                {
                    var existingCookies = request.Headers.TryGetValues("Cookie", out var current)
                        ? string.Join("; ", current)
                        : string.Empty;

                    var combinedCookies = string.IsNullOrWhiteSpace(existingCookies)
                        ? csrfCookie
                        : $"{existingCookies}; {csrfCookie}";

                    request.Headers.Remove("Cookie");
                    request.Headers.TryAddWithoutValidation("Cookie", combinedCookies);
                }
            }
        }

        return await base.SendAsync(request, cancellationToken);
    }
}