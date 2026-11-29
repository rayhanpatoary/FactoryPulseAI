using System.Net;
using System.Net.Http;
using FactoryPulse.Desktop.Models;
using FactoryPulse.Desktop.Services;
using FactoryPulse.Desktop.ViewModels;
using Xunit;

namespace FactoryPulse.Desktop.UnitTests;

public sealed class DesktopStateTests
{
    [Fact]
    public async Task LoadsFleetAndUsesRestForAReconnectedSnapshot()
    {
        var fixture = new MonitoringFixture();
        await using ShellViewModel shell = fixture.CreateShell();
        Assert.Equal(DesktopPage.Dashboard, shell.Page);
        Assert.False(shell.HasAccess);
        await shell.RefreshCommand.ExecuteAsync(null);

        MachineRow row = Assert.Single(shell.Fleet.Rows);
        Assert.Equal("CNC-021", row.Code);
        Assert.Equal(46, row.Latest!.Temperature);
        Assert.Equal(BackendState.Connected, shell.Backend);
        Assert.Equal(RealtimeState.Connected, shell.Live);
        await fixture.SignalStateAsync(RealtimeState.Reconnecting);
        Assert.Equal(RealtimeState.Reconnecting, shell.Live);
        await fixture.RequestSnapshotAsync();
        await shell.RefreshCommand.ExecutionTask!;
        Assert.Equal(2, fixture.Snapshots);
    }

    [Fact]
    public async Task StaleRestAndLiveReadingsDoNotReplaceTheNewerFrame()
    {
        var fixture = new MonitoringFixture();
        await using ShellViewModel shell = fixture.CreateShell();
        await shell.RefreshCommand.ExecuteAsync(null);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var delayed = new TaskCompletionSource<Reading?>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Latest = async token =>
        {
            waiting.SetResult();
            return await delayed.Task.WaitAsync(token);
        };
        Task refresh = shell.RefreshCommand.ExecuteAsync(null);
        await waiting.Task.WaitAsync(TestContext.Current.CancellationToken);

        await fixture.EmitReadingAsync(8, MachineStatus.Idle);
        await fixture.EmitReadingAsync(5, MachineStatus.Faulted);
        delayed.SetResult(MonitoringFixture.StoredReading);
        await refresh;

        MachineRow row = Assert.Single(shell.Fleet.Rows);
        Assert.Equal(MachineStatus.Idle, row.Status);
        Assert.Equal(MonitoringFixture.Recorded.AddSeconds(8), row.Latest!.TimestampUtc);
        Assert.Equal(row.Latest.TimestampUtc, shell.Fleet.LastReading);
    }

    [Fact]
    public async Task AuthorizationFailureClearsPreviouslyLoadedPrivateData()
    {
        var fixture = new MonitoringFixture();
        await using ShellViewModel shell = fixture.CreateShell();
        await shell.RefreshCommand.ExecuteAsync(null);
        fixture.Session = _ => Task.FromException<SessionUser>(
            new HttpRequestException("Unauthorized", null, HttpStatusCode.Unauthorized));

        await shell.RefreshCommand.ExecuteAsync(null);

        Assert.False(shell.HasAccess);
        Assert.Null(shell.UserName);
        Assert.Empty(shell.Fleet.Rows);
        Assert.Equal(1, fixture.Stops);
        Assert.Equal("AccessRequired", shell.ErrorKey);
        Assert.Equal(BackendState.Connected, shell.Backend);
        Assert.Equal(RealtimeState.Unavailable, shell.Live);
    }

    [Fact]
    public async Task ShowsLoadingAndCancelsWithoutPublishingAnError()
    {
        var fixture = new MonitoringFixture();
        await using ShellViewModel shell = fixture.CreateShell();
        fixture.Session = async token =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new SessionUser("Fixture");
        };

