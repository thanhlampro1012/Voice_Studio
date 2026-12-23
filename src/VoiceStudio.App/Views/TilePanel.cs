using System.Windows;
using System.Windows.Controls;

namespace VoiceStudio.App.Views;

/// <summary>Xếp các ô bằng nhau, tự chọn số cột theo bề rộng để không bao giờ dư một khoảng trống lẻ bên phải.</summary>
public sealed class TilePanel : Panel
{
    public static readonly DependencyProperty MinTileProperty = DependencyProperty.Register(nameof(MinTile), typeof(double), typeof(TilePanel), new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register(nameof(TileHeight), typeof(double), typeof(TilePanel), new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(TilePanel), new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinTile { get => (double)GetValue(MinTileProperty); set => SetValue(MinTileProperty, value); }
    public double TileHeight { get => (double)GetValue(TileHeightProperty); set => SetValue(TileHeightProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    private (int Columns, double Width) Fit(double width)
    {
        if (double.IsInfinity(width) || width <= 0)
        {
            return (Math.Max(1, InternalChildren.Count), MinTile);
        }
        var columns = Math.Max(1, (int)((width + Gap) / (MinTile + Gap)));
        return (columns, (width - (Gap * (columns - 1))) / columns);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (columns, width) = Fit(availableSize.Width);
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(width, TileHeight));
        }
        var rows = (InternalChildren.Count + columns - 1) / columns;
        return new Size((width * columns) + (Gap * (columns - 1)), Math.Max(0, (rows * (TileHeight + Gap)) - Gap));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, width) = Fit(finalSize.Width);
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(new Rect(i % columns * (width + Gap), i / columns * (TileHeight + Gap), width, TileHeight));
        }
        return finalSize;
    }
}
