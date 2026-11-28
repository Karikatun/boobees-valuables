using HarmonyLib;
using Photon.Pun;
using UnityEngine;

namespace BoobeesValuables
{
    internal static class CoopValue
    {
        private static readonly AccessTools.FieldRef<ValuableObject, float> CurrentField =
            AccessTools.FieldRefAccess<ValuableObject, float>("dollarValueCurrent");
        private static readonly AccessTools.FieldRef<ValuableObject, float> OriginalField =
            AccessTools.FieldRefAccess<ValuableObject, float>("dollarValueOriginal");
        private static readonly AccessTools.FieldRef<ValuableObject, bool> ReadyField =
            AccessTools.FieldRefAccess<ValuableObject, bool>("dollarValueSet");
        private static readonly AccessTools.FieldRef<ValuableObject, int> OverrideField =
            AccessTools.FieldRefAccess<ValuableObject, int>("dollarValueOverride");

        internal static bool Ready(ValuableObject value) => ReadyField(value);
        internal static float Current(ValuableObject value) => CurrentField(value);
        internal static float Original(ValuableObject value) => OriginalField(value);
        internal static void SetCurrent(ValuableObject value, float amount) => CurrentField(value) = Mathf.Max(0, amount);
        internal static void SetInitialOverride(ValuableObject value, int amount) => OverrideField(value) = amount;
        internal static void SetRange(ValuableObject value,float minimum,float maximum)
        {
            if(float.IsNaN(minimum) || float.IsInfinity(minimum) || float.IsNaN(maximum) || float.IsInfinity(maximum) || minimum<=0 || maximum<=minimum)
                throw new System.ArgumentOutOfRangeException(nameof(maximum),"A valuable needs a positive, non-fixed value range.");
            var preset=ScriptableObject.CreateInstance<Value>();
            preset.name="Boobees "+value.name+" value range";
            preset.valueMin=minimum;preset.valueMax=maximum;value.valuePreset=preset;
            // Zero selects the native random-range branch. Clear all inherited template state;
            // native host initialization rolls once and synchronizes the result to peers.
            OverrideField(value)=0;ReadyField(value)=false;CurrentField(value)=0;OriginalField(value)=0;
        }
        internal static void InitializePhoto(ValuableObject value)
        {
            OverrideField(value) = PhotoBudget.Price;
            value.DollarValueSetLogic();
        }
    }

    [HarmonyPatch(typeof(PhysGrabObjectImpactDetector), "BreakRPC")]
    internal static class CoopDamagePatch
    {
        private static void Prefix(PhysGrabObjectImpactDetector __instance, float __0, Vector3 __1, bool __3,
            out DamageState __state)
        {
            __state = default;
            if (!__3 || __0 <= 0 || !__instance.TryGetComponent(out CoopValuable item) ||
                !__instance.TryGetComponent(out ValuableObject value) || !CoopValue.Ready(value)) return;
            __state = new DamageState(item, value, CoopValue.Current(value), __1);
        }

        private static void Postfix(DamageState __state)
        {
            if (!__state.Item || !__state.Value) return;
            float after = CoopValue.Current(__state.Value);
            if (after < __state.Before)
                __state.Item.OnDurabilityLost(__state.Before, after, __state.Contact);
        }

        private readonly struct DamageState
        {
            internal readonly CoopValuable Item;
            internal readonly ValuableObject Value;
            internal readonly float Before;
            internal readonly Vector3 Contact;
            internal DamageState(CoopValuable item, ValuableObject value, float before, Vector3 contact)
            { Item = item; Value = value; Before = before; Contact = contact; }
        }
    }
}
