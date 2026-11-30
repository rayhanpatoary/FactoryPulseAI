namespace FactoryPulse.Desktop.Models;

public enum MachineStatus { Offline, Running, Idle, Faulted }
public enum AlarmSeverity { Information, Warning, Critical }
public enum AlarmState { ActiveUnacknowledged, ActiveAcknowledged, Resolved }

public sealed record Machine(Guid Id, string MachineCode, string Name, MachineStatus Status);

public sealed record MachineDetail(Guid Id, string MachineCode, string Name, MachineStatus Status,
    string? Description, string MachineType, string Location);

public sealed record MachineSummary(long Total, long Offline, long Running, long Idle, long Faulted);

public sealed record Reading(Guid MachineId, DateTimeOffset TimestampUtc, double Temperature,
    double Vibration, int Rpm, double Torque, double ToolWear);

public sealed record Alarm(long Id, Guid MachineId, string AlarmCode, AlarmSeverity Severity,
    AlarmState State, DateTimeOffset CreatedAtUtc, DateTimeOffset? AcknowledgedAtUtc, DateTimeOffset? ResolvedAtUtc);

public sealed record Page<T>(int PageSize, bool HasMore, IReadOnlyList<T> Items);

public sealed record SessionUser(string UserName);
