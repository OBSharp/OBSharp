using OBSharp.Interop.OBS;

using ObsLogLevel = OBSharp.Interop.OBS.Log;

namespace OBSharp.Loader;

public static class Logger
{
    public static void Debug(string text) => Log(ObsLogLevel.Debug, text);

    public static void Info(string text) => Log(ObsLogLevel.Info, text);

    public static void Warn(string text) => Log(ObsLogLevel.Warning, text);

    public static void Error(string text) => Log(ObsLogLevel.Error, text);

    private static void Log(ObsLogLevel logLevel, string text) => Obs.Blog((int)logLevel, $"[OBSharp.Loader]: {text}");
}
