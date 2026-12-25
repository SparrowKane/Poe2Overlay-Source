namespace PerfectRolls;

/// <summary>
/// Which end of a roll is best for the player. A higher stored value is better except for the stats listed here: costs,
/// charges used, requirements, damage taken, harmful effects on the player and weakened enemy resistances. Picked by
/// hand from the stats that vary on uniques in <c>data/repoe/mods.json</c>; check it again when that data is updated.
/// Niche builds that want the other end are not considered.
/// </summary>
internal static class RollDirection
{
    private static readonly HashSet<string> LowerIsBetter = new(StringComparer.OrdinalIgnoreCase)
    {
        // Charges, costs, requirements and waiting.
        "charm_charges_used_+%", "flask_charges_used_+%", "local_charges_used_+%",
        "mana_cost_+%_per_200_mana_spent_recently", "minion_skill_mana_cost_+%", "raise_spectre_mana_cost_+%",
        "map_ritual_offered_and_defer_rewards_tribute_cost_+%", "skills_deal_you_x%_of_mana_cost_as_physical_damage",
        "local_attribute_requirements_+%", "global_item_attribute_requirements_+%", "local_strength_requirement_+",
        "unique_cooldown_modifier_ms", "curse_delay_+%", "melee_skill_detonation_time_+%",
        "gain_stack_of_disorderly_conduct_every_x_grenade_skills_used",
        "required_enemies_to_be_considered_surrounded_offset",

        // Stored the other way round from the tooltip: more negative means more reservation efficiency.
        "mana_reservation_efficiency_-2%_per_1", "herald_of_agony_mana_reservation_efficiency_-2%_per_1",
        "herald_of_ash_mana_reservation_efficiency_-2%_per_1", "herald_of_ice_mana_reservation_efficiency_-2%_per_1",
        "herald_of_purity_mana_reservation_efficiency_-2%_per_1", "herald_of_thunder_mana_reservation_efficiency_-2%_per_1",

        // Damage taken.
        "base_block_%_damage_taken", "chaos_damage_taken_+", "fire_damage_taken_+", "physical_damage_taken_+",
        "physical_damage_taken_+%", "base_physical_damage_over_time_taken_+%", "physical_attack_damage_taken_+",
        "physical_ranged_attack_damage_taken_+", "physical_damage_taken_+_vs_beasts",
        "physical_damage_taken_on_minion_death", "hand_wraps_damage_taken_+%_final_on_low_life",
        "hand_wraps_damage_taken_+%_final_while_cursed", "hit_damage_bypass_energy_shield_%_when_below_half_energy_shield",
        "hits_against_self_have_armour_break_physical_damage_%_dealt_as_armour_break",
        "life_degeneration_%_per_minute_not_in_grace",
        "self_physical_damage_on_skill_use_%_max_life_per_warcry_exerting_action",
        "extra_life_loss_+%_from_corrupted_blood",

        // Harmful effects on the player.
        "chance_to_be_inflicted_with_an_ailment_+%", "chance_to_curse_self_with_punishment_on_kill_%",
        "curse_effect_on_self_+%", "self_curse_duration_+%", "self_bleed_duration_+%", "self_poison_duration_+%",
        "chill_effectiveness_on_self_+%", "ignite_effect_on_self_+%", "shocked_effect_on_self_+%", "base_slow_potency_+%",
        "enemy_hit_critical_strike_chance_+%_against_self_while_chilled", "movement_speed_penalty_+%_while_performing_action",

        // Enemy resistances.
        "abyssal_wasting_cold_resistance_%", "abyssal_wasting_fire_resistance_%", "abyssal_wasting_lightning_resistance_%",
        "ignites_and_chill_apply_elemental_resistance_+",
    };

    /// <summary>The best value of a stat that can roll from <paramref name="low"/> to <paramref name="high"/>.</summary>
    public static int Best(string stat, int low, int high) => LowerIsBetter.Contains(stat) ? low : high;

    public static bool IsBest(string stat, int value, int low, int high) =>
        LowerIsBetter.Contains(stat) ? value <= low : value >= high;

    // A placeholder in the data that is not shown on the item.
    public static bool IsIgnored(string stat) => stat == "dummy_stat_display_nothing";
}
