using System.Text.Json;
using FactoryPulse.Desktop.Models;
using FactoryPulse.Desktop.Services;
using Microsoft.AspNetCore.SignalR;
using Xunit;

namespace FactoryPulse.Desktop.UnitTests;

public sealed class RealtimePayloadTests
{
    [Fact]
    public void MapsTheSignalRTelemetryPayloadAndStableStatusCode()
    {
        var protocol = new JsonHubProtocolOptions();
        RealtimeMonitoring.ConfigurePayload(protocol);
        const string payload = """
            {"machineId":"d398af3e-46c8-4c64-a003-81318f8ab5c8","machineCode":"CNC-021","status":"Idle",
             "timestampUtc":"2026-11-25T08:00:00Z","temperature":46,"vibration":1.1,"rpm":2150,"torque":16,"toolWear":0.07}
            """;
        LiveReading? frame = JsonSerializer.Deserialize<LiveReading>(payload, protocol.PayloadSerializerOptions);
        Assert.NotNull(frame);
        Assert.Equal(MachineStatus.Idle, frame.Status);
        Assert.Equal(MonitoringFixture.StoredReading, frame.ToReading());
    }

    [Theory]
    [InlineData("""{"alarmId":5,"machineId":"d398af3e-46c8-4c64-a003-81318f8ab5c8","isActive":true}""")]
    [InlineData("""{"alarmId":5,"machineId":"d398af3e-46c8-4c64-a003-81318f8ab5c8","resolvedAtUtc":"2026-11-25T08:00:00Z"}""")]
    [InlineData("""{"alarmId":5,"machineId":"d398af3e-46c8-4c64-a003-81318f8ab5c8","isAcknowledged":true}""")]
    public void ExtractsARestRefreshTargetFromEachAlarmPayload(string payload)
    {
        var protocol = new JsonHubProtocolOptions();
        RealtimeMonitoring.ConfigurePayload(protocol);
        RealtimeMonitoring.AlarmChange? alarm = JsonSerializer.Deserialize<RealtimeMonitoring.AlarmChange>(
            payload, protocol.PayloadSerializerOptions);
        Assert.NotNull(alarm);
        Assert.Equal(MonitoringFixture.MachineId, alarm.MachineId);
    }
}
