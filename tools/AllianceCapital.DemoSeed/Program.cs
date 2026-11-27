using AllianceCapital.Demo;
using Microsoft.Data.Sqlite;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: DemoSeed <new-db-path>");
    return 1;
}
var path = Path.GetFullPath(args[0]);
if (File.Exists(path))
{
    Console.Error.WriteLine("Refusing to overwrite an existing file.");
    return 1;
}
Directory.CreateDirectory(Path.GetDirectoryName(path)!);
DemoSeed.Create(path);
SqliteConnection.ClearAllPools();
Console.WriteLine("Demo database generated and integrity verified.");
return 0;