        Task refresh = shell.RefreshCommand.ExecuteAsync(null);
        Assert.True(shell.IsLoading);
        Assert.Equal(BackendState.Connecting, shell.Backend);
        await shell.CancelWorkCommand.ExecuteAsync(null);
        await refresh;
        Assert.False(shell.IsLoading);
        Assert.Null(shell.ErrorKey);
        Assert.Equal(BackendState.Disconnected, shell.Backend);
    }

    [Fact]
    public async Task ShowsOfflineWhenTheBackendIsUnreachable()
    {
        var fixture = new MonitoringFixture { Session = _ => Task.FromException<SessionUser>(new HttpRequestException()) };
        await using ShellViewModel shell = fixture.CreateShell();
        await shell.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("BackendOffline", shell.ErrorKey);
        Assert.Equal(BackendState.Disconnected, shell.Backend);
    }

    [Fact]
    public async Task AppliesAlarmFiltersAndRefreshesAfterALiveAlarmEvent()
    {
        var fixture = new MonitoringFixture();
        await using ShellViewModel shell = fixture.CreateShell();
        await shell.RefreshCommand.ExecuteAsync(null);
        shell.Page = DesktopPage.Alarms;
        await shell.ReloadViewCommand.ExecutionTask!;
        shell.Alarms.ActiveOnly = false;
        shell.Alarms.SeverityFilter = Assert.Single(shell.Alarms.Severities, choice => choice.Value == AlarmSeverity.Warning);
        shell.Alarms.MachineFilter = Assert.Single(shell.Alarms.Machines, choice => choice.Id == MonitoringFixture.MachineId);
        await shell.ApplyFiltersCommand.ExecuteAsync(null);
        await shell.NextPageCommand.ExecuteAsync(null);
        await fixture.SignalAlarmsAsync();
        await shell.RefreshAlarmsCommand.ExecutionTask!;

        Assert.Equal((2, false, (Guid?)MonitoringFixture.MachineId, (AlarmSeverity?)AlarmSeverity.Warning), fixture.LastAlarmRequest);
        Assert.False(shell.Alarms.HasMore);
    }

    [Fact]
    public async Task KeepsHistoryUpperBoundAcrossPages()
    {
        var fixture = new MonitoringFixture();
        await using ShellViewModel shell = fixture.CreateShell();
        await shell.RefreshCommand.ExecuteAsync(null);
        shell.Page = DesktopPage.History;
        await shell.ReloadViewCommand.ExecutionTask!;
        DateTimeOffset? firstBound = fixture.LastHistoryRequest.To;
        Assert.NotNull(firstBound);
        await shell.NextPageCommand.ExecuteAsync(null);
        Assert.Equal((2, null, firstBound), fixture.LastHistoryRequest);
    }

    [Fact]
    public void TelemetryWindowOrdersSamplesAndKeepsOnlyTheNewest120()
    {
        var buffer = new TelemetryWindow();
        for (int i = 130; i >= 0; i--)
        {
            buffer.Add(MonitoringFixture.StoredReading with { TimestampUtc = MonitoringFixture.Recorded.AddSeconds(i) });
        }

        Reading[] readings = buffer.Snapshot();
        Assert.Equal(120, readings.Length);
        Assert.Equal(MonitoringFixture.Recorded.AddSeconds(11), readings[0].TimestampUtc);
        Assert.Equal(MonitoringFixture.Recorded.AddSeconds(130), readings[^1].TimestampUtc);
        Assert.False(buffer.Add(readings[^1]));
    }

    [Fact]
    public void SwitchingLanguageUpdatesLabelsAndFormattingCulture()
    {
        var labels = new Localization("en");
        Assert.Equal("Critical temperature", labels["TEMPERATURE_CRITICAL"]);
        labels.Language = "de";
        Assert.Equal("Kritische Temperatur", labels["TEMPERATURE_CRITICAL"]);
        Assert.Equal("Störung", labels["Faulted"]);
        Assert.Equal("de-de", labels.UiLanguage.IetfLanguageTag);
    }
}
