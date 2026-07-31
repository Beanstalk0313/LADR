using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace LADR.Services;

public static class JunctionService
{
    public static async Task CreateJunctionAsync(string junctionPath, string targetPath)
    {
        if (Directory.Exists(junctionPath))
        {
            throw new IOException($"Cannot create junction: {junctionPath} already exists.");
        }

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c mklink /J \"{junctionPath}\" \"{targetPath}\"",
            Verb = "runas",
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var process = Process.Start(psi);
        if (process == null)
        {
            throw new InvalidOperationException("Failed to start cmd.exe for junction creation.");
        }

        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            var error = await process.StandardError.ReadToEndAsync();
            throw new Win32Exception(process.ExitCode, $"Failed to create junction: {error}");
        }
    }

    public static Task DeleteJunctionAsync(string junctionPath)
    {
        return Task.Run(() =>
        {
            if (!Directory.Exists(junctionPath))
            {
                return;
            }

            if (!FolderService.IsReparsePoint(junctionPath))
            {
                throw new IOException($"Path is not a junction: {junctionPath}");
            }

            Directory.Delete(junctionPath);
        });
    }
}
