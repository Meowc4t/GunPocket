using System.Reflection;
using System.Text.Json;
using Path = System.IO.Path;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Com.Meowcat.GunPocket.Server;

public sealed class GunPocketServerConfig
{
    public bool EnableExtraPockets { get; set; } = false;
}

[Injectable(TypePriority = OnLoadOrder.Preload + 1)]
public sealed class GunPocketPreload(TemplateTable templateTable, ISptLogger<GunPocketPreload> logger) : IOnLoad
{
    public const string GunPocketSlotId = "GunPocket";
    public const string ExtraPocketGridId = "GunPocket_Extra";

    private static readonly MongoId DefaultInventoryId = new("55d7217a4bdc2d86028b456d");
    private static readonly MongoId[] PlayerPocketsTemplateIds =
    [
        new("627a4e6b255f7527fb05a0f6"), // Standard PMC Pockets
        new("65e080be269cbd5c5005e529")  // Unheard Edition PMC Pockets
    ];

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        GunPocketServerConfig config = LoadOrCreateConfig();

        if (!templateTable.Items.TryGetValue(DefaultInventoryId, out TemplateItem? defaultInv) ||
            defaultInv.Properties?.Slots is null)
        {
            logger.Error("[GunPocket] Default Inventory template not found.");
            return Task.CompletedTask;
        }

        Slot? secondarySlot = defaultInv.Properties.Slots
            .FirstOrDefault(s => string.Equals(s.Name, "SecondPrimaryWeapon", StringComparison.OrdinalIgnoreCase));
        Slot? holsterSlot = defaultInv.Properties.Slots
            .FirstOrDefault(s => string.Equals(s.Name, "Holster", StringComparison.OrdinalIgnoreCase));

        if (secondarySlot?.Properties?.Filters is null)
        {
            logger.Error("[GunPocket] SecondPrimaryWeapon slot filters not found.");
            return Task.CompletedTask;
        }

        HashSet<MongoId> mergedAllowed = new();
        foreach (SlotFilter filter in secondarySlot.Properties.Filters)
        {
            if (filter.Filter is not null) mergedAllowed.UnionWith(filter.Filter);
        }
        if (holsterSlot?.Properties?.Filters is not null)
        {
            foreach (SlotFilter filter in holsterSlot.Properties.Filters)
            {
                if (filter.Filter is not null) mergedAllowed.UnionWith(filter.Filter);
            }
        }

        int updatedCount = 0;
        foreach (MongoId pocketsId in PlayerPocketsTemplateIds)
        {
            if (!templateTable.Items.TryGetValue(pocketsId, out TemplateItem? pocketsTemplate) ||
                pocketsTemplate.Properties?.Slots is null)
            {
                logger.Warning($"[GunPocket] Pockets template {pocketsId} not found.");
                continue;
            }

            List<Slot> slots = pocketsTemplate.Properties.Slots.ToList();
            if (!slots.Any(s => string.Equals(s.Name, GunPocketSlotId, StringComparison.OrdinalIgnoreCase)))
            {
                Slot gunPocketSlot = secondarySlot with
                {
                    Name = GunPocketSlotId,
                    Id = new MongoId(),
                    Parent = pocketsId,
                    Required = false,
                    MergeSlotWithChildren = false,
                    Prototype = null,
                    Properties = new SlotProperties
                    {
                        Filters =
                        [
                            new SlotFilter { Filter = mergedAllowed }
                        ]
                    }
                };

                slots.Add(gunPocketSlot);
                pocketsTemplate.Properties.Slots = slots;
                updatedCount++;
                logger.Info($"[GunPocket] Added {GunPocketSlotId} ({mergedAllowed.Count} allowed weapon IDs) to Pockets {pocketsId}.");
            }

            if (config.EnableExtraPockets)
            {
                ApplyExtraPocketGrid(pocketsTemplate, pocketsId);
            }
        }

        logger.Info($"[GunPocket] Server initialization complete ({updatedCount} template(s) updated, EnableExtraPockets={config.EnableExtraPockets}).");
        return Task.CompletedTask;
    }

    private void ApplyExtraPocketGrid(TemplateItem pocketsTemplate, MongoId pocketsId)
    {
        if (pocketsTemplate.Properties?.Grids is null || !pocketsTemplate.Properties.Grids.Any()) return;

        List<Grid> grids = pocketsTemplate.Properties.Grids.ToList();
        if (grids.Any(g => string.Equals(g.Name, ExtraPocketGridId, StringComparison.OrdinalIgnoreCase)))
            return;

        Grid templateGrid = grids.First();
        if (templateGrid.Properties is null) return;

        Grid extraGrid = templateGrid with
        {
            Name = ExtraPocketGridId,
            Id = new MongoId(),
            Parent = pocketsId,
            Prototype = null,
            Properties = templateGrid.Properties with
            {
                CellsH = 3,
                CellsV = 2
            }
        };

        grids.Add(extraGrid);
        pocketsTemplate.Properties.Grids = grids;
        logger.Info($"[GunPocket] Added 3x2 {ExtraPocketGridId} grid to Pockets {pocketsId}.");
    }

    private GunPocketServerConfig LoadOrCreateConfig()
    {
        try
        {
            string modDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;
            string configDir = Path.Combine(modDir, "config");
            string configPath = Path.Combine(configDir, "config.json");

            if (!File.Exists(configPath))
            {
                Directory.CreateDirectory(configDir);
                var defaultConfig = new GunPocketServerConfig();
                string json = JsonSerializer.Serialize(defaultConfig, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(configPath, json);
                return defaultConfig;
            }

            string raw = File.ReadAllText(configPath);
            return JsonSerializer.Deserialize<GunPocketServerConfig>(raw, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? new GunPocketServerConfig();
        }
        catch (Exception ex)
        {
            logger.Warning($"[GunPocket] Failed to load config.json, using defaults: {ex.Message}");
            return new GunPocketServerConfig();
        }
    }
}
