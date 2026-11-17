using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotchPC.Platform.Shell;

namespace NotchPC.App.Infrastructure;

/// <summary>Loads Explorer thumbnails / icons off the UI thread and turns them into frozen WPF bitmaps.</summary>
internal static class ShellImageLoader
{
    public static async Task<BitmapSource?> LoadAsync(string path, int size, bool iconOnly = false)
    {
        var image = await Task.Run(() => ShellImages.Get(path, size, iconOnly)).ConfigureAwait(true);
        if (image is null)
        {
            return null;
        }

        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Pbgra32, null, image.Pixels, image.Stride);
        bitmap.Freeze();
        return bitmap;
    }
}
