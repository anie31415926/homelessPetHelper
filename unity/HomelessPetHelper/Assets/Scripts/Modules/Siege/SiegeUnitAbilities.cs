namespace HomelessPetHelper.Modules.Siege
{
    /// <summary>Legacy DTO validation. Runtime behavior execution lives in SiegeUnitBehaviors.</summary>
    internal static class SiegeUnitAbilities
    {
        internal static bool Valid(SiegeCatalogData.UnitDto unit)
        {
            if (unit.ability == "interfere")
                return unit.abilityCharges == 1 && unit.abilityPeriodMs > 0
                    && unit.abilityCooldownMs > unit.abilityPeriodMs;
            if (unit.ability == "impact")
                return unit.abilityCharges == 1 && SiegeCatalog.Finite(unit.abilityPower) && unit.abilityPower > 0;
            if (unit.ability == "mend")
                return unit.abilityCharges > 0 && unit.abilityPeriodMs > 0 && unit.abilityRadius > 0
                    && SiegeCatalog.Finite(unit.abilityPower) && unit.abilityPower > 0;
            if (unit.ability == SiegeUnitBehaviorSet.Thrust)
                return unit.abilityCharges == 0 && unit.skillHits >= 2 && unit.skillIntervalMs > 0
                    && unit.skillCooldownMs > 0 && unit.skillRange > 0 && unit.skillLeadMs >= 0
                    && SiegeCatalog.Finite(unit.skillDamage) && unit.skillDamage > 0;
            if (unit.ability == SiegeUnitBehaviorSet.Warp)
                return unit.abilityCharges == 0 && unit.skillCooldownMs > 0
                    && unit.skillRange > 0 && unit.skillDistance > 0;
            return unit.abilityCharges == 0;
        }
    }
}
