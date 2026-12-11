using System.Threading;

namespace ClassV1;

// Each native server process has its own manual-reset event. Whichever side opens it
// first keeps the event alive, so an early signal survives until the client reads it.
internal static class HostReadySignal
{
    internal static EventWaitHandle Open(uint serverPid) =>
        new(false, EventResetMode.ManualReset, @"Local\CLASSv1.HostReady." + serverPid);
}
