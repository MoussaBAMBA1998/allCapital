using System.Runtime.InteropServices;
using AllianceCapital.Desktop;
using AllianceCapital.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace AllianceCapital.Infrastructure.Tests;

public sealed class DemoProfileTests : IDisposable
{
    private readonly string _localAppData = Path.Combine(Path.GetTempPath(),"ac-demo-"+Guid.NewGuid().ToString("N"));

    [Fact]
    public void StartupAndResetSeedOnlyTheTestProfileAndPreserveItsPreviousData()
    {
        string normal = Path.Combine(_localAppData,"AllianceCapital","alliancecapital.db");
        new Database(normal).Initialize();
        SqliteConnection.ClearAllPools();
        byte[] original = File.ReadAllBytes(normal);
        string testDirectory = DemoProfile.ResolveDirectory(_localAppData);
        Assert.Equal(Path.Combine(_localAppData,"AllianceCapital-V1-DOCUMENTS-TEST"),testDirectory);
        Assert.Throws<IOException>(()=>DemoProfile.Prepare(Path.GetDirectoryName(normal)!,false));

        // Sharing the normal file exclusively makes any accidental Windows SQLite open fail.
        using (File.Open(normal,FileMode.Open,FileAccess.Read,FileShare.None))
        using (DemoProfile.Acquire(testDirectory))
        {
            Assert.Throws<IOException>(()=>DemoProfile.Acquire(testDirectory));
            string testPath = DemoProfile.Prepare(testDirectory,false);
            Assert.Equal(Path.Combine(testDirectory,"alliancecapital.db"),testPath);
            var test = new Database(testPath);
            Assert.True(test.VerifyIntegrity());
            using (var db = test.Open())
            using (var command = db.CreateCommand())
            {
                command.CommandText = "PRAGMA user_version";
                Assert.Equal(7L,command.ExecuteScalar());
                command.CommandText = "SELECT count(*) FROM accounts";
                Assert.Equal(2L,command.ExecuteScalar());
                command.CommandText = "SELECT count(*) FROM clients WHERE home_photo IS NOT NULL";
                Assert.Equal(2L,command.ExecuteScalar());
                command.CommandText = "SELECT count(*) FROM contracts WHERE kind IN ('Credit','Installment')";
                Assert.Equal(2L,command.ExecuteScalar());
                command.CommandText = "UPDATE clients SET first_name='FictifModifié' WHERE id=1";
                command.ExecuteNonQuery();
            }
            Assert.Equal(testPath,DemoProfile.Prepare(testDirectory,false));
            Assert.Equal("FictifModifié",FirstName(testPath));

            string documents = Path.Combine(testDirectory,"documents");
            Directory.CreateDirectory(documents);
            File.WriteAllText(Path.Combine(documents,"fictif.txt"),"document de test");
            Assert.Equal(testPath,DemoProfile.Prepare(testDirectory,true));
            Assert.Equal("Awa",FirstName(testPath));
            string archived = Assert.Single(Directory.GetDirectories(testDirectory,"archive-*"));
            Assert.Equal("FictifModifié",FirstName(Path.Combine(archived,"alliancecapital.db")));
            Assert.Equal("document de test",File.ReadAllText(Path.Combine(archived,"documents","fictif.txt")));
        }
        Assert.Equal(original,File.ReadAllBytes(normal));
    }

    [Fact]
    public void CustomTestProfileStartsWithoutAccountsAndArchivesThePreviousProfile()
    {
        string directory = DemoProfile.ResolveDirectory(_localAppData);
        using var lease = DemoProfile.Acquire(directory);
        Assert.False(DemoProfile.HasDatabase(directory));
        DemoProfile.Prepare(directory,false);
        Assert.True(DemoProfile.HasDatabase(directory));
        string path = DemoProfile.Prepare(directory,true,seed:false);
        Assert.Single(Directory.GetDirectories(directory,"archive-*"));
        var database = new Database(path);
        Assert.True(database.VerifyIntegrity());
        Assert.False(new AllianceCapital.Infrastructure.Security.AccountService(database).IsInitialized());
        using var db = database.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT (SELECT count(*) FROM accounts) + (SELECT count(*) FROM clients)";
        Assert.Equal(0L,command.ExecuteScalar());
    }

    [Fact]
    public void SymlinkedTestDirectoryOrDatabaseIsRefused()
    {
        if (OperatingSystem.IsWindows()) return; // Symlink creation requires Windows developer mode or privileges.
        string normal = Path.Combine(_localAppData,"AllianceCapital","alliancecapital.db");
        new Database(normal).Initialize();
        var testDirectory = DemoProfile.ResolveDirectory(_localAppData);
        Directory.CreateSymbolicLink(testDirectory,Path.GetDirectoryName(normal)!);
        Assert.Throws<IOException>(()=>DemoProfile.Acquire(testDirectory));
        Directory.Delete(testDirectory);
        using var lease = DemoProfile.Acquire(testDirectory);
        File.CreateSymbolicLink(Path.Combine(testDirectory,"alliancecapital.db"),normal);
        Assert.Throws<IOException>(()=>DemoProfile.Prepare(testDirectory,false));
        Assert.Throws<IOException>(()=>DemoProfile.Prepare(testDirectory,true));
    }

    [WindowsFact]
    public void HardLinkedDatabaseIsRefusedBeforeSqliteOpensIt()
    {
        string normal = Path.Combine(_localAppData,"AllianceCapital","alliancecapital.db");
        new Database(normal).Initialize();
        SqliteConnection.ClearAllPools();
        var testDirectory = DemoProfile.ResolveDirectory(_localAppData);
        using var lease = DemoProfile.Acquire(testDirectory);
        Assert.True(CreateHardLinkW(Path.Combine(testDirectory,"alliancecapital.db"),normal,IntPtr.Zero));
        Assert.Throws<IOException>(()=>DemoProfile.Prepare(testDirectory,false));
        Assert.Throws<IOException>(()=>DemoProfile.Prepare(testDirectory,true));
    }

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string newPath,string existingPath,IntPtr security);

    private static string FirstName(string path)
    {
        using var db = new Database(path).Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT first_name FROM clients WHERE id=1";
        return (string)command.ExecuteScalar()!;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_localAppData)) Directory.Delete(_localAppData,true);
    }
}
