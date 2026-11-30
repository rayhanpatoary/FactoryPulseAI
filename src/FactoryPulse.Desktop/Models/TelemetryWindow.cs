namespace FactoryPulse.Desktop.Models;

public sealed class TelemetryWindow
{
    public const int Capacity = 120;
    private readonly SortedDictionary<DateTimeOffset, Reading> samples = [];

    public bool Add(Reading reading)
    {
        if (samples.Count == Capacity && reading.TimestampUtc <= samples.First().Key)
        {
            return false;
        }

        if (!samples.TryAdd(reading.TimestampUtc, reading))
        {
            return false;
        }

        if (samples.Count > Capacity)
        {
            samples.Remove(samples.First().Key);
        }

        return true;
    }

    public Reading[] Snapshot() => samples.Values.ToArray();

    public void Clear() => samples.Clear();
}
