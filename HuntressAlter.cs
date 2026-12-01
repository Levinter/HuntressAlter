using BepInEx;
using EntityStates.Huntress.HuntressWeapon;
using UnityEngine;

using ExamplePlugin;
using UnityEngine.AddressableAssets;
using RoR2;

namespace HuntressAlter
{
    [BepInPlugin(
        "com.levinter.HuntressAlter",
        "HuntressAlter",
        "1.0.0")]
    public class HuntressAlter : BaseUnityPlugin
    {
        private const int BaseArrowCount = 3;
        private const float AttackSpeedPerExtraArrow = 0.3f;

        public void Awake()
        {
            Log.Init(Logger);
            AddHooks();
        }

        private void AddHooks()
        {
            On.EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow.OnEnter += CustomFlurry;
        }

        private static void CustomFlurry(On.EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow.orig_OnEnter orig, FireFlurrySeekingArrow self)
        {
            orig(self);

            self.orbProcCoefficient = 1;

            int extraArrowCount = Mathf.FloorToInt((self.attackSpeedStat - 1) / AttackSpeedPerExtraArrow);

            if (extraArrowCount > 12)
            {
                extraArrowCount = 12;
            }

            self.maxArrowCount = BaseArrowCount + extraArrowCount;

            Log.Debug("Extra arrow: " + extraArrowCount);
        }
    }
}