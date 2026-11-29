using System.ComponentModel;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FactoryPulse.Desktop;

public partial class App : System.Windows.Application
{
    private IHost? host;
    private bool closing;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                Args = e.Args,
                ContentRootPath = AppContext.BaseDirectory
            });
            builder.Services.AddSingleton<MainWindow>();
            host = builder.Build();
            await host.StartAsync();
            MainWindow = host.Services.GetRequiredService<MainWindow>();
            MainWindow.Closing += CloseWindow;
            MainWindow.Show();
        }
        catch (Exception)
        {
            MessageBox.Show("Check the desktop configuration. / Prüfen Sie die Desktop-Konfiguration.",
                "FactoryPulse AI", MessageBoxButton.OK, MessageBoxImage.Error);
            await StopAsync();
            Shutdown(1);
        }
    }

    private async void CloseWindow(object? sender, CancelEventArgs e)
    {
        e.Cancel = true;
        if (closing)
        {
            return;
        }

        closing = true;
        MainWindow.Closing -= CloseWindow;
        MainWindow.IsEnabled = false;
        try
        {
            await StopAsync();
        }
        finally
        {
            Shutdown();
        }
    }

    private async Task StopAsync()
    {
        if (host is null)
        {
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await host.StopAsync(timeout.Token);
        }
        finally
        {
            if (host is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }
            else
            {
                host.Dispose();
            }
        }
    }
}
