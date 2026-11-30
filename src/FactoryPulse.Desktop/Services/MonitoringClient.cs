using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FactoryPulse.Desktop.Models;

namespace FactoryPulse.Desktop.Services;

public interface IMonitoringClient
{
    Task<SessionUser> GetSessionAsync(CancellationToken cancellationToken);
    Task<Machine[]> GetMachinesAsync(CancellationToken cancellationToken);
    Task<MachineSummary> GetSummaryAsync(CancellationToken cancellationToken);
    Task<MachineDetail> GetMachineAsync(Guid id, CancellationToken cancellationToken);
    Task<Reading?> GetLatestAsync(Guid id, CancellationToken cancellationToken);
    Task<Page<Reading>> GetHistoryAsync(Guid id, int page, DateTimeOffset? fromUtc, DateTimeOffset? toUtc,
        CancellationToken cancellationToken);
    Task<Page<Alarm>> GetAlarmsAsync(int page, bool active, Guid? machine, AlarmSeverity? severity,
        CancellationToken cancellationToken);
}

public sealed class MonitoringClient(HttpClient http) : IMonitoringClient
{
    internal const int MaximumPage = 10_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter<MachineStatus>(allowIntegerValues: false),
            new JsonStringEnumConverter<AlarmSeverity>(allowIntegerValues: false),
            new JsonStringEnumConverter<AlarmState>(allowIntegerValues: false) }
    };

    public Task<SessionUser> GetSessionAsync(CancellationToken cancellationToken) =>
        ReadAsync<SessionUser>("api/auth/me", cancellationToken);

    public Task<Machine[]> GetMachinesAsync(CancellationToken cancellationToken) =>
        ReadAsync<Machine[]>("api/machines", cancellationToken);

    public Task<MachineSummary> GetSummaryAsync(CancellationToken cancellationToken) =>
        ReadAsync<MachineSummary>("api/machines/summary", cancellationToken);

    public Task<MachineDetail> GetMachineAsync(Guid id, CancellationToken cancellationToken) =>
        ReadAsync<MachineDetail>($"api/machines/{id}", cancellationToken);

    public async Task<Reading?> GetLatestAsync(Guid id, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.GetAsync($"api/machines/{id}/readings/latest", cancellationToken)
            .ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NoContent ? null :
            await ReadContentAsync<Reading>(response, cancellationToken).ConfigureAwait(false);
    }

    public Task<Page<Reading>> GetHistoryAsync(Guid id, int page, DateTimeOffset? fromUtc, DateTimeOffset? toUtc,
        CancellationToken cancellationToken) => ReadAsync<Page<Reading>>(
            Pagination($"api/machines/{id}/readings", page) + UtcArgument("fromUtc", fromUtc) + UtcArgument("toUtc", toUtc),
            cancellationToken);

    public Task<Page<Alarm>> GetAlarmsAsync(int page, bool active, Guid? machine, AlarmSeverity? severity,
        CancellationToken cancellationToken)
    {
        string path = Pagination(active ? "api/alarms/active" : "api/alarms", page);
        path += machine is Guid id ? $"&machineId={id}" : string.Empty;
        path += severity is AlarmSeverity value ? $"&severity={value}" : string.Empty;
        return ReadAsync<Page<Alarm>>(path, cancellationToken);
    }

    private async Task<T> ReadAsync<T>(string path, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
        return await ReadContentAsync<T>(response, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<T> ReadContentAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new JsonException("The monitoring response was empty.");
    }

    private static string Pagination(string path, int page)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(page, MaximumPage);
        return FormattableString.Invariant($"{path}?page={page}&pageSize=25");
    }

    private static string UtcArgument(string key, DateTimeOffset? timestamp) =>
        timestamp is DateTimeOffset value
            ? $"&{key}={Uri.EscapeDataString(value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))}"
            : string.Empty;
}
