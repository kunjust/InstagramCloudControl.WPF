using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using InstagramCloudControl.WPF.Services;

namespace InstagramCloudControl.WPF;

public class InstagramUserIdWindow : Window
{
    private readonly InstagramUserIdService _service;
    private readonly TextBox _textBox;

    public InstagramUserIdWindow()
    {
        _service = new InstagramUserIdService();

        Title = "对标管理";
        Width = 700;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(255, 248, 240));

        var mainGrid = new Grid();
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        mainGrid.Children.Add(CreateTopBar());

        var contentBorder = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16),
            Margin = new Thickness(16, 0, 16, 16),
            Effect = new DropShadowEffect { BlurRadius = 8, Opacity = 0.12 }
        };

        _textBox = new TextBox
        {
            AcceptsReturn = true,
            AcceptsTab = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13,
            Padding = new Thickness(12)
        };

        contentBorder.Child = _textBox;
        mainGrid.Children.Add(contentBorder);
        Grid.SetRow(contentBorder, 1);

        var bottomBar = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(16, 0, 16, 16)
        };

        var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var saveBtn = new Button
        {
            Content = "保存",
            Padding = new Thickness(20, 10, 20, 10),
            Background = new SolidColorBrush(Color.FromRgb(26, 115, 232)),
            Foreground = Brushes.White
        };
        saveBtn.Click += SaveBtn_Click;
        btnPanel.Children.Add(saveBtn);
        bottomBar.Child = btnPanel;

        mainGrid.Children.Add(bottomBar);
        Grid.SetRow(bottomBar, 2);

        Content = mainGrid;

        LoadExistingTargets();
    }

    private UIElement CreateTopBar()
    {
        var border = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16),
            Margin = new Thickness(16),
            Effect = new DropShadowEffect { BlurRadius = 8, Opacity = 0.12 }
        };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = "批量录入对标（Instagram 用户ID）",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold
        });
        stack.Children.Add(new TextBlock
        {
            Text = "一行一个用户ID；重复会自动过滤。",
            FontSize = 12,
            Foreground = Brushes.Gray,
            Margin = new Thickness(0, 4, 0, 0)
        });
        border.Child = stack;
        return border;
    }

    private void LoadExistingTargets()
    {
        var ids = _service.GetAllUserIds();
        if (ids.Count == 0)
        {
            return;
        }

        _textBox.Text = string.Join(Environment.NewLine, ids);
        _textBox.CaretIndex = _textBox.Text.Length;
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var (added, skipped) = _service.AddUserIds(_textBox.Text);
            LoadExistingTargets();
            MessageBox.Show($"保存完成\n\n新增：{added}\n过滤：{skipped}", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
