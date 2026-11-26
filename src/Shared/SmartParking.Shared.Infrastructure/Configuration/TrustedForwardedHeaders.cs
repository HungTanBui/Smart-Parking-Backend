using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartParking.Shared.Infrastructure.Configuration;

public static class TrustedForwardedHeaders
{
    /// <summary>
    /// Honours X-Forwarded-* only from loopback (the framework default) plus the proxies and networks listed in
    /// ForwardedHeaders:KnownProxies / ForwardedHeaders:KnownNetworks. Clearing both lists, as services did before,
    /// let any caller that reached a service port write its own client IP into login and audit records.
    /// </summary>
    public static IServiceCollection AddTrustedForwardedHeaders(
        this IServiceCollection services, IConfiguration configuration, bool includeHost = false)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            if (includeHost)
                options.ForwardedHeaders |= ForwardedHeaders.XForwardedHost;

            foreach (var proxy in configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            foreach (var network in configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        });
        return services;
    }
}
