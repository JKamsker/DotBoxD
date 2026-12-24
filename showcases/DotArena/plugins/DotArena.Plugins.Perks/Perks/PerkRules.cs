using DotArena.Contracts.Hooks;

namespace DotArena.Plugins.Perks.Perks;

/// <summary>
/// Every perk rule is an ordinary C# lambda chain. The DotBoxD analyzer lowers each <c>Where</c> and
/// <c>Register</c> to verified IR at build time; at <c>StartAsync</c> the IR ships to the host, which validates
/// it, budgets it with fuel, and runs it in-process beside the game state on every combat / stat refresh. No
/// plugin code runs in the host, and the per-combat decision never crosses the process boundary.
/// <para>Each handler filters on its own perk id. The host fires the hook once per equipped perk and composes
/// the answers itself (summed, then clamped), so a perk can neither see nor override another perk.</para>
/// </summary>
internal static class PerkRules
{
    public static void Register(PerksPluginHookRegistry hooks)
    {
        ArgumentNullException.ThrowIfNull(hooks);
        RegisterStats(hooks);
        RegisterCombat(hooks);
    }

    private static void RegisterStats(PerksPluginHookRegistry hooks)
    {
        hooks.On<PerkStatsContext>()
            .Where(c => c.PerkId == "speedster")
            .Register(c => new PerkStatsResult { Success = true, SpeedPercent = 40, GrowthPercent = -25 }, priority: 10);

        hooks.On<PerkStatsContext>()
            .Where(c => c.PerkId == "rapid-strike")
            .Register(c => new PerkStatsResult { Success = true, CooldownPercent = -33 }, priority: 10);

        // Situational: the context says how long ago this dot last fought; 60 ticks = 3s at the default 20 Hz.
        hooks.On<PerkStatsContext>()
            .Where(c => c.PerkId == "adrenaline" && c.TicksSinceCombat < 60)
            .Register(c => new PerkStatsResult { Success = true, SpeedPercent = 30 }, priority: 10);
    }

    private static void RegisterCombat(PerksPluginHookRegistry hooks)
    {
        // Armor: as a defender that survives, take half of the default 20% damage.
        hooks.On<PerkCombatContext>()
            .Where(c => c.PerkId == "armor" && !c.IsAttacker && !c.AttackerWon)
            .Register(c => new PerkCombatResult { Success = true, DefenderDamagePoints = -10 }, priority: 10);

        // Piercing: as an attacker whose target survives, deal 10 more points of damage.
        hooks.On<PerkCombatContext>()
            .Where(c => c.PerkId == "piercing" && c.IsAttacker && !c.AttackerWon)
            .Register(c => new PerkCombatResult { Success = true, DefenderDamagePoints = 10 }, priority: 10);
    }
}
