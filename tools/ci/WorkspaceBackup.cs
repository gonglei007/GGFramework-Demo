using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Collections.Generic;

namespace GGFramework {
    public static class WorkspaceBackup {
        static IEnumerable<string> Walk(string dir) {
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir)) {
                var attr=File.GetAttributes(entry);
                if ((attr & FileAttributes.ReparsePoint)!=0) throw new IOException("Unexpected link: "+entry);
                yield return entry;
                if ((attr & FileAttributes.Directory)!=0)
                    foreach (var nested in Walk(entry)) yield return nested;
            }
        }

        static bool Keep(string name, bool full) {
            if (full) return true;
            // Exclude only regenerable tools and caches from future runs.
            return !(name.StartsWith("bin/") || name.StartsWith("externals/") ||
                     name.StartsWith("work/_actions/") || name.StartsWith("work/_tool/") ||
                     name.Contains("/unity_project/Library/") || name.Contains("/.git/objects/"));
        }

        public static int CopyAndCompare(string dir, string path, bool full) {
            var state=new Dictionary<string,(long,long)>();
            using (var zip=ZipFile.Open(path,ZipArchiveMode.Create)) {
                foreach (var file in Walk(dir)) {
                    var name=Path.GetRelativePath(dir,file).Replace('\\','/');
                    if (Directory.Exists(file)) {
                        if (Keep(name+"/",full)) zip.CreateEntry(name+"/");
                        continue;
                    }
                    var f=new FileInfo(file);
                    state.Add(name,(f.Length,f.LastWriteTimeUtc.Ticks));
                    if (Keep(name,full)) zip.CreateEntryFromFile(file,name,CompressionLevel.Fastest);
                }
            }
            using (var zip=ZipFile.OpenRead(path)) {
                int count=0;
                foreach (var file in Walk(dir)) {
                    if (Directory.Exists(file)) continue;
                    var name=Path.GetRelativePath(dir,file).Replace('\\','/');
                    var f=new FileInfo(file);
                    if (!state.TryGetValue(name,out var prev) || prev!=(f.Length,f.LastWriteTimeUtc.Ticks))
                        throw new IOException("Workspace changed: "+name);
                    state.Remove(name);
                    if (!Keep(name,full)) continue;
                    var entry=zip.GetEntry(name);
                    if (entry==null || entry.Length!=f.Length) throw new IOException("Missing entry: "+name);
                    using (var a=File.OpenRead(file))
                    using (var b=entry.Open())
                        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(a),SHA256.HashData(b)))
                            throw new IOException("Hash mismatch: "+name);
                    count++;
                }
                if (count==0 || state.Count!=0) throw new IOException("Incomplete snapshot");
                return count;
            }
        }
    }
}
