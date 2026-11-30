using FactoryPulse.Desktop.Configuration;
using FactoryPulse.Desktop.Models;
using FactoryPulse.Desktop.Services;
using FactoryPulse.Desktop.ViewModels;

namespace FactoryPulse.Desktop.UnitTests;

internal sealed class MonitoringFixture : IMonitoringClient, IRealtimeMonitoring, IUiDispatcher
{
    public static readonly Guid MachineId = Guid.Parse("d398af3e-46c8-4c64-a003-81318f8ab5c8");
    public static readonly DateTimeOffset Recorded = new(2026, 11, 25, 8, 0, 0, TimeSpan.Zero);
    public static readonly Reading StoredReading = new(MachineId, Recorded, 46, 1.1, 2150, 16, 0.07);

    public Func<CancellationToken, Task<SessionUser>> Session { get; set; } = _ => Task.FromResult(new SessionUser("Fixture"));
    public Func<CancellationToken, Task<Reading?>> Latest { get; set; } = _ => Task.FromResult<Reading?>(StoredReading);
    public Machine[] Machines { get; set; } = [new(MachineId, "CNC-021", "Milling station", MachineStatus.Running)];
    public int Snapshots { get; private set; }
    public int Stops { get; private set; }
    public (int Page, bool Active, Guid? Machine, AlarmSeverity? Severity) LastAlarmRequest { get; private set; }
    public (int Page, DateTimeOffset? From, DateTimeOffset? To) LastHistoryRequest { get; private set; }

    public event Func<LiveReading, Task>? ReadingReceived;
    public event Func<Guid, Task>? AlarmsChanged;
    public event Func<RealtimeState, Task>? StateChanged;
    public event Func<Task>? SnapshotRequired;

    public Task EmitReadingAsync(int seconds, MachineStatus? status = null) =>
        ReadingReceived?.Invoke(new LiveReading(MachineId, Recorded.AddSeconds(seconds), 50, 1.2, 2200, 17, 0.08, status))
        ?? Task.CompletedTask;

    public Task RequestSnapshotAsync() => SnapshotRequired?.Invoke() ?? Task.CompletedTask;
    public Task SignalAlarmsAsync() => AlarmsChanged?.Invoke(MachineId) ?? Task.CompletedTask;
    public Task SignalStateAsync(RealtimeState state) => StateChanged?.Invoke(state) ?? Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken) => SignalStateAsync(RealtimeState.Connected);

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Stops++;
        return SignalStateAsync(RealtimeState.Disconnected);
    }

    public Task InvokeAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    public Task<SessionUser> GetSessionAsync(CancellationToken cancellationToken) => Session(cancellationToken);

    public Task<Machine[]> GetMachinesAsync(CancellationToken cancellationToken)
    {
        Snapshots++;
        return Task.FromResult(Machines);
    }

    public Task<MachineSummary> GetSummaryAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new MachineSummary(Machines.Length, 0, Machines.Length, 0, 0));

    public Task<MachineDetail> GetMachineAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(new MachineDetail(id, "CNC-021", "Milling station", MachineStatus.Running, null, "CNC", "Cell 2"));

    public Task<Reading?> GetLatestAsync(Guid id, CancellationToken cancellationToken) => Latest(cancellationToken);

    public Task<Page<Reading>> GetHistoryAsync(Guid id, int page, DateTimeOffset? fromUtc, DateTimeOffset? toUtc,
        CancellationToken cancellationToken)
    {
        LastHistoryRequest = (page, fromUtc, toUtc);
        return Task.FromResult(new Page<Reading>(25, page == 1, [StoredReading]));
    }

    public Task<Page<Alarm>> GetAlarmsAsync(int page, bool active, Guid? machine, AlarmSeverity? severity,
        CancellationToken cancellationToken)
    {
        LastAlarmRequest = (page, active, machine, severity);
        return Task.FromResult(new Page<Alarm>(25, page == 1,
            [new(1, MachineId, "TEMPERATURE_WARNING", AlarmSeverity.Warning,
                AlarmState.ActiveUnacknowledged, Recorded, null, null)]));
    }

    public ShellViewModel CreateShell(IUiDispatcher? dispatcher = null) =>
        new(this, this, dispatcher ?? this, new Localization("en"), new SettingsViewModel(new DesktopOptions().ApiBaseUrl),
            new FleetViewModel(this), new DetailViewModel(this), new AlarmsViewModel(this), new HistoryViewModel(this, TimeProvider.System));
}
