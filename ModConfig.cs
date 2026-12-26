namespace SharedProgress;

public record ModConfig
{
    public bool DebugLogging { get; set; } = true;
    public bool SyncLevelAndExperience { get; set; } = true;
    public bool SyncSkillProgress { get; set; } = true;
}
