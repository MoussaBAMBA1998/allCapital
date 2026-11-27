using System.Runtime.InteropServices;
using AllianceCapital.Demo;
using Microsoft.Data.Sqlite;
using Microsoft.Win32.SafeHandles;

namespace AllianceCapital.Desktop;

internal static class DemoProfile
{
    private const string DirectoryName = "AllianceCapital-V1-DOCUMENTS-TEST";
    private const string DatabaseName = "alliancecapital.db";
    private static readonly string[] DataNames = [DatabaseName, DatabaseName+"-wal", DatabaseName+"-shm", DatabaseName+"-journal", "documents"];

    public static string ResolveDirectory(string localAppData)
    {
        if (!Path.IsPathFullyQualified(localAppData))
            throw new IOException("Le dossier LocalAppData est introuvable.");
        return Path.Combine(Path.GetFullPath(localAppData),DirectoryName);
    }

    public static FileStream Acquire(string directory)
    {
        ValidateDirectory(directory);
        Directory.CreateDirectory(directory);
        ValidateDirectory(directory);
        var lockPath = Path.Combine(directory,".demo-instance.lock");
        CheckEntry(lockPath);
        return new FileStream(lockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }

    public static bool HasDatabase(string directory)
    {
        ValidateDirectory(directory);
        string database = Path.Combine(directory,DatabaseName);
        CheckEntry(database);
        return File.Exists(database);
    }

    public static string Prepare(string directory,bool reset,bool seed = true)
    {
        ValidateDirectory(directory);
        foreach (var name in DataNames) CheckEntry(Path.Combine(directory,name));
        var documents = Path.Combine(directory,"documents");
        if (Directory.Exists(documents))
            foreach (var entry in Directory.EnumerateFileSystemEntries(documents))
                CheckEntry(entry);
        var database = Path.Combine(directory,DatabaseName);
        if (File.Exists(database) && !reset) return database;

        // Stage a complete database before changing the active test profile.
        var stage = Path.Combine(directory,$".seed-{Guid.NewGuid():N}.db");
        if (seed) DemoSeed.Create(stage);
        else
        {
            using (File.Open(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { }
            new AllianceCapital.Infrastructure.Persistence.Database(stage).Initialize();
        }
        SqliteConnection.ClearAllPools();
        var moved = new List<(string Original,string Archived)>();
        try
        {
            string archive = Path.Combine(directory,$"archive-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
            foreach (var name in DataNames)
            {
                var original = Path.Combine(directory,name);
                if (!File.Exists(original) && !Directory.Exists(original)) continue;
                Directory.CreateDirectory(archive);
                var archived = Path.Combine(archive,name);
                Move(original,archived);
                moved.Add((original,archived));
            }
            File.Move(stage,database);
        }
        catch
        {
            foreach (var (original,archived) in moved.AsEnumerable().Reverse())
                Move(archived,original);
            throw;
        }
        return database;
    }

    private static void Move(string source,string destination)
    {
        if (Directory.Exists(source)) Directory.Move(source,destination);
        else File.Move(source,destination);
    }

    private static void ValidateDirectory(string directory)
    {
        if (!Path.IsPathFullyQualified(directory) ||
            !string.Equals(Path.GetFileName(directory),DirectoryName,StringComparison.Ordinal))
            throw new IOException("Le mode TEST exige son propre dossier.");
        CheckEntry(directory);
    }

    private static void CheckEntry(string path)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Le mode TEST refuse les liens et points de jonction.");
        if (!OperatingSystem.IsWindows() || (attributes & FileAttributes.Directory) != 0) return;

        // Request metadata only. Never open SQLite on a hard link to another file.
        using var handle = CreateFileW(path,0,FileShare.ReadWrite | FileShare.Delete,IntPtr.Zero,FileMode.Open,0,IntPtr.Zero);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle,out var info) || info.LinkCount != 1)
            throw new IOException("Le mode TEST exige des fichiers sans alias.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes, CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
        public uint Volume, SizeHigh, SizeLow, LinkCount, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern SafeFileHandle CreateFileW(string path,uint access,FileShare share,
        IntPtr security,FileMode creation,uint flags,IntPtr template);

    [DllImport("kernel32.dll", ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle,out FileInformation info);
}
