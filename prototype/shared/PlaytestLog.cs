#if CLASSV1_DEV
global using PlaytestLog = BepInEx.Logging.ManualLogSource;
#else
using System.Diagnostics;

namespace ClassV1;

// In Retail the compiler omits each call and its arguments, including ECS reads.
internal sealed class PlaytestLog
{
    [Conditional("CLASSV1_DEV")]
    internal void LogInfo(string message) { }
    [Conditional("CLASSV1_DEV")]
    internal void LogDebug(string message) { }
    [Conditional("CLASSV1_DEV")]
    internal void LogWarning(string message) { }
}
#endif
