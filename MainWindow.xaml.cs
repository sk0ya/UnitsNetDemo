using System.Windows;

namespace MarsThrusterDemo;

/// <summary>
/// 複数の UnitsNet デモを上部タブで切り替えるシェル。
/// 各デモは UserControl として実装され、ここでは表示の出し分けだけを行う。
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;

        MarsView.Visibility   = sender == NavMars   ? Visibility.Visible : Visibility.Collapsed;
        LengthView.Visibility = sender == NavLength ? Visibility.Visible : Visibility.Collapsed;
        LabView.Visibility    = sender == NavLab    ? Visibility.Visible : Visibility.Collapsed;
        ToolboxView.Visibility = sender == NavToolbox ? Visibility.Visible : Visibility.Collapsed;
    }
}
