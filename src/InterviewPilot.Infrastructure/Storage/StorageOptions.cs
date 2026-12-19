namespace InterviewPilot.Infrastructure.Storage;

/// <summary>Where the app keeps the learner's books and saved answers ("Storage" in appsettings.json).</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    /// <summary>Empty = %LocalAppData%/InterviewPilot.</summary>
    public string? DataFolder { get; set; }

    internal string ResolveDataFolder() =>
        string.IsNullOrWhiteSpace(DataFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InterviewPilot")
            : DataFolder;
}
