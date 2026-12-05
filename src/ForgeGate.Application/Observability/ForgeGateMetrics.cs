using System.Diagnostics.Metrics;

namespace ForgeGate.Application.Observability;

/// <summary>Application-owned counters exported when <c>Observability:MetricsEnabled</c> is on.</summary>
public static class ForgeGateMetrics
{
    public const string MeterName = "ForgeGate";

    public static readonly Meter Meter = new(MeterName, "1.0.0");

    public static readonly Counter<long> ProviderAttempts = Meter.CreateCounter<long>(
        "forgegate.provider.attempts",
        description: "Outbound provider executions (includes failover and correction rounds)");

    public static readonly Counter<long> ChatCompletions = Meter.CreateCounter<long>(
        "forgegate.chat.completions",
        description: "POST /v1/chat/completions requests completed");
}