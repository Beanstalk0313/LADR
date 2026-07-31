using LADR.Models;
using System;
using System.IO;
using System.Threading.Tasks;

namespace LADR.Services;

public static class RelocationService
{
    public static async Task<RelocationResult> RelocateAsync(FolderItem item, string destinationRoot)
    {
        var originalPath = item.FullPath;
        var folderName = Path.GetFileName(originalPath) ?? item.Name;
        var targetPath = Path.Combine(destinationRoot, folderName);

        try
        {
            item.Status = FolderStatus.Relocating;

            if (Directory.Exists(targetPath))
            {
                throw new IOException($"Destination already exists: {targetPath}");
            }

            // Step 1: Move the folder to the destination.
            // Use Copy + Delete instead of Move to support cross-drive relocation.
            await CopyDirectoryAsync(originalPath, targetPath);
            Directory.Delete(originalPath, true);

            try
            {
                // Step 2: Create a junction at the original path pointing to the new location.
                await JunctionService.CreateJunctionAsync(originalPath, targetPath);

                // Step 3: Persist state.
                await RelocationState.AddAsync(new RelocationEntry
                {
                    OriginalPath = originalPath,
                    RelocatedPath = targetPath,
                    RelocatedAt = DateTimeOffset.Now
                });

                item.RelocatedPath = targetPath;
                item.Status = FolderStatus.Relocated;
                return RelocationResult.Succeeded(item, targetPath);
            }
            catch
            {
                // Rollback: move the folder back to its original location.
                if (Directory.Exists(targetPath) && !Directory.Exists(originalPath))
                {
                    await CopyDirectoryAsync(targetPath, originalPath);
                    Directory.Delete(targetPath, true);
                }

                throw;
            }
        }
        catch (Exception ex)
        {
            item.Status = FolderStatus.Error;
            return RelocationResult.Failed(item, ex.Message);
        }
    }

    private static async Task CopyDirectoryAsync(string sourceDir, string destinationDir)
    {
        await Task.Run(() =>
        {
            Directory.CreateDirectory(destinationDir);

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string target = Path.Combine(destinationDir, Path.GetFileName(file));
                File.Copy(file, target, true);
            }

            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                string target = Path.Combine(destinationDir, Path.GetFileName(dir));
                CopyDirectoryRecursive(dir, target);
            }
        });
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);

        foreach (var file in Directory.GetFiles(sourceDir))
        {
            string target = Path.Combine(destinationDir, Path.GetFileName(file));
            File.Copy(file, target, true);
        }

        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            string target = Path.Combine(destinationDir, Path.GetFileName(dir));
            CopyDirectoryRecursive(dir, target);
        }
    }


    public static async Task<RelocationResult> RestoreAsync(FolderItem item)
    {
        var originalPath = item.FullPath;
        var entry = await FindEntryAsync(originalPath);
        if (entry == null)
        {
            return RelocationResult.Failed(item, "No relocation record found for this folder.");
        }

        var targetPath = entry.RelocatedPath;
        if (!Directory.Exists(targetPath))
        {
            return RelocationResult.Failed(item, $"Relocated folder no longer exists: {targetPath}");
        }

        try
        {
            item.Status = FolderStatus.Restoring;

            // Remove the junction.
            await JunctionService.DeleteJunctionAsync(originalPath);

            // Move the folder back.
            Directory.Move(targetPath, originalPath);

            // Remove state.
            await RelocationState.RemoveAsync(originalPath);

            item.RelocatedPath = null;
            item.Status = FolderStatus.Normal;
            return RelocationResult.Succeeded(item, originalPath);
        }
        catch (Exception ex)
        {
            item.Status = FolderStatus.Error;
            return RelocationResult.Failed(item, ex.Message);
        }
    }

    private static async Task<RelocationEntry?> FindEntryAsync(string originalPath)
    {
        var entries = await RelocationState.LoadAsync();
        foreach (var entry in entries)
        {
            if (entry.OriginalPath.Equals(originalPath, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }
}

public class RelocationResult
{
    public bool Success { get; }
    public FolderItem Item { get; }
    public string Path { get; }
    public string ErrorMessage { get; }

    private RelocationResult(bool success, FolderItem item, string path, string errorMessage)
    {
        Success = success;
        Item = item;
        Path = path;
        ErrorMessage = errorMessage;
    }

    public static RelocationResult Succeeded(FolderItem item, string path) => new(true, item, path, string.Empty);
    public static RelocationResult Failed(FolderItem item, string errorMessage) => new(false, item, string.Empty, errorMessage);
}
