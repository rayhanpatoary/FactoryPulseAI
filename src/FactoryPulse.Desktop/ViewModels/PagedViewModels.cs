using CommunityToolkit.Mvvm.ComponentModel;
using FactoryPulse.Desktop.Models;
using FactoryPulse.Desktop.Services;

namespace FactoryPulse.Desktop.ViewModels;

public abstract partial class PagedViewModel<T> : ObservableObject
{
    [ObservableProperty] private IReadOnlyList<T> items = [];
    [ObservableProperty] private int page = 1;
    [ObservableProperty] private bool hasMore;
    [ObservableProperty] private bool loaded;

    protected void SetPage(int page, Page<T> result)
    {
        Items = result.Items;
        Page = page;
        HasMore = result.HasMore && page < MonitoringClient.MaximumPage;
        Loaded = true;
    }

    internal virtual void Clear()
    {
        Items = [];
        Page = 1;
        HasMore = false;
        Loaded = false;
    }
}

public sealed record MachineChoice(Guid? Id, string? Caption);
public sealed record SeverityChoice(AlarmSeverity? Value);

public sealed partial class AlarmsViewModel(IMonitoringClient client) : PagedViewModel<Alarm>
{
    private static readonly MachineChoice AllMachines = new(null, null);
    private static readonly SeverityChoice AllSeverities = new(null);
    private (bool Active, Guid? Machine, AlarmSeverity? Severity) applied = (true, null, null);

    [ObservableProperty] private bool activeOnly = true;
    [ObservableProperty] private MachineChoice? machineFilter = AllMachines;
    [ObservableProperty] private SeverityChoice? severityFilter = AllSeverities;
    [ObservableProperty] private IReadOnlyList<MachineChoice> machines = [AllMachines];

    public IReadOnlyList<SeverityChoice> Severities { get; } =
        [AllSeverities, .. Enum.GetValues<AlarmSeverity>().Select(severity => new SeverityChoice(severity))];

    internal void SetMachines(IEnumerable<MachineRow> rows)
    {
        Guid? selected = MachineFilter?.Id;
        Machines = [AllMachines, .. rows.Select(row => new MachineChoice(row.Id, row.Code + " · " + row.Name))];
        MachineFilter = Machines.FirstOrDefault(choice => choice.Id == selected) ?? AllMachines;
    }

    internal async Task LoadAsync(int page, bool applyFilters, CancellationToken cancellationToken)
    {
        var filters = applyFilters ? (ActiveOnly, MachineFilter?.Id, SeverityFilter?.Value) : applied;
        Page<Alarm> result = await client.GetAlarmsAsync(page, filters.Item1, filters.Item2, filters.Item3,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        applied = filters;
        SetPage(page, result);
    }

    internal override void Clear()
    {
        base.Clear();
        applied = (true, null, null);
        ActiveOnly = true;
        MachineFilter = AllMachines;
        SeverityFilter = AllSeverities;
    }
}

public sealed partial class HistoryViewModel(IMonitoringClient client, TimeProvider clock) : PagedViewModel<Reading>
{
    private Guid? machine;
    private DateTimeOffset? from;
    private DateTimeOffset? to;

    [ObservableProperty] private DateTime? fromDate;
    [ObservableProperty] private DateTime? throughDate;
    [ObservableProperty] private bool invalidRange;

    internal void Select(Guid? id)
    {
        if (machine != id)
        {
            Clear();
        }
    }

    internal async Task LoadAsync(Guid machineId, int page, bool applyFilters, CancellationToken cancellationToken)
    {
        bool reset = applyFilters || machine != machineId || to is null;
        if (reset && (FromDate?.Date > ThroughDate?.Date || ThroughDate?.Date == DateTime.MaxValue.Date))
        {
            InvalidRange = true;
            return;
        }

        DateTimeOffset? lower = reset ? LocalMidnight(FromDate) : from;
        DateTimeOffset? upper = reset ? LocalMidnight(ThroughDate?.Date.AddDays(1)) ?? clock.GetUtcNow() : to;
        InvalidRange = lower >= upper;
        if (InvalidRange)
        {
            return;
        }

        int requestedPage = reset ? 1 : page;
        Page<Reading> result = await client.GetHistoryAsync(machineId, requestedPage, lower, upper, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        machine = machineId;
        from = lower;
        to = upper;
        SetPage(requestedPage, result);
    }

    internal override void Clear()
    {
        base.Clear();
        machine = null;
        from = null;
        to = null;
        InvalidRange = false;
    }

    private static DateTimeOffset? LocalMidnight(DateTime? date) =>
        date is DateTime day ? new DateTimeOffset(DateTime.SpecifyKind(day.Date, DateTimeKind.Local)).ToUniversalTime() : null;
}
