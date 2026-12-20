namespace KiemTam.Core.Data;

public sealed class KiemTamPaths
{
    public string DataDirectory { get; }
    public string DatabasePath { get; }
    public string BackupDirectory { get; }

    public KiemTamPaths(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
            throw new ArgumentException("Thư mục dữ liệu không được để trống.", nameof(dataDirectory));

        DataDirectory = Path.GetFullPath(dataDirectory);
        DatabasePath = Path.Combine(DataDirectory, "kiem-tam.db");
        BackupDirectory = Path.Combine(DataDirectory, "backups");
    }

    public static KiemTamPaths ResolveDefault()
    {
        var envOverride = Environment.GetEnvironmentVariable("KIEMTAM_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(envOverride))
            return new KiemTamPaths(envOverride);

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new KiemTamPaths(Path.Combine(localAppData, "KiemTam"));
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(BackupDirectory);
    }
}
