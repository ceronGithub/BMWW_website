using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Slider_lapping;

/// <summary>
/// Pagbasa ng larawan: ang bytes ay binabasa sa background (kinokopya sa memory, hindi nakakandado ang file),
/// at ang pag-decode ay sa UI thread. Kapag pumalpak, ibinabalik ang dahilan para maipakita sa user.
/// </summary>
public static class ImageLoader
{
    public static (byte[]? Data, string Error) ReadBytes(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var ms = new MemoryStream();
            fs.CopyTo(ms);
            if (ms.Length == 0) return (null, "the file is empty (0 bytes)");
            return (ms.ToArray(), "");
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Image read " + path, ex);
            return (null, ex.Message);
        }
    }

    public static ImageSource? Decode(byte[] data, out string error)
    {
        try
        {
            using var ms = new MemoryStream(data);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            error = "";
            return bmp;
        }
        catch (Exception ex1)
        {
            try
            {
                using var ms = new MemoryStream(data);
                var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                frame.Freeze();
                error = "";
                return frame;
            }
            catch (Exception ex2)
            {
                error = ex1.Message + " / " + ex2.Message;
                return null;
            }
        }
    }
}
