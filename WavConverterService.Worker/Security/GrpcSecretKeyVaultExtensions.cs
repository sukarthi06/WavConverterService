using Azure.Identity;
using Azure.Security.KeyVault.Secrets;

namespace WavConverterService.Worker.Security;

public static class GrpcSecretKeyVaultExtensions
{
    // Reads only GrpcAuth--Secret. This app's identity may read that one secret but not list the vault,
    // so the usual Key Vault configuration provider (which lists all secrets) would get 403.
    public static IHostApplicationBuilder AddGrpcSecretFromKeyVault(this IHostApplicationBuilder builder)
    {
        var vaultUri = builder.Configuration["KeyVault:Uri"]
            ?? throw new InvalidOperationException("KeyVault:Uri is not configured.");

        var client = new SecretClient(new Uri(vaultUri), new DefaultAzureCredential());
        var secret = client.GetSecret("GrpcAuth--Secret").Value;

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["GrpcAuth:Secret"] = secret.Value
        });

        return builder;
    }
}