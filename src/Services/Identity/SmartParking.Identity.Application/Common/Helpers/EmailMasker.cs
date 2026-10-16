namespace SmartParking.Identity.Application.Common.Helpers;

public static class EmailMasker
{
    public static string Mask(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return string.Empty;

        var parts = email.Trim().Split('@');
        if (parts.Length != 2)
            return email;

        var local = parts[0];
        var domain = parts[1];

        if (local.Length <= 1)
        {
            return $"*@{domain}";
        }

        if (local.Length == 2)
        {
            return $"{local[0]}*@{domain}";
        }

        var maskedLocal = $"{local[0]}{new string('*', local.Length - 2)}{local[^1]}";
        return $"{maskedLocal}@{domain}";
    }
}
