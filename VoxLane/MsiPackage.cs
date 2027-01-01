using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace VoxLane;

// Read the installer database directly. This does not start installation, repair,
// run custom actions or register a product, even when called by the offline tests.
internal static class MsiPackage
{
    internal const string Family = "{FCA7C02C-0FB6-44E7-A2F1-4D8DF9778BD4}";
    internal const string Key = @"Software\CovERUshKA\Installer\VoxLane";
    internal static string ProductCode(Version v) =>
        "{9B2660A7-BDCB-4D9D-8752-9DC1" + $"{v.Major:X2}{v.Minor:X2}{v.Build:X4}" + "}";

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern uint MsiOpenDatabase(string name, IntPtr mode, out uint handle);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern uint MsiDatabaseOpenView(uint db, string query, out uint view);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll")]
    static extern uint MsiViewExecute(uint view, uint arguments);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll")]
    static extern uint MsiViewFetch(uint view, out uint record);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern uint MsiRecordGetString(uint record, uint field, StringBuilder value, ref uint capacity);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("msi.dll")]
    static extern uint MsiCloseHandle(uint handle);

    const uint EndOfRows = 259;

    static void Check(uint code)
    {
        if (code != 0) throw new InvalidDataException();
    }

    // Exactly one row must match, or none for an absent property.
    static void Expect(uint db, string sql, params string[] fields)
    {
        Check(MsiDatabaseOpenView(db, sql, out var view));
        uint row = 0, extra = 0;
        try
        {
            Check(MsiViewExecute(view, 0));
            var status = MsiViewFetch(view, out row);
            if (fields.Length == 0 && status == EndOfRows) return;
            if (fields.Length == 0 || status != 0) throw new InvalidDataException();
            for (int i = 0; i < fields.Length; i++)
            {
                var value = new StringBuilder(512);
                uint length = (uint)value.Capacity;
                Check(MsiRecordGetString(row, (uint)i + 1, value, ref length));
                if (value.ToString() != fields[i]) throw new InvalidDataException();
            }
            if (MsiViewFetch(view, out extra) != EndOfRows) throw new InvalidDataException();
        }
        finally
        {
            if (extra != 0) MsiCloseHandle(extra);
            if (row != 0) MsiCloseHandle(row);
            MsiCloseHandle(view);
        }
    }

    internal static void Verify(string path, Version version)
    {
        Check(MsiOpenDatabase(path, IntPtr.Zero, out var db)); // MSIDBOPEN_READONLY
        try
        {
            const string property = "SELECT `Value` FROM `Property` WHERE `Property`=";
            Expect(db, property + "'ProductName'", "VoxLane");
            Expect(db, property + "'Manufacturer'", "CovERUshKA");
            Expect(db, property + "'ProductVersion'", version.ToString(3));
            Expect(db, property + "'ProductCode'", ProductCode(version));
            Expect(db, property + "'UpgradeCode'", Family);
            Expect(db, property + "'ALLUSERS'");
            Expect(db, "SELECT `Name` FROM `_Tables` WHERE `Name`='CustomAction'");
            Expect(db, "SELECT `Directory_Parent`, `DefaultDir` FROM `Directory` WHERE `Directory`='AppPrograms'",
                "LocalAppDataFolder", "Programs");
            Expect(db, "SELECT `Directory_Parent`, `DefaultDir` FROM `Directory` WHERE `Directory`='AppFolder'",
                "AppPrograms", "VoxLane");
            Expect(db, "SELECT `File`, `FileName`, `Version` FROM `File`", "AppExe", "VoxLane.exe", version.ToString(3) + ".0");
            Expect(db, "SELECT `Cabinet` FROM `Media`", "#payload.cab");
            Expect(db, "SELECT `Name` FROM `_Streams` WHERE `Name`='payload.cab'", "payload.cab");
            Expect(db, "SELECT `Root`, `Key`, `Name`, `Value` FROM `Registry`", "1", Key, "ProductCode", "[ProductCode]");
        }
        finally { MsiCloseHandle(db); }
    }
}
