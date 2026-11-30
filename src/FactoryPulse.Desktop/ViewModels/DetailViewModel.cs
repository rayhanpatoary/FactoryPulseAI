using CommunityToolkit.Mvvm.ComponentModel;
using FactoryPulse.Desktop.Models;
using FactoryPulse.Desktop.Services;

namespace FactoryPulse.Desktop.ViewModels;

public sealed partial class DetailViewModel(IMonitoringClient client) : ObservableObject
{
    private readonly TelemetryWindow telemetry = new();
    private Guid? selected;

    [ObservableProperty] private MachineDetail? machine;
    [ObservableProperty] private MachineStatus? status;
    [ObservableProperty] private Reading? latest;
    [ObservableProperty] private IReadOnlyList<Reading> readings = [];
    [ObservableProperty] private IReadOnlyList<Alarm> alarms = [];

    internal void Select(Guid? id)
    {
        if (selected == id)
        {
            return;
        }

        selected = id;
        telemetry.Clear();
        Machine = null;
        Status = null;
        Latest = null;
        Readings = [];
        Alarms = [];
    }

    internal async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        Select(id);
        Task<MachineDetail> metadata = client.GetMachineAsync(id, cancellationToken);
        Task<Reading?> latest = client.GetLatestAsync(id, cancellationToken);
        Task<Page<Reading>> history = client.GetHistoryAsync(id, 1, null, null, cancellationToken);
        Task<Page<Alarm>> alarms = client.GetAlarmsAsync(1, false, id, null, cancellationToken);
        await Task.WhenAll(metadata, latest, history, alarms);
        cancellationToken.ThrowIfCancellationRequested();
        if (selected != id)
        {
            return;
        }

        MachineDetail detail = await metadata;
        Machine = detail;
        foreach (Reading reading in (await history).Items)
        {
            telemetry.Add(reading);
        }

        Reading? current = await latest;
        if (current is not null)
        {
            telemetry.Add(current);
        }

        if (Status is null || (current is not null && (Latest is null || current.TimestampUtc > Latest.TimestampUtc)))
        {
            Status = detail.Status;
        }

        PublishTelemetry();
        Alarms = (await alarms).Items;
    }

    internal async Task RefreshAlarmsAsync(Guid id, CancellationToken cancellationToken)
    {
        Page<Alarm> result = await client.GetAlarmsAsync(1, false, id, null, cancellationToken);
        if (selected == id)
        {
            Alarms = result.Items;
        }
    }

    internal void Apply(LiveReading frame)
    {
        if (selected != frame.MachineId || !telemetry.Add(frame.ToReading()))
        {
            return;
        }

        if (frame.Status is MachineStatus status && (Latest is null || frame.TimestampUtc > Latest.TimestampUtc))
        {
            Status = status;
        }

        PublishTelemetry();
    }

    private void PublishTelemetry()
    {
        Reading[] snapshot = telemetry.Snapshot();
        Latest = snapshot.LastOrDefault();
        Readings = snapshot;
    }
}
