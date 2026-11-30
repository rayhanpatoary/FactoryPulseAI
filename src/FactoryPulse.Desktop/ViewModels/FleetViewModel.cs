using System.Collections.Concurrent;
using CommunityToolkit.Mvvm.ComponentModel;
using FactoryPulse.Desktop.Models;
using FactoryPulse.Desktop.Services;

namespace FactoryPulse.Desktop.ViewModels;

public sealed partial class MachineRow(Machine machine) : ObservableObject
{
    public Guid Id => machine.Id;

    [ObservableProperty] private string code = machine.MachineCode;
    [ObservableProperty] private string name = machine.Name;
    [ObservableProperty] private MachineStatus status = machine.Status;
    [ObservableProperty] private Reading? latest;

    internal void ApplySnapshot(Machine catalog, Reading? reading)
    {
        Code = catalog.MachineCode;
        Name = catalog.Name;
        if (Latest is null)
        {
            Status = catalog.Status;
        }

        if (reading is not null)
        {
            Apply(reading, catalog.Status);
        }
    }

    internal void Apply(Reading reading, MachineStatus? liveStatus = null)
    {
        if (Latest is not null && reading.TimestampUtc <= Latest.TimestampUtc)
        {
            return;
        }

        Latest = reading;
        if (liveStatus is MachineStatus value)
        {
            Status = value;
        }
    }
}

public sealed partial class FleetViewModel(IMonitoringClient client) : ObservableObject
{
    private Dictionary<Guid, MachineRow> byId = [];

    [ObservableProperty] private IReadOnlyList<MachineRow> rows = [];
    [ObservableProperty] private IReadOnlyDictionary<Guid, string> machineCodes = new Dictionary<Guid, string>();
    [ObservableProperty] private MachineRow? selectedMachine;
    [ObservableProperty] private MachineSummary? summary;
    [ObservableProperty] private string? activeAlarmCount;
    [ObservableProperty] private DateTimeOffset? lastReading;
    [ObservableProperty] private bool showSummary = true;
    [ObservableProperty] private bool loaded;

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        Task<Machine[]> catalog = client.GetMachinesAsync(cancellationToken);
        Task<MachineSummary> totals = client.GetSummaryAsync(cancellationToken);
        Task<Page<Alarm>> alarms = client.GetAlarmsAsync(1, true, null, null, cancellationToken);
        await Task.WhenAll(catalog, totals, alarms);
        Machine[] machines = await catalog;
        var latest = new ConcurrentDictionary<Guid, Reading>();
        await Parallel.ForEachAsync(machines, new ParallelOptions
        {
            MaxDegreeOfParallelism = 4,
            CancellationToken = cancellationToken
        }, async (machine, token) =>
        {
            if (await client.GetLatestAsync(machine.Id, token).ConfigureAwait(false) is Reading reading)
            {
                latest.TryAdd(machine.Id, reading);
            }
        });

        cancellationToken.ThrowIfCancellationRequested();
        var replacement = new Dictionary<Guid, MachineRow>(machines.Length);
        foreach (Machine machine in machines)
        {
            // A live frame may arrive while its persisted REST snapshot is still in flight.
            MachineRow row = byId.TryGetValue(machine.Id, out MachineRow? previous) ? previous : new MachineRow(machine);
            row.ApplySnapshot(machine, latest.GetValueOrDefault(machine.Id));
            replacement.Add(row.Id, row);
        }

        var selectedId = SelectedMachine?.Id;
        byId = replacement;
        if (!Rows.SequenceEqual(replacement.Values))
        {
            Rows = replacement.Values.ToArray();
        }

        MachineCodes = Rows.ToDictionary(row => row.Id, row => row.Code);
        SelectedMachine = selectedId is Guid id && replacement.TryGetValue(id, out MachineRow? selected)
            ? selected : (Rows.Count == 0 ? null : Rows[0]);
        Summary = await totals;
        SetAlarmCount(await alarms);
        LastReading = Rows.Count == 0 ? null : Rows.Max(row => row.Latest?.TimestampUtc);
        Loaded = true;
    }

    internal async Task RefreshAlarmCountAsync(CancellationToken cancellationToken) =>
        SetAlarmCount(await client.GetAlarmsAsync(1, true, null, null, cancellationToken));

    internal void Apply(LiveReading reading)
    {
        if (byId.TryGetValue(reading.MachineId, out MachineRow? machine))
        {
            machine.Apply(reading.ToReading(), reading.Status);
            if (LastReading is null || reading.TimestampUtc > LastReading)
            {
                LastReading = reading.TimestampUtc;
            }
        }
    }

    internal void Clear()
    {
        Rows = [];
        MachineCodes = new Dictionary<Guid, string>();
        byId = [];
        SelectedMachine = null;
        Summary = null;
        ActiveAlarmCount = null;
        LastReading = null;
        Loaded = false;
    }

    private void SetAlarmCount(Page<Alarm> alarms) =>
        ActiveAlarmCount = FormattableString.Invariant($"{alarms.Items.Count}{(alarms.HasMore ? "+" : "")}");
}
