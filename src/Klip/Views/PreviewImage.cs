using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Klip.Views;

/// <summary>A decoded picture and its width divided by its height.</summary>
internal sealed record PreviewImage(ImageSource Source, double Ratio)
{
    /// <returns>Null when Windows cannot read the file.</returns>
    /// <param name="width">Width to decode to, so large photos do not fill the memory.</param>
    public static async Task<PreviewImage?> LoadAsync(string file, int width)
    {
        try
        {
            using var stream = File.OpenRead(file).AsRandomAccessStream();
            if (Path.GetExtension(file).Equals(".svg", StringComparison.OrdinalIgnoreCase))
            {
                var svg = new SvgImageSource { RasterizePixelWidth = width };
                return await svg.SetSourceAsync(stream) == SvgImageSourceLoadStatus.Success ? new(svg, 1) : null;
            }
            var bitmap = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = width };
            await bitmap.SetSourceAsync(stream);
            return bitmap is { PixelWidth: > 0, PixelHeight: > 0 } ? new(bitmap, (double)bitmap.PixelWidth / bitmap.PixelHeight) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException) { return null; }
    }
}
