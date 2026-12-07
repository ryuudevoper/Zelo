using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Zelo.Controls;

/// <summary>Cabeçalho de página: ícone em quadrado com gradiente, título e descrição.</summary>
public class PageHeader : Grid
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(PageHeader), new(null, (d, _) => ((PageHeader)d).Build()));
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(PageHeader), new(null, (d, _) => ((PageHeader)d).Build()));
    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(PageHeader), new(null, (d, _) => ((PageHeader)d).Build()));

    public string? Glyph { get => (string?)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Subtitle { get => (string?)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }

    public PageHeader()
    {
        Margin = new Thickness(0, 0, 0, 18);
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition());
    }

    void Build()
    {
        Children.Clear();
        var tile = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(11),
            Background = (Brush)Application.Current.Resources["Panel2"],
            BorderBrush = (Brush)Application.Current.Resources["Line2"], BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 16, 0),
            Child = new TextBlock
            {
                Text = Glyph, Style = (Style)Application.Current.Resources["Icon"], FontSize = 19,
                Foreground = (Brush)Application.Current.Resources["Text"], HorizontalAlignment = HorizontalAlignment.Center,
            },
        };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = Title, Style = (Style)Application.Current.Resources["H1"] });
        if (!string.IsNullOrEmpty(Subtitle))
            text.Children.Add(new TextBlock { Text = Subtitle, Style = (Style)Application.Current.Resources["Sub"], Margin = new Thickness(0, 3, 0, 0), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left });
        SetColumn(text, 1);
        Children.Add(tile);
        Children.Add(text);
    }
}
