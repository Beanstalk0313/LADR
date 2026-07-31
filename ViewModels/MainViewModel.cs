using LADR.Models;
using LADR.Services;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace LADR.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private string _localAppData = string.Empty;
    private readonly ObservableCollection<FolderItem> _folders = new();
    private readonly CancellationTokenSource _sizeCalculationCts = new();

    private string _searchText = string.Empty;
    private string _statusMessage = "Ready";
    private string _destinationPath = string.Empty;
    private bool _isBusy;
    private bool _isCalculatingSizes;

    public MainViewModel()
    {
        FoldersView = CollectionViewSource.GetDefaultView(_folders);
        FoldersView.Filter = FilterFolders;

        RefreshCommand = new RelayCommand(_ => _ = RefreshAsync(), _ => !IsBusy);
        BrowseCommand = new RelayCommand(_ => BrowseDestination(), _ => !IsBusy);
        RelocateCommand = new RelayCommand(_ => _ = RelocateSelectedAsync(), _ => CanRelocate());
        RestoreCommand = new RelayCommand(_ => _ = RestoreSelectedAsync(), _ => CanRestore());
        SelectAllCommand = new RelayCommand(_ => SetSelection(true), _ => !IsBusy);
        SelectNoneCommand = new RelayCommand(_ => SetSelection(false), _ => !IsBusy);

        _ = InitializeAsync();
    }

    public ICollectionView FoldersView { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value;
            OnPropertyChanged();
            FoldersView.Refresh();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            if (_statusMessage == value) return;
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public string DestinationPath
    {
        get => _destinationPath;
        set
        {
            if (_destinationPath == value) return;
            _destinationPath = value;
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool IsCalculatingSizes
    {
        get => _isCalculatingSizes;
        set
        {
            if (_isCalculatingSizes == value) return;
            _isCalculatingSizes = value;
            OnPropertyChanged();
        }
    }

    public ICommand RefreshCommand { get; }
    public ICommand BrowseCommand { get; }
    public ICommand RelocateCommand { get; }
    public ICommand RestoreCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }

    private async Task InitializeAsync()
    {
        _localAppData = UserProfileResolver.GetInteractiveUserLocalAppData();

        if (!Directory.Exists(_localAppData) || IsCurrentElevatedUsersLocalAppData(_localAppData))
        {
            MessageBox.Show(
                "Could not automatically determine your Local AppData folder. Please select it manually.",
                "Select Local AppData",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            _localAppData = PromptForLocalAppData() ?? _localAppData;
        }

        StatusMessage = $"Local AppData: {_localAppData}";
        await RefreshAsync();
    }

    private static bool IsCurrentElevatedUsersLocalAppData(string path)
    {
        // When running as admin, Environment.GetFolderPath returns the admin's Local AppData.
        // If the resolved path matches that, we probably got the wrong user.
        var elevatedPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return path.Equals(elevatedPath, StringComparison.OrdinalIgnoreCase);
    }

    private static string? PromptForLocalAppData()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select your Local AppData folder (e.g., C:\\Users\\<you>\\AppData\\Local)"
        };

        if (dialog.ShowDialog() == true && IsValidLocalAppDataPath(dialog.FolderName))
        {
            return dialog.FolderName;
        }

        return null;
    }

    private static bool IsValidLocalAppDataPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (!Directory.Exists(path)) return false;

        var expectedEnding = Path.Combine("AppData", "Local");
        return path.EndsWith(expectedEnding, StringComparison.OrdinalIgnoreCase);
    }

    private async Task RefreshAsync()
    {
        IsBusy = true;
        StatusMessage = "Scanning folders...";
        _folders.Clear();

        try
        {
            var folders = await Task.Run(() => FolderService.GetRealFolders(_localAppData));
            var relocated = await RelocationState.LoadAsync();

            foreach (var folder in folders)
            {
                var entry = relocated.FirstOrDefault(e =>
                    e.OriginalPath.Equals(folder.FullPath, StringComparison.OrdinalIgnoreCase));
                if (entry != null)
                {
                    folder.Status = FolderStatus.Relocated;
                    folder.RelocatedPath = entry.RelocatedPath;
                }

                _folders.Add(folder);
            }

            StatusMessage = $"Found {_folders.Count} folders. Calculating sizes...";
            _ = CalculateSizesAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task CalculateSizesAsync()
    {
        IsCalculatingSizes = true;
        try
        {
            foreach (var folder in _folders)
            {
                _sizeCalculationCts.Token.ThrowIfCancellationRequested();
                var size = await FolderService.CalculateSizeAsync(folder, _sizeCalculationCts.Token);
                folder.Size = size;
            }

            StatusMessage = $"Found {_folders.Count} folders. Total size calculated.";
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation
        }
        finally
        {
            IsCalculatingSizes = false;
        }
    }

    private bool FilterFolders(object obj)
    {
        if (obj is not FolderItem folder) return false;
        if (string.IsNullOrWhiteSpace(SearchText)) return true;
        return folder.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private void BrowseDestination()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select destination folder",
            FolderName = DestinationPath
        };

        if (dialog.ShowDialog() == true)
        {
            DestinationPath = dialog.FolderName;
        }
    }

    private bool CanRelocate()
    {
        return !IsBusy
               && !string.IsNullOrWhiteSpace(DestinationPath)
               && _folders.Any(f => f.IsSelected && f.Status == FolderStatus.Normal);
    }

    private bool CanRestore()
    {
        return !IsBusy && _folders.Any(f => f.IsSelected && f.Status == FolderStatus.Relocated);
    }

    private async Task RelocateSelectedAsync()
    {
        var selected = _folders.Where(f => f.IsSelected && f.Status == FolderStatus.Normal).ToList();
        if (selected.Count == 0) return;

        if (!EnsureDestinationExists()) return;

        IsBusy = true;
        StatusMessage = $"Relocating {selected.Count} folder(s)...";

        try
        {
            foreach (var folder in selected)
            {
                var result = await RelocationService.RelocateAsync(folder, DestinationPath);
                if (!result.Success)
                {
                    MessageBox.Show(result.ErrorMessage, "Relocation Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }

            StatusMessage = "Relocation complete.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RestoreSelectedAsync()
    {
        var selected = _folders.Where(f => f.IsSelected && f.Status == FolderStatus.Relocated).ToList();
        if (selected.Count == 0) return;

        var confirm = MessageBox.Show(
            $"Restore {selected.Count} folder(s) back to Local AppData?",
            "Confirm Restore",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        IsBusy = true;
        StatusMessage = $"Restoring {selected.Count} folder(s)...";

        try
        {
            foreach (var folder in selected)
            {
                var result = await RelocationService.RestoreAsync(folder);
                if (!result.Success)
                {
                    MessageBox.Show(result.ErrorMessage, "Restore Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }

            StatusMessage = "Restore complete.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool EnsureDestinationExists()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(DestinationPath))
            {
                MessageBox.Show("Please select a destination folder.", "Destination Required", MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return false;
            }

            Directory.CreateDirectory(DestinationPath);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Cannot create destination folder: {ex.Message}", "Error", MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
    }

    private void SetSelection(bool selected)
    {
        foreach (var folder in _folders)
        {
            folder.IsSelected = selected;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
