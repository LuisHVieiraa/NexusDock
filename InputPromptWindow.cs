using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NexusDock;

public sealed class InputPromptWindow : Window
{
    private readonly TextBox _textBox;

    public string Value => _textBox.Text.Trim();

    public InputPromptWindow(string title, string label, string initial = "")
    {
        Title = title;
        Width = 360;
        Height = 175;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(21, 25, 31));
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI Variable Text");

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var caption = new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromRgb(170, 182, 192)),
            Margin = new Thickness(0, 0, 0, 8)
        };

        _textBox = new TextBox
        {
            Text = initial,
            Height = 32,
            Padding = new Thickness(8, 5, 8, 5),
            Background = new SolidColorBrush(Color.FromRgb(16, 20, 25)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(55, 65, 76))
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };

        var cancel = new Button
        {
            Content = "Cancelar",
            MinWidth = 88,
            Margin = new Thickness(0, 0, 8, 0)
        };
        cancel.Click += (_, _) => DialogResult = false;

        var ok = new Button
        {
            Content = "Salvar",
            MinWidth = 88,
            IsDefault = true
        };
        ok.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(Value))
                DialogResult = true;
        };

        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        Grid.SetRow(caption, 0);
        Grid.SetRow(_textBox, 1);
        Grid.SetRow(buttons, 2);

        grid.Children.Add(caption);
        grid.Children.Add(_textBox);
        grid.Children.Add(buttons);

        Content = grid;

        Loaded += (_, _) =>
        {
            _textBox.Focus();
            _textBox.SelectAll();
        };
    }
}
