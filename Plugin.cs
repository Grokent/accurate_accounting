using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Game.ObjectInfoDataScripts;
using Game.ObjectInfoDataScripts.CustomFacilitiesAndModules;
using Game.UI;
using HarmonyLib;
using Manager;

namespace SolarExpanse.AccurateAccounting
{
    /// <summary>
    /// Corrects several problems in Solar Expanse's income accounting:
    ///
    /// 1. The upkeep tooltip prints the per-day IncomeSummary next to monthly
    ///    expenses and a monthly balance. The income lines are 30x too small.
    /// 2. Every communication-satellite facility pays the income of the whole
    ///    body's coverage, so separate facilities over one body double count.
    /// 3. The per-company cost calculation reads the *player's* research slot,
    ///    charging every AI company the player's research upkeep.
    /// 4. EconomySystem.LastCalcualteThreeMonthsCost is a single field written
    ///    inside the per-company loop, so the player's buy warning can use an
    ///    AI company's cost.
    /// 5. Daily income is added without registerProfit, so the end-game
    ///    "money earned" stat misses colonist and comm-sat income.
    ///
    /// Each fix can be disabled independently under [Fixes] in the config.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "jason.solarexpanse.accurateaccounting";
        public const string PluginName = "Accurate Accounting";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource Log;

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> FixUpkeepIncomeUnits;
        internal static ConfigEntry<bool> FixCommSatIncomeSharing;
        internal static ConfigEntry<bool> FixResearchCostPerCompany;
        internal static ConfigEntry<bool> FixPlayerBuyWarningCost;
        internal static ConfigEntry<bool> FixMoneyEarnedStat;
        internal static ConfigEntry<bool> Verbose;

        private void Awake()
        {
            Log = Logger;

            Enabled = Config.Bind(
                "General", "Enabled", true,
                "Enable the fixes. Each fix can also be disabled individually.");

            FixUpkeepIncomeUnits = Config.Bind(
                "Fixes", "UpkeepTooltipMonthlyIncome", true,
                "Scale the upkeep tooltip's income lines to a month so they match " +
                "the monthly balance and expenses.");

            FixCommSatIncomeSharing = Config.Bind(
                "Fixes", "CommSatIncomeSharing", true,
                "Split a body's communication-satellite income between the facilities " +
                "covering it instead of paying every facility the full amount.");

            FixResearchCostPerCompany = Config.Bind(
                "Fixes", "ResearchCostPerCompany", true,
                "Charge each company its own research upkeep instead of the player's.");

            FixPlayerBuyWarningCost = Config.Bind(
                "Fixes", "PlayerBuyWarningCost", true,
                "Use the player's own three-month cost for the buy-offer bankruptcy warning.");

            FixMoneyEarnedStat = Config.Bind(
                "Fixes", "MoneyEarnedIncludesIncome", true,
                "Count daily colonist and comm-sat income towards the end-game " +
                "'money earned' statistic.");

            Verbose = Config.Bind(
                "Debug", "Verbose", false,
                "Log extra detail while patching.");

            if (!Enabled.Value)
            {
                Log.LogInfo(PluginName + " loaded but disabled in the config.");
                return;
            }

            var harmony = new Harmony(PluginGuid);
            var applied = 0;
            var wanted = 0;

            if (FixUpkeepIncomeUnits.Value)
            {
                wanted++;
                if (Patch(harmony,
                        AccessTools.Method(typeof(UIManager), "UpdateUpkeepAndIncomeTooltip"),
                        "UIManager.UpdateUpkeepAndIncomeTooltip",
                        typeof(UpkeepIncomePatch), nameof(UpkeepIncomePatch.Prefix)))
                    applied++;
            }

            if (FixCommSatIncomeSharing.Value)
            {
                wanted++;
                if (Patch(harmony,
                        AccessTools.Method(typeof(CommSatFacility), "GetFinalIncomePerDay"),
                        "CommSatFacility.GetFinalIncomePerDay",
                        typeof(CommSatIncomePatch), postfix: nameof(CommSatIncomePatch.Postfix)))
                    applied++;
            }

            if (FixResearchCostPerCompany.Value)
            {
                wanted++;
                if (Patch(harmony,
                        AccessTools.Method(typeof(ObjectInfoManager),
                            "CalculateMaintenanceCostsAndIncomePerDay"),
                        "ObjectInfoManager.CalculateMaintenanceCostsAndIncomePerDay",
                        typeof(ResearchCostPatch),
                        transpiler: nameof(ResearchCostPatch.Transpiler)))
                    applied++;
            }

            if (FixPlayerBuyWarningCost.Value)
            {
                wanted++;
                if (Patch(harmony,
                        AccessTools.Method(typeof(EconomySystem), "OnEachDayChange"),
                        "EconomySystem.OnEachDayChange",
                        typeof(BuyWarningPatch), postfix: nameof(BuyWarningPatch.Postfix)))
                    applied++;
            }

            if (FixMoneyEarnedStat.Value)
            {
                wanted++;
                if (Patch(harmony,
                        AccessTools.Method(typeof(EconomySystem), "OnEachDayChange"),
                        "EconomySystem.OnEachDayChange",
                        typeof(MoneyEarnedPatch),
                        transpiler: nameof(MoneyEarnedPatch.Transpiler)))
                    applied++;
            }

            Log.LogInfo(PluginName + " " + PluginVersion + " loaded; " + applied +
                        " of " + wanted + " fix(es) applied.");
        }

