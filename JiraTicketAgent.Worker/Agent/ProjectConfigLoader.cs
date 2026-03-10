using JiraTicketAgent.Worker.Models;
using Microsoft.Extensions.Configuration;

namespace JiraTicketAgent.Worker.Config;

public class ProjectConfigLoader
{
    private readonly Dictionary<string, ProjectConfig> _configs;

    // Default configuration if the project is not in appsettings
    private static readonly ProjectConfig DefaultConfig = new(
        ProjectKey:          "DEFAULT",
        ProjectName:         "Unknown Project",
        RequiredFields:      ["description", "screenshot", "steps_to_reproduce", "environment"],
        CustomInstructions:  "Apply standard validation rules.",
        StatusIncomplete:    "Waiting for customer",
        StatusReady:         "In Progress"
    );

    public ProjectConfigLoader(IConfiguration configuration)
    {
        _configs = new Dictionary<string, ProjectConfig>(StringComparer.OrdinalIgnoreCase);

        var projects = configuration.GetSection("Projects").Get<List<ProjectConfigDto>>() ?? [];

        foreach (var dto in projects)
        {
            var config = new ProjectConfig(
                ProjectKey:         dto.ProjectKey,
                ProjectName:        dto.ProjectName,
                RequiredFields:     dto.RequiredFields,
                CustomInstructions: dto.CustomInstructions,
                StatusIncomplete:   dto.StatusIncomplete,
                StatusReady:        dto.StatusReady
            );
            _configs[dto.ProjectKey] = config;
        }
    }

    public ProjectConfig GetConfig(string projectKey)
    {
        if (_configs.TryGetValue(projectKey, out var config))
            return config;

        return DefaultConfig with { ProjectKey = projectKey };
    }

    public bool HasConfig(string projectKey) => _configs.ContainsKey(projectKey);

    private class ProjectConfigDto
    {
        public string ProjectKey         { get; set; } = "";
        public string ProjectName        { get; set; } = "";
        public List<string> RequiredFields { get; set; } = [];
        public string? CustomInstructions { get; set; }
        public string StatusIncomplete   { get; set; } = "Waiting for customer";
        public string StatusReady        { get; set; } = "In Progress";
    }
}
