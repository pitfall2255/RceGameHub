using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;

namespace RceGameHub;

/// <summary>Koppelt een groep keuzerondjes aan één tekstwaarde.</summary>
public class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? parameter, CultureInfo c) => Equals(value?.ToString(), parameter?.ToString());
    public object ConvertBack(object? value, Type t, object? parameter, CultureInfo c) => value is true ? parameter! : Binding.DoNothing;
}

public partial class MainWindow : Window
{
    readonly MainVM _vm = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(30) };

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        Loaded += async (_, _) => await _vm.StartAsync();
        _timer.Tick += async (_, _) => await _vm.RefreshAsync();
        _timer.Start();
    }

    static T? Item<T>(object sender) where T : class => (sender as FrameworkElement)?.DataContext as T;

    void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object s, RoutedEventArgs e) => Close();
    async void Refresh_Click(object s, RoutedEventArgs e) => await _vm.ForceRefreshAsync();
    void ClearSearch_Click(object s, RoutedEventArgs e) => _vm.Search = "";

    void Primary_Click(object s, RoutedEventArgs e) { if (_vm.Selected is { } g) _vm.Primary(g); }
    void WatchAll_Click(object s, RoutedEventArgs e) { if (_vm.Selected is { } g) MainVM.WatchAll(g); }
    void StorePage_Click(object s, RoutedEventArgs e) { if (_vm.Selected is { } g) MainVM.StorePage(g); }
    void Favorite_Click(object s, RoutedEventArgs e) { if (_vm.Selected is { } g) _vm.ToggleFavorite(g); }
    void Hide_Click(object s, RoutedEventArgs e) { if (_vm.Selected is { } g) _vm.ToggleHidden(g); }

    void Video_Click(object s, RoutedEventArgs e) => Web.Open(Item<Video>(s)?.Url);
    void VideoGame_Click(object s, RoutedEventArgs e) { if (Item<Video>(s)?.Game is { } g) { _vm.ShowInGames(g); GameList.ScrollIntoView(g); } }
    void News_Click(object s, RoutedEventArgs e) => Web.Open(Item<NewsItem>(s)?.Url);
    void Link_Click(object s, RoutedEventArgs e) => Web.Open(Item<Link>(s)?.Url);
}
