using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace LADR.Services;

public static class UserProfileResolver
{
    public static string GetInteractiveUserLocalAppData()
    {
        try
        {
            var profileDir = TryWtsProfileDirectory();
            if (!string.IsNullOrWhiteSpace(profileDir))
            {
                return Path.Combine(profileDir, "AppData", "Local");
            }
        }
        catch (Exception ex)
        {
            LogDebug($"WTS profile resolution failed: {ex.Message}");
        }

        try
        {
            var profileDir = TryExplorerProfileDirectory();
            if (!string.IsNullOrWhiteSpace(profileDir))
            {
                return Path.Combine(profileDir, "AppData", "Local");
            }
        }
        catch (Exception ex)
        {
            LogDebug($"Explorer profile resolution failed: {ex.Message}");
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    }

    private static string? TryWtsProfileDirectory()
    {
        var sessionId = WTSGetActiveConsoleSessionId();
        if (sessionId == 0xFFFFFFFF)
        {
            return null;
        }

        if (!WTSQueryUserToken(sessionId, out var tokenHandle))
        {
            return null;
        }

        try
        {
            return GetProfileDirectoryFromToken(tokenHandle);
        }
        finally
        {
            CloseHandle(tokenHandle);
        }
    }

    private static string? TryExplorerProfileDirectory()
    {
        var explorer = Process.GetProcessesByName("explorer").FirstOrDefault();
        if (explorer == null)
        {
            return null;
        }

        if (!OpenProcessToken(explorer.Handle, TOKEN_QUERY, out var tokenHandle))
        {
            return null;
        }

        try
        {
            return GetProfileDirectoryFromToken(tokenHandle);
        }
        finally
        {
            CloseHandle(tokenHandle);
        }
    }

    private static string? GetProfileDirectoryFromToken(IntPtr tokenHandle)
    {
        uint size = 0;
        GetUserProfileDirectory(tokenHandle, IntPtr.Zero, ref size);
        if (size == 0)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (!GetUserProfileDirectory(tokenHandle, buffer, ref size))
            {
                return null;
            }

            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void LogDebug(string message)
    {
        Debug.WriteLine($"[LADR] {message}");
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(uint sessionId, out IntPtr tokenHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WTSGetActiveConsoleSessionId();

    [DllImport("userenv.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetUserProfileDirectory(IntPtr hToken, IntPtr lpProfileDir, ref uint lpcchSize);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    private const uint TOKEN_QUERY = 0x0008;
}
