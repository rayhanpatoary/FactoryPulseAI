using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;

namespace FactoryPulse.Api.Security;

internal static class HostingRegistration
{
    internal static bool AddFactoryPulseHosting(this WebApplicationBuilder builder)
    {
        HostingOptions settings = builder.Configuration.GetSection("Hosting").Get<HostingOptions>() ?? new();
        if (settings.KeyRingPath is { } keyRingPath)
        {
            if (!Path.IsPathFullyQualified(keyRingPath))
            {
                throw new InvalidOperationException("Hosting:KeyRingPath must be an absolute directory path.");
            }

            builder.Services.AddDataProtection()
                .SetApplicationName("FactoryPulseAI")
                .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));
        }

        if (settings.TrustedProxyAddress is not { } address)
        {
            return false;
        }

        if (!IPAddress.TryParse(address, out IPAddress? proxy) ||
            IPAddress.IsLoopback(proxy) || proxy.Equals(IPAddress.Any) || proxy.Equals(IPAddress.IPv6Any))
        {
            throw new InvalidOperationException("Hosting:TrustedProxyAddress must be a specific non-loopback IP address.");
        }

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            options.KnownProxies.Add(proxy);
            options.ForwardLimit = 1;
        });
        return true;
    }

    private sealed class HostingOptions
    {
        public string? TrustedProxyAddress { get; set; }
        public string? KeyRingPath { get; set; }
    }
}
