using System.Collections.Generic;
using SemanticVersioning;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Com.Meowcat.GunPocket.Server;

public sealed record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.meowcat.gunpocket";
    public string Name { get; init; } = "GunPocket";
    public string Author { get; init; } = "Meowcat";
    public SemanticVersioning.Version Version { get; init; } = new("0.1.5");
    public SemanticVersioning.Range SptVersion { get; init; } = new(">=4.1.0 <4.2.0");
    public string License { get; init; } = "MIT";
    public string? Url { get; init; } = null;
    public List<string>? Contributors { get; init; } = new();
    public List<string>? Incompatibilities { get; init; } = new();
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; } = new();
    public bool HasPrepatcher { get; init; } = false;
}
