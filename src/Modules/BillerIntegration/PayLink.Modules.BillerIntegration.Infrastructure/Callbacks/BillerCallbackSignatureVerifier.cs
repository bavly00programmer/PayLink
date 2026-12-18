using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Callbacks;

public sealed class BillerCallbackSignatureVerifier(IConfiguration configuration)
{
    public bool Verify(string billerCode, ReadOnlySpan<byte> rawBody, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(billerCode) || string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        var secret = ResolveSecret(billerCode);
        if (string.IsNullOrEmpty(secret))
        {
            return false;
        }

        var providedHex = signatureHeader.Trim();
        if (providedHex.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
        {
            providedHex = providedHex["sha256=".Length..];
        }

        byte[] providedBytes;
        try
        {
            providedBytes = Convert.FromHexString(providedHex);
        }
        catch (FormatException)
        {
            return false;
        }

        var expectedBytes = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), rawBody);
        return CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }

    private string? ResolveSecret(string billerCode)
    {
        var section = configuration.GetSection("BillerIntegration");
        foreach (var child in section.GetChildren())
        {
            if (string.Equals(child.Key, billerCode.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                var secret = child["CallbackSecret"];
                if (!string.IsNullOrEmpty(secret))
                {
                    return secret;
                }
            }
        }

        return configuration[$"BillerIntegration:Callbacks:Secrets:{billerCode.Trim().ToUpperInvariant()}"];
    }
}
