using System.Diagnostics;

namespace Petra.Contracts.Telemetry;

public static class PetraActivitySource
{
    public static readonly ActivitySource Instance = new("Petra");
}