        private static bool Patch(
            Harmony harmony,
            MethodInfo method,
            string label,
            Type patchType,
            string prefix = null,
            string postfix = null,
            string transpiler = null)
        {
            if (method == null)
            {
                Log.LogWarning("Income fix target not found: " + label);
                return false;
            }

            try
            {
                harmony.Patch(
                    method,
                    prefix: prefix == null ? null : new HarmonyMethod(patchType, prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(patchType, postfix),
                    transpiler: transpiler == null ? null : new HarmonyMethod(patchType, transpiler));
                if (Verbose.Value)
                    Log.LogInfo("Patched " + label + ".");
                return true;
            }
            catch (Exception e)
            {
                Log.LogError("Failed to patch " + label + ": " + e);
                return false;
            }
        }
    }

    /// <summary>
    /// The tooltip method reads UIManager._upkeepAndIncomeSummary, which holds a
    /// per-day IncomeSummary. Scale it to a month just for the tooltip; the
    /// stored summary is left alone so other consumers (e.g. the Statistics
    /// Menu mod) still see the game's original value.
    /// </summary>
    internal static class UpkeepIncomePatch
    {
        private static readonly FieldInfo SummaryField =
            AccessTools.Field(typeof(UIManager), "_upkeepAndIncomeSummary");

        private static readonly FieldInfo TooltipField =
            AccessTools.Field(typeof(UIManager), "upkeepTooltip");

        internal static void Prefix(UIManager __instance)
        {
            try
            {
                if (SummaryField == null)
                    return;

                // The original method early-returns without consuming the
                // summary when the tooltip object is unavailable. Scaling in
                // that case would scale the same summary again next time, so
                // leave it alone unless the original will actually display it.
                if (TooltipField != null && TooltipField.GetValue(__instance) == null)
                    return;

                var raw = SummaryField.GetValue(__instance);
                if (raw == null)
                    return;

                var summary = (UIManager.UpkeepAndIncomeSummary)raw;
                summary.sumIncomes = summary.sumIncomes * 30.0;
                SummaryField.SetValue(__instance, summary);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("Upkeep tooltip fix failed: " + e.Message);
            }
        }
    }

    /// <summary>
    /// Communication satellites are paid from the whole body's coverage, once
    /// per facility entry. Pay each facility its capacity share of that pool
    /// instead, so the sum over a body equals the vanilla single-facility value.
    /// </summary>
    internal static class CommSatIncomePatch
    {
        private static readonly MethodInfo GetTarget =
            AccessTools.Method(typeof(CommSatFacility), "GetCommSatTarget");

        internal static void Postfix(CommSatFacility __instance, ref IncomeSummary __result)
        {
            try
            {
                if (GetTarget == null || __instance == null)
                    return;

                var target = GetTarget.Invoke(__instance, null) as ObjectInfoData;
                if (target == null)
                    return;

                var own = __instance.CommunicationCapacity;
                var total = target.TotalCommunicationCapacity;
                if (own <= 0 || total <= 0)
                    return;

                var share = Math.Min(1.0, (double)own / total);
                if (share >= 0.999999)
                    return;

                if (Plugin.Verbose.Value)
                    Plugin.Log.LogInfo("Comm-sat income share for " + __instance.Name +
                                       ": " + own + "/" + total + " = " +
                                       share.ToString("0.###"));

                __result = __result * share;
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("Comm-sat income fix failed: " + e.Message);
            }
        }
    }

    /// <summary>
    /// Replaces GameManager.Player with the method's own company argument:
    ///
    ///   MonoBehaviourSingleton&lt;GameManager&gt;.Instance.Player.ResearchManager
    ///   -> company.ResearchManager
    /// </summary>
    internal static class ResearchCostPatch
    {
        internal static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();

            for (var i = 0; i + 1 < list.Count; i++)
            {
                if (!IsCall(list[i], "get_Instance") || !IsPlayerGetter(list[i + 1]))
                    continue;

                var replacement = new CodeInstruction(OpCodes.Ldarg_2);
                replacement.labels.AddRange(list[i].labels);
                replacement.blocks.AddRange(list[i].blocks);
                replacement.labels.AddRange(list[i + 1].labels);
                replacement.blocks.AddRange(list[i + 1].blocks);

                list[i] = replacement;
                list.RemoveAt(i + 1);

                if (Plugin.Verbose.Value)
                    Plugin.Log.LogInfo("Research cost fix applied.");
                return list;
            }

