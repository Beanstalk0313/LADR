using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace LADR.Services;

public class RelocationEntry
{
    public string OriginalPath { get; set; } = string.Empty;
    public string RelocatedPath { get; set; } = string.Empty;
    public DateTimeOffset RelocatedAt { get; set; }
}

public static class RelocationState
{
    private static readonly string StateDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "LADR");

    private static readonly string StateFilePath = Path.Combine(StateDirectory, "relocations.json");

    public static async Task<IReadOnlyList<RelocationEntry>> LoadAsync()
    {
        if (!File.Exists(StateFilePath))
        {
            return Array.Empty<RelocationEntry>();
        }

        try
        {
            await using var stream = File.OpenRead(StateFilePath);
            var entries = await JsonSerializer.DeserializeAsync<List<RelocationEntry>>(stream);
            return entries ?? new List<RelocationEntry>();
        }
        catch (JsonException)
        {
            return Array.Empty<RelocationEntry>();
        }
    }

    public static async Task SaveAsync(IEnumerable<RelocationEntry> entries)
    {
        Directory.CreateDirectory(StateDirectory);
        var list = entries.ToList();
        await using var stream = File.Create(StateFilePath);
        await JsonSerializer.SerializeAsync(stream, list, new JsonSerializerOptions { WriteIndented = true });
    }

    public static async Task AddAsync(RelocationEntry entry)
    {
        var entries = (await LoadAsync()).ToList();
        entries.RemoveAll(e => e.OriginalPath.Equals(entry.OriginalPath, StringComparison.OrdinalIgnoreCase));
        entries.Add(entry);
        await SaveAsync(entries);
    }

    public static async Task RemoveAsync(string originalPath)
    {
        var entries = (await LoadAsync()).ToList();
        entries.RemoveAll(e => e.OriginalPath.Equals(originalPath, StringComparison.OrdinalIgnoreCase));
        await SaveAsync(entries);
    }
}
