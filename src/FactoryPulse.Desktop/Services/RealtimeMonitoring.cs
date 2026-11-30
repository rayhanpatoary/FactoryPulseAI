using System.Net.Http;
using System.Text.Json.Serialization;
using FactoryPulse.Desktop.Configuration;
using FactoryPulse.Desktop.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FactoryPulse.Desktop.Services;

public enum RealtimeState { Disconnected, Connecting, Connected, Reconnecting, Unavailable }

public sealed record LiveReading(Guid MachineId, DateTimeOffset TimestampUtc, double Temperature,
    double Vibration, int Rpm, double Torque, double ToolWear, MachineStatus? Status)
{
    public Reading ToReading() => new(MachineId, TimestampUtc, Temperature, Vibration, Rpm, Torque, ToolWear);
}

public interface IRealtimeMonitoring
{
    event Func<LiveReading, Task>? ReadingReceived;
    event Func<Guid, Task>? AlarmsChanged;
    event Func<RealtimeState, Task>? StateChanged;
    event Func<Task>? SnapshotRequired;
    Task StartAsync(CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
}

internal sealed partial class RealtimeMonitoring : IRealtimeMonitoring, IAsyncDisposable
{
    private readonly HubConnection connection;
    private readonly DesktopOptions settings;
    private readonly ILogger<RealtimeMonitoring> logger;
    private readonly IDisposable[] subscriptions;
    private readonly SemaphoreSlim lifecycle = new(1);

    public RealtimeMonitoring(IOptions<DesktopOptions> options, ILogger<RealtimeMonitoring> logger)
    {
        settings = options.Value;
        this.logger = logger;
        Uri address = new(settings.BackendUri, settings.HubPath);
        TimeSpan retry = TimeSpan.FromSeconds(settings.ReconnectSeconds);
        connection = new HubConnectionBuilder()
            .WithUrl(address, connectionOptions => connectionOptions.HttpMessageHandlerFactory = handler =>
            {
                if (handler is HttpClientHandler primary)
                {
                    primary.AllowAutoRedirect = false;
                    primary.UseCookies = false;
                }

                return handler;
            })
            .AddJsonProtocol(ConfigurePayload)
            .WithAutomaticReconnect([TimeSpan.Zero, retry, retry * 2, retry * 3])
            .Build();
        subscriptions =
        [
            connection.On<LiveReading>("MachineReadingUpdated", reading => ReadingReceived?.Invoke(reading) ?? Task.CompletedTask),
            connection.On<AlarmChange>("AlarmOpened", OnAlarmChanged),
            connection.On<AlarmChange>("AlarmResolved", OnAlarmChanged),
            connection.On<AlarmChange>("AlarmAcknowledged", OnAlarmChanged)
        ];
        connection.Reconnecting += _ => ReportAsync(RealtimeState.Reconnecting);
        connection.Reconnected += async _ =>
        {
            await ReportAsync(RealtimeState.Connected).ConfigureAwait(false);
            if (SnapshotRequired is { } refresh)
            {
                await refresh().ConfigureAwait(false);
            }
        };
        connection.Closed += _ => ReportAsync(RealtimeState.Disconnected);
    }

    public event Func<LiveReading, Task>? ReadingReceived;
    public event Func<Guid, Task>? AlarmsChanged;
    public event Func<RealtimeState, Task>? StateChanged;
    public event Func<Task>? SnapshotRequired;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (connection.State != HubConnectionState.Disconnected)
            {
                return;
            }

            await ReportAsync(RealtimeState.Connecting).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
            try
            {
                await connection.StartAsync(timeout.Token).ConfigureAwait(false);
                await ReportAsync(RealtimeState.Connected).ConfigureAwait(false);
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested &&
                error is HttpRequestException or HubException or OperationCanceledException or System.IO.IOException)
            {
                LogUnavailable(logger, error);
                await ReportAsync(RealtimeState.Unavailable).ConfigureAwait(false);
            }
        }
        finally
        {
            lifecycle.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await connection.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lifecycle.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (IDisposable subscription in subscriptions)
        {
            subscription.Dispose();
        }

        await connection.DisposeAsync().ConfigureAwait(false);
        lifecycle.Dispose();
    }

    private Task ReportAsync(RealtimeState state) => StateChanged?.Invoke(state) ?? Task.CompletedTask;
    private Task OnAlarmChanged(AlarmChange alarm) => AlarmsChanged?.Invoke(alarm.MachineId) ?? Task.CompletedTask;

    internal static void ConfigurePayload(JsonHubProtocolOptions options) =>
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter<MachineStatus>(allowIntegerValues: false));

    [LoggerMessage(Level = LogLevel.Debug, Message = "The live monitoring stream is unavailable.")]
    private static partial void LogUnavailable(ILogger logger, Exception error);

    internal sealed record AlarmChange(Guid MachineId);
}
