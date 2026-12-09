using System;
using System.IO;
using GGFramework.Core;
using ICSharpCode.SharpZipLib.Core;
using ICSharpCode.SharpZipLib.Zip;
using UnityEngine;

// ToLua still exports this global type and its existing method names.
public static class ZipUtil
{
    public static int GetZipFileCount(string archiveFilenameIn, string password)
    {
        try
        {
            using (var stream = File.OpenRead(archiveFilenameIn))
            {
                var archive = new ZipFile(stream);
                try
                {
                    return (int)archive.Count;
                }
                finally
                {
                    archive.Close();
                }
            }
        }
        catch (Exception)
        {
            return 0;
        }
    }

    public static void FastExtractZipFile(string archiveFilenameIn, string password, string outFolder,
        Action<bool> onFinish = null, Action<int, int> onProcess = null)
    {
        bool succeeded = false;
        try
        {
            string root = GetExtractionRoot(outFolder);
            int count = ValidateArchive(archiveFilenameIn, root);
            int processed = 0;
            var events = new FastZipEvents
            {
                ProcessFile = (object sender, ScanEventArgs args) => onProcess?.Invoke(processed++, count)
            };
            var extractor = new FastZip(events)
            {
                Password = password,
                UseZip64 = UseZip64.On
            };
            extractor.ExtractZip(archiveFilenameIn, root, null);
            succeeded = true;
        }
        catch (Exception error)
        {
            Debug.LogException(error);
        }

        onFinish?.Invoke(succeeded);
    }

    // The historical Lua name is retained. The input is a ZIP archive.
    public static void ExtractGZipFile(string archiveFilenameIn, string password, string outFolder,
        Action<bool> onFinish = null, Action<int, int> onProcess = null)
    {
        if (!File.Exists(archiveFilenameIn))
        {
            onFinish?.Invoke(false);
            return;
        }

        bool succeeded = false;
        try
        {
            string root = GetExtractionRoot(outFolder);
            int count = ValidateArchive(archiveFilenameIn, root);
            Directory.CreateDirectory(root);
            using (var input = new ZipInputStream(File.OpenRead(archiveFilenameIn)))
            {
                if (!string.IsNullOrEmpty(password))
                {
                    input.Password = password;
                }

                int processed = 0;
                ZipEntry entry;
                while ((entry = input.GetNextEntry()) != null)
                {
                    string destination = ResolveEntryPath(root, entry.Name);
                    if (!entry.IsFile)
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    using (var output = File.Create(destination))
                    {
                        input.CopyTo(output);
                    }

                    onProcess?.Invoke(++processed, count);
                }
            }

            succeeded = true;
        }
        catch (Exception error)
        {
            Debug.LogException(error);
        }

        onFinish?.Invoke(succeeded);
    }

    public static void CopyTo(Stream src, Stream dest) => src.CopyTo(dest);

    public static byte[] Zip(string str) => GZipText.Compress(str);

    public static string Unzip(byte[] bytes) => GZipText.Decompress(bytes);

    public static string Unzip(string data) => GZipText.DecompressBase64(data);

    private static int ValidateArchive(string archivePath, string root)
    {
        using (var stream = File.OpenRead(archivePath))
        {
            var archive = new ZipFile(stream);
            try
            {
                foreach (ZipEntry entry in archive)
                {
                    ResolveEntryPath(root, entry.Name);
                }

                return (int)archive.Count;
            }
            finally
            {
                archive.Close();
            }
        }
    }

    private static string GetExtractionRoot(string directory)
    {
        return Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
    }

    private static string ResolveEntryPath(string root, string entryName)
    {
        string relativePath = entryName.Replace('\\', '/');
        if (string.IsNullOrEmpty(relativePath) || relativePath.StartsWith("/", StringComparison.Ordinal)
            || relativePath.IndexOf(':') >= 0)
        {
            throw new InvalidDataException("ZIP entry has an invalid path.");
        }

        string destination = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!destination.StartsWith(root, StringComparison.Ordinal) || destination == root)
        {
            throw new InvalidDataException("ZIP entry is outside the extraction directory.");
        }

        string current = root;
        foreach (string segment in destination.Substring(root.Length).Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidDataException("ZIP entry resolves through a filesystem link.");
                }
            }
            catch (FileNotFoundException)
            {
                break;
            }
            catch (DirectoryNotFoundException)
            {
                break;
            }
        }

        return destination;
    }
}
