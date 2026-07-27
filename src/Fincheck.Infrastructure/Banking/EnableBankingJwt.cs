using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Fincheck.Infrastructure.Options;
using Microsoft.IdentityModel.Tokens;

namespace Fincheck.Infrastructure.Banking;

internal static class EnableBankingJwt
{
    public static string Create(EnableBankingOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ApplicationId))
            throw new InvalidOperationException("EnableBanking ApplicationId is required.");

        if (string.IsNullOrWhiteSpace(options.PrivateKeyPath))
            throw new InvalidOperationException("EnableBanking PrivateKeyPath is required.");

        var path = options.PrivateKeyPath;
        if (!Path.IsPathRooted(path))
            path = Path.GetFullPath(path);

        if (!File.Exists(path))
            throw new FileNotFoundException("Enable Banking private key not found.", path);

        var pem = File.ReadAllText(path);
        using var rsa = RSA.Create();
        rsa.ImportFromPem(pem);

        var credentials = new SigningCredentials(
            new RsaSecurityKey(rsa),
            SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };

        var now = DateTime.UtcNow;
        var header = new JwtHeader(credentials);
        header["kid"] = options.ApplicationId;
        header["typ"] = "JWT";

        var payload = new JwtPayload
        {
            { "iss", "enablebanking.com" },
            { "aud", "api.enablebanking.com" },
            { JwtRegisteredClaimNames.Iat, EpochTime.GetIntDate(now) },
            { JwtRegisteredClaimNames.Exp, EpochTime.GetIntDate(now.AddHours(1)) }
        };

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(header, payload));
    }
}
