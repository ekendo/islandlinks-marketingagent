using System.Runtime.InteropServices;

namespace MarketingAgent.Api.Infrastructure;

internal static class SqliteProvider
{
    private static readonly Lazy<bool> Installed = new(() =>
    {
        if (OperatingSystem.IsLinux())
            NativeLibrary.SetDllImportResolver(typeof(SQLitePCL.SQLite3Provider_sqlite3).Assembly,
                (name, _, _) => name == "sqlite3" ? NativeLibrary.Load("libsqlite3.so.0") : IntPtr.Zero);
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_sqlite3());
        return true;
    });

    public static void Initialize() => _ = Installed.Value;
}
