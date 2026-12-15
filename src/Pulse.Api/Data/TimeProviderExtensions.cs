namespace Pulse.Api.Data;

public static class TimeProviderExtensions
{
    // PostgreSQL хранит микросекунды, .NET — 100 нс: без обрезки значение в памяти разойдётся с прочитанным из базы
    public static DateTimeOffset GetUtcNowForDb(this TimeProvider time)
    {
        var now = time.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
