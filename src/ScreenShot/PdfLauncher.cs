using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;

namespace ScreenShot;

internal static class PdfLauncher
{
    internal static void Open(BitmapSource image, Action<ProcessStartInfo>? launch = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ScreenShot", "PdfPreviews"));
        foreach (var file in folder.EnumerateFiles("ScreenShot-*.pdf"))
        {
            if (file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1))
                TryDelete(file.FullName);
        }

        string path = Path.Combine(folder.FullName, $"ScreenShot-{Guid.NewGuid():N}.pdf");
        try
        {
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                ImageFile.WritePdf(image, output);
            var start = new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" };
            if (launch == null) Process.Start(start)?.Dispose();
            else launch(start);
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
