using System.Text.Json;
using System.Text.Json.Serialization;

namespace BitEdit.Core.Persistence;

public sealed class ProjectStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public BitEditProject Load(string path)
    {
        using var stream = File.OpenRead(path);
        var project = JsonSerializer.Deserialize<BitEditProject>(stream, JsonOptions)
            ?? throw new InvalidDataException("Project file is empty.");

        if (project.Version != BitEditProject.CurrentVersion)
        {
            throw new InvalidDataException(
                $"Unsupported project version {project.Version}.");
        }

        return project with { Settings = project.Settings.Normalize() };
    }

    public void Save(string path, BitEditProject project)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = File.Create(path);
        JsonSerializer.Serialize(stream, project, JsonOptions);
    }
}
