using System.Runtime.InteropServices;
using Mortz.Server.Hosting;

CommandLine commandLine = new(args);
ServerLog.Start(commandLine);

int stopRequested = 0;
using PosixSignalRegistration interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
using PosixSignalRegistration terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);

int exitCode;
try
{
    using ServerProcess server = new(commandLine);
    exitCode = server.Run(() => Volatile.Read(ref stopRequested) != 0);
}
catch (Exception exception)
{
    ServerLog.For("server").Fatal(exception, "server crashed");
    ServerLog.Flush();
    throw;
}

ServerLog.Flush();
return exitCode;

void Stop(PosixSignalContext context)
{
    // Let the loop finish its pass and shut down cleanly instead of dying mid-tick.
    context.Cancel = true;
    Volatile.Write(ref stopRequested, 1);
}
