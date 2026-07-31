using LADR.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LADR.Services;

public static class FolderService
{
    public static List<FolderItem> GetRealFolders(string localAppData)
    {
        if (!Directory.Exists(localAppData))
        {
            throw new DirectoryNotFoundException($"Local AppData folder not found: {localAppData}");
        }

        var folders = new List<FolderItem>();
        foreach (var dir in Directory.EnumerateDirectories(localAppData))
        {
            if (IsReparsePoint(dir))
            {
                continue;
            }

            folders.Add(new FolderItem(dir));
        }

        return folders.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static async Task<long> CalculateSizeAsync(FolderItem item, CancellationToken cancellationToken = default)
    {
        return await Task.Run(() => CalculateDirectorySize(item.FullPath, cancellationToken), cancellationToken);
    }

    private static long CalculateDirectorySize(string path, CancellationToken cancellationToken)
    {
        long size = 0;
        var queue = new Queue<string>();
        queue.Enqueue(path);

        while (queue.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = queue.Dequeue();
            try
            {
                foreach (var file in Directory.EnumerateFiles(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var info = new FileInfo(file);
                        if (!info.Exists) continue;
                        size += info.Length;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Skip files we can't access
                    }
                    catch (FileNotFoundException)
                    {
                        // File was deleted while scanning
                    }
                }

                foreach (var dir in Directory.EnumerateDirectories(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (IsReparsePoint(dir))
                    {
                        continue;
                    }

                    queue.Enqueue(dir);
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Skip directories we can't access
            }
            catch (DirectoryNotFoundException)
            {
                // Directory was deleted while scanning
            }
        }

        return size;
    }

    public static bool IsReparsePoint(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            return attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch
        {
            return false;
        }
    }
}
