using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dashboard;

/// <summary>Isang larawan ng machine (Master, Calibration, Trend) na nakuha sa server: bytes lang (binabasa sa background).</summary>
public class DashImage
{
    public string Caption { get; set; } = "";
    public string Path { get; set; } = "";
    public byte[]? Data { get; set; }
    public string Error { get; set; } = "";
}

/// <summary>Mga row na ipinapakita sa Images tab.</summary>
public class ImageItemVm
{
    public string Caption { get; set; } = "";
    public ImageSource? Source { get; set; }
    public string Note { get; set; } = "";
    public bool HasSource => Source != null;
    public bool HasNote => Note.Length > 0;
}

/// <summary>Mga caption ng larawan na ginagamit ng loader at ng Dashboard.</summary>
public static class ImgKeys
{
    public const string MasterChart = "Master chart";
    public const string CalibrationChart = "Calibration chart";
    public const string LatestTrend = "Trend (latest run)";
    public const string MasterTrend = "Master trend";
}

/// <summary>Trend tab: isang machine = latest trend (kaliwa) at master trend (kanan).</summary>
public class MachineImagesVm
{
    public string Title { get; set; } = "";
    public ImageItemVm LatestTrend { get; set; } = new() { Caption = ImgKeys.LatestTrend };
    public ImageItemVm MasterTrend { get; set; } = new() { Caption = ImgKeys.MasterTrend };
}

public static class DashImageLoader
{
    public static DashImage Read(string caption, string path)
    {
        var img = new DashImage { Caption = caption, Path = path };
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var ms = new MemoryStream();
            fs.CopyTo(ms);
            if (ms.Length == 0) img.Error = "the file is empty (0 bytes)";
            else img.Data = ms.ToArray();
        }
        catch (Exception ex)
        {
            DashLog.Error("Image read " + path, ex);
            img.Error = ex.Message;
        }
        return img;
    }

    /// <summary>Gawing ImageSource (sa UI thread). Kapag pumalpak, nasa error ang dahilan.</summary>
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
