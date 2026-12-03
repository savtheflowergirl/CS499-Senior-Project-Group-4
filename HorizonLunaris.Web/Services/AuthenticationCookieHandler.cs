using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace HorizonLunaris.Web.Services;

public class AuthenticationCookieHandler(IHttpContextAccessor accessor)
    : DelegatingHandler
{
    private const string CsrfCookieName = "HorizonLunaris.CSRF";

    // The antiforgery cookie is kept on this handler instance so it survives
    // across API calls (unlike the browser session).
    private readonly object _csrfLock = new();
    private string? _csrfCookie;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var ticket = accessor.HttpContext?.Request.Cookies["HorizonLunaris.Auth"];

        var cookiePairs = new List<string>();

        if (!string.IsNullOrEmpty(ticket))
        {
            cookiePairs.Add($"HorizonLunaris.Auth={ticket}");
        }

        var isUnsafeMethod =
            request.Method != HttpMethod.Get &&
            request.Method != HttpMethod.Head &&
            request.Method != HttpMethod.Options &&
            request.Method != HttpMethod.Trace;

        if (isUnsafeMethod)
        {
            var apiRequestUri = request.RequestUri
                ?? throw new InvalidOperationException("The API request URI is missing.");

            var csrfTokenUri = new Uri(
                apiRequestUri.GetLeftPart(UriPartial.Authority) + "/api/auth/csrf-token");

            // Start with the existing antiforgery cookie, if we have one, so the
            // token the API returns is paired with the same cookie.
            lock (_csrfLock)
            {
                if (!string.IsNullOrEmpty(_csrfCookie))
                {
                    if (!cookiePairs.Any(cookie =>
                        cookie.StartsWith($"{CsrfCookieName}=",
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        cookiePairs.Add(_csrfCookie);
                    }
                }
            }

            using var csrfRequest = new HttpRequestMessage(HttpMethod.Get, csrfTokenUri);

            if (cookiePairs.Count > 0)
            {
                csrfRequest.Headers.TryAddWithoutValidation(
                    "Cookie",
                    string.Join("; ", cookiePairs));
            }

            using var csrfResponse = await base.SendAsync(
                csrfRequest,
                cancellationToken);

            csrfResponse.EnsureSuccessStatusCode();

            var csrfResult = await csrfResponse.Content
                .ReadFromJsonAsync<CsrfTokenResponse>(
                    cancellationToken: cancellationToken);

            if (string.IsNullOrWhiteSpace(csrfResult?.Token))
            {
                throw new InvalidOperationException(
                    "The API did not return an antiforgery token.");
            }

            request.Headers.TryAddWithoutValidation(
                "X-CSRF-TOKEN",
                csrfResult.Token);

            if (csrfResponse.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var setCookie in setCookies)
                {
                    var cookiePair = setCookie.Split(';', 2)[0].Trim();

                    if (string.IsNullOrWhiteSpace(cookiePair))
                    {
                        continue;
                    }

                    var separator = cookiePair.IndexOf('=');
                    if (separator > 0)
                    {
                        var name = cookiePair[..separator].Trim();

                        if (name.Equals(CsrfCookieName,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            lock (_csrfLock)
                            {
                                _csrfCookie = cookiePair;
                            }

                            // A fresh CSRF cookie from the API replaces any
                            // older one so it matches the token just issued.
                            cookiePairs.RemoveAll(cookie =>
                                cookie.StartsWith($"{name}=",
                                    StringComparison.OrdinalIgnoreCase));
                            cookiePairs.Add(cookiePair);
                            continue;
                        }

                        if (!cookiePairs.Any(cookie =>
                            cookie.StartsWith($"{name}=", StringComparison.OrdinalIgnoreCase)))
                        {
                            cookiePairs.Add(cookiePair);
                        }
                    }
                }
            }

            var cookieNames = csrfResponse.Headers.TryGetValues("Set-Cookie", out var headers)
                ? headers.Select(header =>
                    header.Split(';', 2)[0].Split('=', 2)[0].Trim())
                : [];

            Console.WriteLine(
                $"CSRF endpoint status: {(int)csrfResponse.StatusCode}; " +
                $"Set-Cookie names: {string.Join(", ", cookieNames)}");

            // The API may legitimately omit Set-Cookie when we already sent a
            // valid antiforgery cookie, so only fail if we have none at all.
            string? csrfCookie;
            lock (_csrfLock)
            {
                csrfCookie = _csrfCookie;
            }

            if (string.IsNullOrEmpty(csrfCookie))
            {
                throw new InvalidOperationException(
                    "The API antiforgery cookie is unavailable.");
            }
        }

        if (cookiePairs.Count > 0)
        {
            request.Headers.Remove("Cookie");
            request.Headers.TryAddWithoutValidation(
                "Cookie",
                string.Join("; ", cookiePairs));
        }

        return await base.SendAsync(request, cancellationToken);
    }

    private sealed record CsrfTokenResponse(string Token);
}