using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml;
using Microsoft.UI;
using System;
using Microsoft.Extensions.DependencyInjection;
using CarpeCast.ViewModels;
using CarpeCast.Models;
using Microsoft.Windows.ApplicationModel.Resources;

namespace CarpeCast.Views;

public sealed partial class DevicesPage : Page
{
    public DevicesViewModel ViewModel { get; }

    public DevicesPage()
    {
        ViewModel = App.Current.Services.GetRequiredService<DevicesViewModel>();
        this.InitializeComponent();
    }

    private void DisconnectDeviceButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        var device = (sender as Button)?.DataContext as DeviceModel;
        ViewModel.DisconnectDeviceCommand.Execute(device);
    }

    private void ConnectToSenderButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        var device = (sender as Button)?.DataContext as DeviceModel;
        ViewModel.ConnectToSenderCommand.Execute(device);
    }

    private async void AddDeviceByIpButton_Click(object sender, RoutedEventArgs e)
    {
        var loader = new ResourceLoader();
        var label = new TextBlock { Text = loader.GetString("AddDeviceByIpIpLabel") };
        var ipBox = new TextBox
        {
            PlaceholderText = "192.168.1.100",
            Margin = new Thickness(0, 8, 0, 0)
        };
        var errorText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 8, 0, 0)
        };
        if (Application.Current.Resources.TryGetValue(
                "SystemFillColorCriticalBrush", out var brush)
            && brush is Brush errorBrush)
        {
            errorText.Foreground = errorBrush;
        }

        var panel = new StackPanel();
        panel.Children.Add(label);
        panel.Children.Add(ipBox);
        panel.Children.Add(errorText);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = loader.GetString("AddDeviceByIpTitle"),
            Content = panel,
            PrimaryButtonText = loader.GetString("AddDeviceByIpConnect"),
            CloseButtonText = loader.GetString("AddDeviceByIpCancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                errorText.Visibility = Visibility.Collapsed;
                var error = await ViewModel.AddDeviceByIpAsync(ipBox.Text);
                if (error != null)
                {
                    args.Cancel = true;
                    errorText.Text = loader.GetString(error);
                    errorText.Visibility = Visibility.Visible;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }
}

public partial class StatusToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is string status)
        {
            return status == "Active"
                ? new SolidColorBrush(Colors.MediumSeaGreen)
                : new SolidColorBrush(Colors.Gray);
        }
        return new SolidColorBrush(Colors.Gray);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

public partial class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        return (value is bool b && b) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotImplementedException();
}

public partial class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        return (value is bool b && !b) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotImplementedException();
}
