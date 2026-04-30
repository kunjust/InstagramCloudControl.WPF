using System.Windows;
using InstagramCloudControl.WPF.ViewModels;

namespace InstagramCloudControl.WPF.Views;

public partial class EmailManagementView : Window
{
    public EmailManagementView(EmailManagementViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        
        // Initial load
        Loaded += async (s, e) => 
        {
            if (viewModel.LoadAccountsCommand.CanExecute(null))
            {
                await viewModel.LoadAccountsCommand.ExecuteAsync(null);
            }

            if (viewModel.LoadBenchmarksCommand.CanExecute(null))
            {
                await viewModel.LoadBenchmarksCommand.ExecuteAsync(null);
            }
        };
    }
}
