using LADR.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace LADR;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    private void GridViewColumnHeader_Click(object sender, RoutedEventArgs e)
    {
        // Sorting can be added here later. Currently a no-op to prevent exceptions.
    }
}