            Plugin.Log.LogWarning(
                "Research cost fix: expected get_Instance/get_Player pattern not found; " +
                "vanilla behaviour kept.");
            return list;
        }

        private static bool IsCall(CodeInstruction instruction, string name)
        {
            if (instruction.opcode != OpCodes.Call && instruction.opcode != OpCodes.Callvirt)
                return false;

            var method = instruction.operand as MethodInfo;
            return method != null && method.Name == name;
        }

        private static bool IsPlayerGetter(CodeInstruction instruction)
        {
            if (instruction.opcode != OpCodes.Call && instruction.opcode != OpCodes.Callvirt)
                return false;

            var method = instruction.operand as MethodInfo;
            return method != null &&
                   method.Name == "get_Player" &&
                   method.DeclaringType != null &&
                   method.DeclaringType.FullName == "Manager.GameManager";
        }
    }

    /// <summary>
    /// Recomputes EconomySystem.LastCalcualteThreeMonthsCost from the player's
    /// own daily cost after the per-company loop has finished.
    /// </summary>
    internal static class BuyWarningPatch
    {
        private static readonly FieldInfo LastCostField =
            AccessTools.Field(typeof(EconomySystem), "lastCalcualteThreeMonthsCost");

        private static readonly FieldInfo ConstCostField =
            AccessTools.Field(typeof(EconomySystem), "constCostsPerMonth");

        internal static void Postfix(double __0)
        {
            try
            {
                if (__0 <= 0.0 || LastCostField == null)
                    return;

                var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
                if (player == null || !player.enabled || player.Definition.SkipCosts)
                    return;

                var manager = ObjectInfoManager.Instance;
                var economy = MonoBehaviourSingleton<EconomySystem>.Instance;
                var time = TimeController.Instance;
                if (manager == null || economy == null || time == null)
                    return;

                var result = manager.CalculateMaintenanceCostsAndIncomePerDay(
                    1.0, player, updateTooltip: false, forceUpdate: true);

                var constPerDay = 0.0;
                if (ConstCostField != null)
                    constPerDay = Convert.ToDouble(ConstCostField.GetValue(economy)) / 30.0;

                var days = (time.CurrentTime.AddMonths(3) - time.CurrentTime).TotalDays;
                LastCostField.SetValue(economy, days * (result.Item1 + constPerDay));
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("Buy-warning cost fix failed: " + e.Message);
            }
        }
    }

    /// <summary>
    /// EconomySystem adds daily income with AddMoney(income) - the default
    /// registerProfit:false. Flip that one boolean so the end-game "money
    /// earned" statistic includes income.
    /// </summary>
    internal static class MoneyEarnedPatch
    {
        internal static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();

            for (var i = 1; i < list.Count; i++)
            {
                if (!IsAddMoney(list[i]))
                    continue;

                if (list[i - 1].opcode == OpCodes.Ldc_I4_0)
                {
                    var replacement = new CodeInstruction(OpCodes.Ldc_I4_1);
                    replacement.labels.AddRange(list[i - 1].labels);
                    replacement.blocks.AddRange(list[i - 1].blocks);
                    list[i - 1] = replacement;

                    if (Plugin.Verbose.Value)
                        Plugin.Log.LogInfo("Money-earned fix applied.");
                    return list;
                }

                if (list[i - 1].opcode == OpCodes.Ldc_I4 &&
                    list[i - 1].operand is int value && value == 0)
                {
                    var replacement = new CodeInstruction(OpCodes.Ldc_I4_1);
                    replacement.labels.AddRange(list[i - 1].labels);
                    replacement.blocks.AddRange(list[i - 1].blocks);
                    list[i - 1] = replacement;

                    if (Plugin.Verbose.Value)
                        Plugin.Log.LogInfo("Money-earned fix applied.");
                    return list;
                }
            }

            Plugin.Log.LogWarning(
                "Money-earned fix: AddMoney(..., false) call not found; " +
                "vanilla behaviour kept.");
            return list;
        }

        private static bool IsAddMoney(CodeInstruction instruction)
        {
            if (instruction.opcode != OpCodes.Call && instruction.opcode != OpCodes.Callvirt)
                return false;

            var method = instruction.operand as MethodInfo;
            return method != null &&
                   method.Name == "AddMoney" &&
                   method.DeclaringType != null &&
                   method.DeclaringType.FullName == "Game.CompanyScripts.MoneyController" &&
                   method.GetParameters().Length == 2;
        }
    }
}
