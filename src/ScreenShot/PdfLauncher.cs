using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;

namespace ScreenShot;

internal static class PdfLauncher
{
    private const string PreviewPrefix = "ScreenShot-";
    private const string PdfExtension = ".pdf";
    private const uint FileListDirectory = 0x00000001;
    private const uint FileReadAttributes = 0x00000080;
    private const uint DeleteAccess = 0x00010000;
    private const uint OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;
    private const int FileDispositionInfo = 4;

    internal static void Open(BitmapSource image, Action<ProcessStartInfo>? launch = null, string? tempRoot = null)
    {
        string appFolder = Path.Combine(tempRoot ?? Path.GetTempPath(), "ScreenShot");
        using var appDirectory = OpenDirectory(appFolder, create: true);
        string folder = Path.Combine(appFolder, "PdfPreviews");
        using var previewDirectory = OpenDirectory(folder, create: true);
        CleanupFolder(folder);
        string path = Path.Combine(folder, $"{PreviewPrefix}{Guid.NewGuid():N}{PdfExtension}");
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        try
        {
            using (output)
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

    internal static void Cleanup(string? tempRoot = null)
    {
        try
        {
            string appFolder = Path.Combine(tempRoot ?? Path.GetTempPath(), "ScreenShot");
            using var appDirectory = OpenDirectory(appFolder, create: false);
            string folder = Path.Combine(appFolder, "PdfPreviews");
            using var previewDirectory = OpenDirectory(folder, create: false);
            CleanupFolder(folder);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void CleanupFolder(string folder)
    {
        try
        {
            DateTime cutoff = DateTime.UtcNow.AddHours(-24);
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles($"{PreviewPrefix}*{PdfExtension}"))
            {
                if (file.Name.Length == PreviewPrefix.Length + 32 + PdfExtension.Length &&
                    file.Name.StartsWith(PreviewPrefix, StringComparison.Ordinal) &&
                    file.Name.EndsWith(PdfExtension, StringComparison.Ordinal) &&
                    Guid.TryParseExact(file.Name.AsSpan(PreviewPrefix.Length, 32), "N", out _))
                {
                    TryDeleteExpired(file, cutoff);
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static SafeFileHandle OpenDirectory(string path, bool create)
    {
        if (create)
            Directory.CreateDirectory(path);
        // Keep each directory in place while working with paths beneath it.
        var handle = CreateFileW(path, FileListDirectory | FileReadAttributes, FileShare.ReadWrite,
            IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        try
        {
            if (handle.IsInvalid)
                throw new IOException("Could not open the PDF preview folder.", new Win32Exception(Marshal.GetLastPInvokeError()));
            if ((File.GetAttributes(handle) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("The PDF preview folder is not a regular directory.");
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static void TryDeleteExpired(FileInfo file, DateTime cutoff)
    {
        try
        {
            if ((file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 || file.LastWriteTimeUtc >= cutoff)
                return;

            // Refuse active readers and writers, and delete through the same handle used for validation.
            using var handle = CreateFileW(file.FullName, FileReadAttributes | DeleteAccess, FileShare.None,
                IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
            if (handle.IsInvalid ||
                (File.GetAttributes(handle) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                File.GetLastWriteTimeUtc(handle) >= cutoff)
                return;

            byte deleteFile = 1;
            SetFileInformationByHandle(handle, FileDispositionInfo, ref deleteFile, sizeof(byte));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr securityAttributes,
        uint creationDisposition, uint flags, IntPtr templateFile);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int informationClass, ref byte deleteFile, uint bufferSize);
}
