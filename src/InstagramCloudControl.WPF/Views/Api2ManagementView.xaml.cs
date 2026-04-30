using System.Windows;
using InstagramCloudControl.WPF.ViewModels;

namespace InstagramCloudControl.WPF.Views;

public partial class Api2ManagementView : Window
{
    public Api2ManagementView(Api2ManagementViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += async (s, e) =>
        {
            if (viewModel.InitializeCommand.CanExecute(null))
            {
                await viewModel.InitializeCommand.ExecuteAsync(null);
            }
        };
    }
}
