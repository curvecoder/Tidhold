using Microsoft.Extensions.Options;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Blocking;

/// <summary>The block list must stay longer than the part of it that automatic bans may fill.</summary>
internal sealed class BlockListRoomCheck(IOptionsMonitor<AutoBanOptions> autoBan) : IDependentSettingsCheck<BlockListOptions>
{
    public string? FailureOf(BlockListOptions candidate) =>
        candidate.MaximumEntries > autoBan.CurrentValue.MaximumEntries
            ? null
            : $"The setting {BlockListOptions.SectionName}:MaximumEntries must be above {AutoBanOptions.SectionName}:MaximumEntries, which is {autoBan.CurrentValue.MaximumEntries}.";
}
