using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Quotation.Desktop.Controls;

/// <summary>
/// Round 44 (PI-1): a product's small rounded picture. A product without a picture shows NOTHING: the control is hidden
/// and takes no room (no empty box, no icon). Pictures are loaded once from the server and kept in memory.
/// </summary>
public sealed class ProductThumb : Border
{
    public static readonly StyledProperty<int?> ProductIdProperty = AvaloniaProperty.Register<ProductThumb, int?>(nameof(ProductId));
    /// <summary>From the search result: false = no picture (nothing is asked from the server); null = not known, ask.</summary>
    public static readonly StyledProperty<bool?> HasPictureProperty = AvaloniaProperty.Register<ProductThumb, bool?>(nameof(HasPicture));
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<ProductThumb, double>(nameof(Size), 42);

    public int? ProductId { get => GetValue(ProductIdProperty); set => SetValue(ProductIdProperty, value); }
    public bool? HasPicture { get => GetValue(HasPictureProperty); set => SetValue(HasPictureProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>Set by the app after signing in: reads a product's picture (null = none).</summary>
    public static Func<int, Task<byte[]?>>? Loader { get; set; }
    private static readonly ConcurrentDictionary<int, Task<Bitmap?>> Cache = new();

    /// <summary>Forget a product's picture (after it was changed or removed).</summary>
    public static void Forget(int productId) => Cache.TryRemove(productId, out _);
    public static void ForgetAll() => Cache.Clear();

    private readonly Image _image = new() { Stretch = Stretch.Uniform };

    public ProductThumb()
    {
        IsVisible = false;
        CornerRadius = new CornerRadius(8);
        ClipToBounds = true;
        Background = Brushes.White;
        VerticalAlignment = VerticalAlignment.Center;
        Child = _image;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SizeProperty)
        {
            Width = Height = Size;
        }
        if (change.Property == ProductIdProperty || change.Property == HasPictureProperty) _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        Width = Height = Size;
        var id = ProductId;
        if (id is null || HasPicture == false || Loader is not { } loader)
        {
            IsVisible = false;
            _image.Source = null;
            return;
        }
        var bitmap = await Cache.GetOrAdd(id.Value, async key =>
        {
            try
            {
                var bytes = await loader(key);
                return bytes is { Length: > 0 } ? new Bitmap(new MemoryStream(bytes)) : null;
            }
            catch (Exception)
            {
                return null;
            }
        });
        if (ProductId != id) return; // the row shows another product by now
        void Apply()
        {
            _image.Source = bitmap;
            IsVisible = bitmap is not null;
        }
        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }
}
