using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Captura.FFmpeg;

namespace Captura
{
    public partial class FFmpegCodecsPage
    {
        public FFmpegCodecsPage()
        {
            InitializeComponent();
        }

        void OnOkClick(object sender, RoutedEventArgs e)
        {
            // Close the page or apply changes
            var parent = FindParentTabItem(this);
            if (parent != null)
            {
                parent.IsSelected = false;
                parent.IsSelected = true;
            }
        }

        void OnWarningCloseClick(object sender, RoutedEventArgs e)
        {
            // Clear the validation warning
            if (DataContext is ViewModels.FFmpegCodecsViewModel vm)
            {
                vm.ClearValidationWarning();
            }
        }

        void ArgsTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox textBox && DataContext is ViewModels.FFmpegCodecsViewModel vm)
            {
                var item = FindAncestorItem(textBox);
                if (item != null && item is FFmpegCodecSettings settings)
                {
                    vm.ValidateCustomCodecArgs(settings);
                }
            }
        }

        object FindAncestorItem(DependencyObject start)
        {
            var current = start;
            while (current != null)
            {
                if (current is FrameworkElement fe && fe.DataContext is FFmpegCodecSettings settings)
                    return settings;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        TabItem FindParentTabItem(FrameworkElement element)
        {
            var parent = VisualTreeHelper.GetParent(element);
            while (parent != null)
            {
                if (parent is TabItem tabItem)
                    return tabItem;
                parent = VisualTreeHelper.GetParent(parent);
            }
            return null;
        }
    }
}