using System;
using System.IO;

namespace AutoTranslator.Services.Static;

public static class ApplicationPaths
{
    public const string SettingsFileName = "AppSettings.json";

    public static string ProgramDirectory => AppContext.BaseDirectory;
    public static string SettingsFilePath => Path.Combine(ProgramDirectory, SettingsFileName);
    public static string LogsDirectory => Path.Combine(ProgramDirectory, "Logs");
    public static string DefaultProjectsDirectory => Path.Combine(ProgramDirectory, "Projects");
}
