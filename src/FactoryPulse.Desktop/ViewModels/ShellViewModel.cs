using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FactoryPulse.Desktop.Services;

namespace FactoryPulse.Desktop.ViewModels;

public enum DesktopPage { Dashboard, Machines, Details, Alarms, History, Settings }
public enum BackendState { Disconnected, Connecting, Connected }

public sealed record SettingsViewModel(string ApiAddress);

public sealed partial class ShellViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IMonitoringClient client;
    private readonly IRealtimeMonitoring realtime;
    private readonly IUiDispatcher dispatcher;
    private readonly CancellationTokenSource stopping = new();
    private TaskCompletionSource? activeWork;
    private CancellationTokenSource? workCancellation;
    private bool snapshotPending;
    private bool alarmsPending;

    [ObservableProperty] private DesktopPage page;
    [ObservableProperty] private BackendState backend;
    [ObservableProperty] private RealtimeState live;
    [ObservableProperty] private string? userName;
    [ObservableProperty] private string? errorKey;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool hasAccess;

    public ShellViewModel(IMonitoringClient client, IRealtimeMonitoring realtime, IUiDispatcher dispatcher,
        Localization labels, SettingsViewModel settings, FleetViewModel fleet, DetailViewModel detail,
        AlarmsViewModel alarms, HistoryViewModel history)
    {
        this.client = client;
        this.realtime = realtime;
        this.dispatcher = dispatcher;
        Labels = labels;
        Settings = settings;
        Fleet = fleet;
        Detail = detail;
        Alarms = alarms;
        History = history;
        Fleet.PropertyChanged += OnFleetChanged;
        realtime.ReadingReceived += OnReadingReceivedAsync;
        realtime.AlarmsChanged += OnAlarmsChangedAsync;
        realtime.StateChanged += OnLiveStateChangedAsync;
        realtime.SnapshotRequired += OnSnapshotRequiredAsync;
    }

    public Localization Labels { get; }
    public SettingsViewModel Settings { get; }
    public FleetViewModel Fleet { get; }
    public DetailViewModel Detail { get; }
    public AlarmsViewModel Alarms { get; }
    public HistoryViewModel History { get; }
    public IReadOnlyList<DesktopPage> Pages { get; } = Enum.GetValues<DesktopPage>();

    public object CurrentView => Page switch
    {
        DesktopPage.Details => Detail,
        DesktopPage.Alarms => Alarms,
        DesktopPage.History => History,
        DesktopPage.Settings => Settings,
        _ => Fleet
    };

    public bool CanInteract => !IsLoading;

    [RelayCommand]
    private Task RefreshAsync(CancellationToken cancellationToken) => RunAsync(async token =>
    {
        if (!HasAccess)
        {
            Backend = BackendState.Connecting;
        }

        SessionUserView(await client.GetSessionAsync(token));
        await Fleet.LoadAsync(token);
        Alarms.SetMachines(Fleet.Rows);
        await LoadViewAsync(null, token);
        await realtime.StartAsync(token);
    }, cancellationToken);

    [RelayCommand]
    private void OpenDetails() => Page = DesktopPage.Details;

    [RelayCommand]
    private Task CancelWorkAsync() => workCancellation?.CancelAsync() ?? Task.CompletedTask;

    [RelayCommand]
    private Task ApplyFiltersAsync(CancellationToken cancellationToken) =>
        RunAsync(token => LoadViewAsync(1, token, applyFilters: true), cancellationToken);

    [RelayCommand]
    private Task PreviousPageAsync(CancellationToken cancellationToken) =>
        RunAsync(token => LoadViewAsync(Math.Max(1, CurrentPage - 1), token), cancellationToken);

    [RelayCommand]
    private Task NextPageAsync(CancellationToken cancellationToken) =>
        RunAsync(token => IsNextPageAvailable ? LoadViewAsync(CurrentPage + 1, token) : Task.CompletedTask, cancellationToken);

    [RelayCommand]
    private void SetLanguage(string? language)
    {
        if (language is not null)
        {
            Labels.Language = language;
        }
    }

    private int CurrentPage => Page == DesktopPage.Alarms ? Alarms.Page : History.Page;
    private bool IsNextPageAvailable => Page == DesktopPage.Alarms ? Alarms.HasMore : History.HasMore;

    private void SessionUserView(Models.SessionUser session)
    {
        UserName = session.UserName;
        HasAccess = true;
        Backend = BackendState.Connected;
    }

    private Task LoadViewAsync(int? page, CancellationToken cancellationToken, bool applyFilters = false)
    {
        if (!HasAccess)
        {
            return Task.CompletedTask;
        }

        Guid? id = Fleet.SelectedMachine?.Id;
        return Page switch
        {
            DesktopPage.Details when id is Guid machine => Detail.LoadAsync(machine, cancellationToken),
            DesktopPage.Alarms => Alarms.LoadAsync(page ?? Alarms.Page, applyFilters, cancellationToken),
            DesktopPage.History when id is Guid machine => History.LoadAsync(machine, page ?? History.Page,
                applyFilters, cancellationToken),
            _ => Task.CompletedTask
        };
    }

    private async Task RunAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default)
    {
        if (IsLoading || stopping.IsCancellationRequested)
        {
            return;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token, cancellationToken);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        activeWork = completion;
        workCancellation = linked;
        IsLoading = true;
        ErrorKey = null;
        try
        {
            await operation(linked.Token);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            if (Backend == BackendState.Connecting)
            {
                Backend = BackendState.Disconnected;
            }
        }
        catch (OperationCanceledException)
        {
            Backend = BackendState.Disconnected;
            ErrorKey = "Timeout";
        }
        catch (HttpRequestException error)
        {
            await ReportFailureAsync(error, linked.Token);
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            Backend = BackendState.Connected;
            ErrorKey = "InvalidResponse";
        }
        finally
        {
            IsLoading = false;
            activeWork = null;
            workCancellation = null;
            completion.SetResult();
            ScheduleRefresh();
        }
    }

    private async Task ReportFailureAsync(HttpRequestException error, CancellationToken cancellationToken)
    {
        switch (error.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
            case HttpStatusCode.Forbidden:
                Backend = BackendState.Connected;
                ErrorKey = error.StatusCode == HttpStatusCode.Unauthorized ? "AccessRequired" : "Forbidden";
                UserName = null;
                HasAccess = false;
                Fleet.Clear();
                Detail.Select(null);
                Alarms.Clear();
                Alarms.SetMachines([]);
                History.Clear();
                try
                {
                    await realtime.StopAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                }

                Live = RealtimeState.Unavailable;
                break;
            case null or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout:
                Backend = BackendState.Disconnected;
                ErrorKey = "BackendOffline";
                break;
            default:
                Backend = BackendState.Connected;
                ErrorKey = "RequestFailed";
                break;
        }
    }

    private Task OnReadingReceivedAsync(LiveReading reading) => dispatcher.InvokeAsync(() =>
    {
        if (HasAccess)
        {
            Fleet.Apply(reading);
            if (Page == DesktopPage.Details)
            {
                Detail.Apply(reading);
            }
        }
    });

    private Task OnLiveStateChangedAsync(RealtimeState state) => dispatcher.InvokeAsync(() => Live = state);

    private Task OnSnapshotRequiredAsync() => dispatcher.InvokeAsync(() =>
    {
        snapshotPending = true;
        ScheduleRefresh();
    });

    private Task OnAlarmsChangedAsync(Guid _) => dispatcher.InvokeAsync(() =>
    {
        alarmsPending = true;
        ScheduleRefresh();
    });

    private void ScheduleRefresh()
    {
        if (!HasAccess || IsLoading || stopping.IsCancellationRequested)
        {
            return;
        }

        if (snapshotPending)
        {
            snapshotPending = false;
            alarmsPending = false;
            RefreshCommand.Execute(null);
        }
        else if (alarmsPending)
        {
            alarmsPending = false;
            RefreshAlarmsCommand.Execute(null);
        }
    }

    [RelayCommand]
    private Task RefreshAlarmsAsync(CancellationToken cancellationToken) => RunAsync(async token =>
    {
        await Fleet.RefreshAlarmCountAsync(token);
        if (Page == DesktopPage.Alarms)
        {
            await Alarms.LoadAsync(Alarms.Page, false, token);
        }
        else if (Page == DesktopPage.Details && Fleet.SelectedMachine is { } selected)
        {
            await Detail.RefreshAlarmsAsync(selected.Id, token);
        }
    }, cancellationToken);

    [RelayCommand]
    private Task ReloadViewAsync(CancellationToken cancellationToken) => RunAsync(
        token => LoadViewAsync(null, token), cancellationToken);

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(CanInteract));

    partial void OnPageChanged(DesktopPage value)
    {
        Fleet.ShowSummary = value == DesktopPage.Dashboard;
        OnPropertyChanged(nameof(CurrentView));
        if (HasAccess && !IsLoading)
        {
            ReloadViewCommand.Execute(null);
        }
    }

    private void OnFleetChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(FleetViewModel.SelectedMachine))
        {
            return;
        }

        Detail.Select(Fleet.SelectedMachine?.Id);
        History.Select(Fleet.SelectedMachine?.Id);
        if (HasAccess && !IsLoading && Page is DesktopPage.Details or DesktopPage.History)
        {
            ReloadViewCommand.Execute(null);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Fleet.PropertyChanged -= OnFleetChanged;
        realtime.ReadingReceived -= OnReadingReceivedAsync;
        realtime.AlarmsChanged -= OnAlarmsChangedAsync;
        realtime.StateChanged -= OnLiveStateChangedAsync;
        realtime.SnapshotRequired -= OnSnapshotRequiredAsync;
        await stopping.CancelAsync();
        if (activeWork is { } work)
        {
            await work.Task;
        }

        stopping.Dispose();
    }
}
