using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Klip.Services;

/// <summary>Converts between clipboard bitmaps (DIB) and PNG.</summary>
internal static class ImageCodec
{
    public static async Task<(int Width, int Height)> MeasureAsync(byte[] image)
    {
        using var stream = await ToStreamAsync(image);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        return ((int)decoder.PixelWidth, (int)decoder.PixelHeight);
    }

    /// <summary>True for icons made only of near-black or near-white, which vanish on a window of the same color.</summary>
    public static async Task<(bool Dark, bool Light)> GetToneAsync(string file)
    {
        try
        {
            var data = await File.ReadAllBytesAsync(file);
            if (file.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) return (Core.ImageFile.IsDarkSvg(System.Text.Encoding.UTF8.GetString(data)), false);
            using var stream = await ToStreamAsync(data);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
                new BitmapTransform { ScaledWidth = 32, ScaledHeight = 32 }, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            return Core.ImageFile.Tone(pixels.DetachPixelData());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException) { return (false, false); }
    }

    public static async Task<byte[]> DibToPngAsync(byte[] dib)
    {
        using var input = await ToStreamAsync(DibToBmp(dib));
        var decoder = await BitmapDecoder.CreateAsync(input);
        // 32-bit DIBs usually leave the alpha byte at zero, so treat every pixel as opaque.
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
            new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        using var output = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, decoder.PixelWidth, decoder.PixelHeight, 96, 96, pixels.DetachPixelData());
        await encoder.FlushAsync();
        output.Seek(0);
        var png = new byte[output.Size];
        await output.ReadAsync(png.AsBuffer(), (uint)png.Length, InputStreamOptions.None);
        return png;
    }

    public static async Task<byte[]> PngToDibAsync(byte[] png)
    {
        using var stream = await ToStreamAsync(png);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
            new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return PixelsToDib(data.DetachPixelData(), (int)decoder.PixelWidth, (int)decoder.PixelHeight);
    }

    /// <summary>Wraps a DIB in the 14-byte file header that turns it into a .bmp.</summary>
    internal static byte[] DibToBmp(byte[] dib)
    {
        var headerSize = BitConverter.ToInt32(dib, 0);
        var bitCount = BitConverter.ToInt16(dib, 14);
        var compression = BitConverter.ToInt32(dib, 16);
        var colorsUsed = BitConverter.ToInt32(dib, 32);
        var palette = colorsUsed > 0 ? colorsUsed : bitCount <= 8 ? 1 << bitCount : 0;
        var masks = headerSize == 40 ? compression switch { 3 => 12, 6 => 16, _ => 0 } : 0;
        var bmp = new byte[14 + dib.Length];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BitConverter.TryWriteBytes(bmp.AsSpan(2), bmp.Length);
        BitConverter.TryWriteBytes(bmp.AsSpan(10), 14 + headerSize + masks + palette * 4);
        dib.CopyTo(bmp, 14);
        return bmp;
    }

    /// <summary>Top-down BGRA pixels to a bottom-up 32-bit DIB. Transparency is blended onto white for apps that ignore alpha.</summary>
    internal static byte[] PixelsToDib(byte[] bgra, int width, int height)
    {
        const int header = 40;
        var stride = width * 4;
        var dib = new byte[header + stride * height];
        BitConverter.TryWriteBytes(dib.AsSpan(0), header);
        BitConverter.TryWriteBytes(dib.AsSpan(4), width);
        BitConverter.TryWriteBytes(dib.AsSpan(8), height);
        BitConverter.TryWriteBytes(dib.AsSpan(12), (short)1);
        BitConverter.TryWriteBytes(dib.AsSpan(14), (short)32);
        BitConverter.TryWriteBytes(dib.AsSpan(20), stride * height);
        for (var y = 0; y < height; y++)
        {
            var from = y * stride;
            var to = header + (height - 1 - y) * stride;
            for (var x = 0; x < stride; x += 4)
            {
                int alpha = bgra[from + x + 3];
                for (var c = 0; c < 3; c++)
                    dib[to + x + c] = (byte)((bgra[from + x + c] * alpha + 255 * (255 - alpha) + 127) / 255);
                dib[to + x + 3] = 255;
            }
        }
        return dib;
    }

    private static async Task<InMemoryRandomAccessStream> ToStreamAsync(byte[] data)
    {
        var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(data.AsBuffer());
        stream.Seek(0);
        return stream;
    }
}
