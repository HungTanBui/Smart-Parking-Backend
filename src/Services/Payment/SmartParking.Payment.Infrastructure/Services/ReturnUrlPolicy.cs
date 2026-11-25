using Microsoft.Extensions.Configuration;
using SmartParking.Payment.Application.Common.Interfaces;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Allows gateway return/cancel URLs only when their origin is listed in <c>Payment:AllowedReturnOrigins</c>.
/// </summary>
public class ReturnUrlPolicy : IReturnUrlPolicy
{
    /// <summary>
    /// Configuration section holding the allowed origins array.
    /// </summary>
    public const string SectionKey = "Payment:AllowedReturnOrigins";

    /// <summary>
    /// Optional comma-separated override read from the environment or .env.
    /// </summary>
    public const string EnvironmentKey = "PAYMENT_ALLOWED_RETURN_ORIGINS";

    private static readonly string[] DefaultOrigins = ["http://localhost:5173"];

    private readonly HashSet<string> _allowedOrigins;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReturnUrlPolicy"/> class.
    /// </summary>
    /// <param name="configuration">Application configuration.</param>
    public ReturnUrlPolicy(IConfiguration configuration)
        : this(ReadOrigins(configuration))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReturnUrlPolicy"/> class with explicit origins.
    /// </summary>
    /// <param name="allowedOrigins">Allowed origins such as <c>http://localhost:5173</c>.</param>
    public ReturnUrlPolicy(IEnumerable<string> allowedOrigins)
    {
        _allowedOrigins = new HashSet<string>(
            allowedOrigins
                .Select(NormalizeOrigin)
                .Where(o => o != null)
                .Select(o => o!),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public bool IsAllowed(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        var origin = NormalizeOrigin(url);
        return origin != null && _allowedOrigins.Contains(origin);
    }

    private static IEnumerable<string> ReadOrigins(IConfiguration configuration)
    {
        var csv = configuration[EnvironmentKey] ?? Environment.GetEnvironmentVariable(EnvironmentKey);
        if (!string.IsNullOrWhiteSpace(csv))
        {
            return csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        var section = configuration.GetSection(SectionKey);
        var fromArray = section.GetChildren()
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!)
            .ToArray();

        if (fromArray.Length > 0)
        {
            return fromArray;
        }

        // A single string value (e.g. Payment__AllowedReturnOrigins="a,b") is also accepted.
        if (!string.IsNullOrWhiteSpace(section.Value))
        {
            return section.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        return DefaultOrigins;
    }

    private static string? NormalizeOrigin(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        // Credentials in the URL can disguise the real host to a human reader; never accept them.
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return null;
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }
}
