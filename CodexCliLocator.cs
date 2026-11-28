using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ChatGPT_Usage_Widget;

public static class CodexCliLocator
{
    public static string? FindExecutable() => FindExecutable(AppContext.BaseDirectory);

    public static string? FindExecutable(string? appBaseDirectory)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(appBaseDirectory))
            candidates.Add(Path.Combine(appBaseDirectory, "codex-cli", "bin", "codex.exe"));

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        candidates.AddRange(new[]
        {
            Path.Combine(appData, "npm", "node_modules", "@openai", "codex", "node_modules", "@openai", "codex-win32-x64", "vendor", "x86_64-pc-windows-msvc", "bin", "codex.exe"),
            Path.Combine(appData, "npm", "node_modules", "@openai", "codex-win32-x64", "vendor", "x86_64-pc-windows-msvc", "bin", "codex.exe")
        });

        var pathEntries = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var entry in pathEntries)
        {
            candidates.Add(Path.Combine(entry, "codex.exe"));
            candidates.Add(Path.Combine(entry, "node_modules", "@openai", "codex", "node_modules", "@openai", "codex-win32-x64", "vendor", "x86_64-pc-windows-msvc", "bin", "codex.exe"));
        }

        return candidates.FirstOrDefault(File.Exists);
    }
}
