namespace Pulse.Api.Status;

public static class Uptime
{
    // Вниз, а не по правилам округления: 99,999 % показалось бы «100», хотя падение было. 100 — только без единого падения
    public static double? Percent(int up, int total) =>
        total == 0 ? null : Math.Floor(up * 10000.0 / total) / 100;
}
