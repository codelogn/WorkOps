using System.Windows;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views
{
    public partial class TimesWindow : Window
    {
        public TimesWindow(TimesViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}