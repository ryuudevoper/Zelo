using System.Windows;
using System.Windows.Controls;

namespace Zelo.Controls;

/// <summary>Cabeçalho de página: título e descrição (o ícone já está no menu).</summary>
public class PageHeader : Grid
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(PageHeader), new(null, (d, _) => ((PageHeader)d).Build()));
    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(PageHeader), new(null, (d, _) => ((PageHeader)d).Build()));

    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Subtitle { get => (string?)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }

    public PageHeader() => Margin = new Thickness(0, 0, 0, 20);

    void Build()
    {
        Children.Clear();
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = Title, Style = (Style)Application.Current.Resources["H1"] });
        if (!string.IsNullOrEmpty(Subtitle))
            text.Children.Add(new TextBlock { Text = Subtitle, Style = (Style)Application.Current.Resources["Sub"], Margin = new Thickness(0, 4, 0, 0), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left });
        Children.Add(text);
    }
}
