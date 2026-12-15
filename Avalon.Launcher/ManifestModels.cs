namespace Avalon.Launcher;

public class ModpackManifest
{
    public string Modpack { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public List<ManifestFile> Files { get; set; } = new();
}

public class ManifestFile
{
    public string Path { get; set; } = string.Empty;

    public long Size { get; set; }

    public string Sha256 { get; set; } = string.Empty;
}
