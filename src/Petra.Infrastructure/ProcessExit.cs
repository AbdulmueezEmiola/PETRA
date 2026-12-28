namespace Petra.Infrastructure;

public static class ProcessExit
{
    /// <summary>
    /// Makes a crash end the process with exit code 1. Without this, a .NET service
    /// that is a container's main process (PID 1) prints the exception and then spins
    /// at full CPU without exiting, so nothing restarts it or reports the failure.
    /// Call first in Program.cs, before anything can throw.
    /// </summary>
    public static void OnUnhandledException()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            // The runtime's own message comes after this handler, so print it here.
            Console.Error.WriteLine($"Unhandled exception. {e.ExceptionObject}");
            Environment.Exit(1);
        };
    }
}
