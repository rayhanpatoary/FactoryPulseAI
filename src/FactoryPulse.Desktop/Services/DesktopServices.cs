using System.IO;
using System.Net.Http;
using FactoryPulse.Desktop.Configuration;
using FactoryPulse.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FactoryPulse.Desktop.Services;

internal static class DesktopServices
{
    internal static void AddDesktopServices(this HostApplicationBuilder builder)
    {
        builder.Services.AddOptions<DesktopOptions>().BindConfiguration(DesktopOptions.Section)
            .Validate(DesktopOptions.IsValid, "Desktop settings must specify an HTTPS origin and valid monitoring options.")
            .ValidateOnStart();
        builder.Services.AddHttpClient<IMonitoringClient, MonitoringClient>((services, http) =>
        {
            var settings = services.GetRequiredService<IOptions<DesktopOptions>>().Value;
            http.BaseAddress = settings.BackendUri;
            http.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
        builder.Services.AddSingleton(services => new Localization(
            services.GetRequiredService<IOptions<DesktopOptions>>().Value.Language,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FactoryPulseAI", "Desktop", "language.txt")));
        builder.Services.AddSingleton<IRealtimeMonitoring, RealtimeMonitoring>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(services => new SettingsViewModel(
            services.GetRequiredService<IOptions<DesktopOptions>>().Value.ApiBaseUrl));
        builder.Services.AddSingleton<FleetViewModel>();
        builder.Services.AddSingleton<DetailViewModel>();
        builder.Services.AddSingleton<AlarmsViewModel>();
        builder.Services.AddSingleton<HistoryViewModel>();
        builder.Services.AddSingleton<ShellViewModel>();
    }
}
