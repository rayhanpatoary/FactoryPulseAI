using System.Net;
using System.Net.Http;
using System.Text.Json;
using FactoryPulse.Desktop.Configuration;
using FactoryPulse.Desktop.Models;
using FactoryPulse.Desktop.Services;
using Xunit;

namespace FactoryPulse.Desktop.UnitTests;

public sealed class MonitoringClientTests
{
    [Fact]
    public async Task MapsMachineAndAlarmCodesFromTheBackend()
    {
        using var http = MakeClient((request, _) =>
        {
            string json = request.RequestUri!.AbsolutePath == "/api/machines"
                ? """[{"id":"d398af3e-46c8-4c64-a003-81318f8ab5c8","machineCode":"CNC-021","name":"CNC","status":"Running"}]"""
                : """{"page":1,"pageSize":25,"hasMore":false,"items":[{"id":14,"machineId":"d398af3e-46c8-4c64-a003-81318f8ab5c8","alarmCode":"TEMPERATURE_WARNING","severity":"Warning","state":"ActiveAcknowledged","createdAtUtc":"2026-11-25T08:00:00Z","acknowledgedAtUtc":"2026-11-25T08:10:00Z","resolvedAtUtc":null}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        });
        var client = new MonitoringClient(http);
        var token = TestContext.Current.CancellationToken;

        Machine machine = Assert.Single(await client.GetMachinesAsync(token));
        Assert.Equal(MachineStatus.Running, machine.Status);
        Alarm alarm = Assert.Single((await client.GetAlarmsAsync(1, true, machine.Id, AlarmSeverity.Warning, token)).Items);
        Assert.Equal(AlarmState.ActiveAcknowledged, alarm.State);
        Assert.Equal(AlarmSeverity.Warning, alarm.Severity);
        Assert.NotNull(alarm.AcknowledgedAtUtc);
    }

    [Fact]
    public async Task SendsFixedPageSizeAndUtcRangeAndHandlesNoReading()
    {
        using var http = MakeClient((request, _) =>
        {
            var address = request.RequestUri!;
            if (address.AbsolutePath.EndsWith("/latest", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            }

            Assert.Contains("page=3&pageSize=25", address.Query, StringComparison.Ordinal);
            Assert.Contains("fromUtc=2026-11-25T08:00:00.0000000Z", Uri.UnescapeDataString(address.Query), StringComparison.Ordinal);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"page":3,"pageSize":25,"hasMore":true,"items":[]}""")
            });
        });
        var client = new MonitoringClient(http);
        var token = TestContext.Current.CancellationToken;

        Assert.Null(await client.GetLatestAsync(Guid.NewGuid(), token));
        var from = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.FromHours(2));
        Assert.True((await client.GetHistoryAsync(Guid.NewGuid(), 3, from, null, token)).HasMore);
    }

    [Fact]
    public async Task SurfacesBackendAuthorizationStatusAndRejectsInvalidEnums()
    {
        using var forbidden = MakeClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)));
        var token = TestContext.Current.CancellationToken;
        HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(
            () => new MonitoringClient(forbidden).GetMachinesAsync(token));
        Assert.Equal(HttpStatusCode.Forbidden, error.StatusCode);

        using var badJson = MakeClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""[{"status":1}]""")
        }));
        await Assert.ThrowsAsync<JsonException>(() => new MonitoringClient(badJson).GetMachinesAsync(token));
    }

    [Fact]
    public async Task CancelsAnInFlightRequest()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var http = MakeClient(async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        Task<SessionUser> request = new MonitoringClient(http).GetSessionAsync(cancellation.Token);
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
    }

    [Theory]
    [InlineData("http://localhost:7161/", "hubs/monitoring")]
    [InlineData("https://user:password@localhost:7161/", "hubs/monitoring")]
    [InlineData("https://localhost:7161/", "//elsewhere/hubs")]
    public void RefusesInsecureOrCrossOriginSettings(string address, string hub)
    {
        Assert.False(DesktopOptions.IsValid(new DesktopOptions { ApiBaseUrl = address, HubPath = hub }));
    }

    private static HttpClient MakeClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new Handler(send)) { BaseAddress = new Uri("https://localhost:7161/") };

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
