using HorizonLunaris.Contracts;
using System.Threading;
using System.Threading.Tasks;

namespace HorizonLunaris.Web.Services;

public class AuthenticationCookieHandler(IHttpContextAccessor accessor)
    : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var ticket = accessor.HttpContext?.Request.Cookies[
            "HorizonLunaris.Auth"];

        if (!string.IsNullOrEmpty(ticket))
        {
            request.Headers.TryAddWithoutValidation(
                "Cookie",
                $"HorizonLunaris.Auth={ticket}");
        }

        return base.SendAsync(request, cancellationToken);
    }
}