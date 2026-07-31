using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace LADR.Models;

public enum FolderStatus
{
    Normal,
    Relocated,
    Relocating,
    Restoring,
    Error
}

public class FolderItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private FolderStatus _status;
    private long _size;
    private string? _relocatedPath;

    public string Name { get; }

    public string FullPath { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public FolderStatus Status
    {
        get => _status;
        set
        {
            if (_status == value) return;
            _status = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusText));
        }
    }

    public long Size
    {
        get => _size;
        set
        {
            if (_size == value) return;
            _size = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SizeText));
        }
    }

    public string? RelocatedPath
    {
        get => _relocatedPath;
        set
        {
            if (_relocatedPath == value) return;
            _relocatedPath = value;
            OnPropertyChanged();
        }
    }

    public string SizeText => Size < 0 ? "Calculating..." : FormatBytes(Size);

    public string StatusText => Status switch
    {
        FolderStatus.Normal => "Local",
        FolderStatus.Relocated => "Relocated",
        FolderStatus.Relocating => "Relocating...",
        FolderStatus.Restoring => "Restoring...",
        FolderStatus.Error => "Error",
        _ => throw new ArgumentOutOfRangeException()
    };

    public FolderItem(string fullPath)
    {
        FullPath = fullPath;
        Name = Path.GetFileName(fullPath) ?? fullPath;
        _size = -1;
    }

    private static string FormatBytes(long bytes)
    {
        const long scale = 1024;
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        if (bytes == 0) return "0 B";
        var unitIndex = (int)Math.Log(bytes, scale);
        unitIndex = Math.Min(unitIndex, units.Length - 1);
        var value = bytes / Math.Pow(scale, unitIndex);
        return $"{value:0.##} {units[unitIndex]}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
