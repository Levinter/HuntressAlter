using System;
using BepInEx;
using EntityStates;
using EntityStates.Huntress.HuntressWeapon;
using ExamplePlugin;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using R2API;
using RoR2;
using RoR2.Orbs;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace HuntressAlter
{
    [BepInDependency("com.RiskyLives.RiskyMod", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInPlugin("com.levinter.HuntressAlter", "HuntressAlter", "1.0.0")]
    public class HuntressAlter : BaseUnityPlugin
    {
        private const int BaseArrowCount = 3;
        private const float AttackSpeedPerExtraArrow = 0.3f;
        public const int strafeUseCount = 0;
        private static SkillDef swiftBowSkill;
        private static SkillDef longBowSkill;
        private static BuffDef swiftBowBuff;

        //private static bool RiskyModLoaded = false;

        public void Awake()
        {
            Log.Init(Logger);
            /*InitRiskyModCompatibility();*/
            PrimaryTokens();
            RegisterPrimaryLanguageTokens();
            CreateSwiftBowBuff();
            RegisterPassiveLanguageTokens();
            StartPassiveSkills();
            
            AddHooks();

            
        }

        /*private void InitRiskyModCompatibility()
        {
            if (BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.RiskyLives.RiskyMod"))
            {
                Log.Fatal("RiskyMod detected. Initializing compatibility.");
                RiskyModLoaded = true;
            }
        }*/

        private static void CreateSwiftBowBuff()
        {
            swiftBowBuff = ScriptableObject.CreateInstance<BuffDef>();
            swiftBowBuff.name = "SwiftBowBuff";
            swiftBowBuff.iconSprite = null;
            swiftBowBuff.buffColor = Color.white;
            swiftBowBuff.canStack = true;
            swiftBowBuff.isDebuff = false;
            swiftBowBuff.isHidden = true;

            ContentAddition.AddBuffDef(swiftBowBuff);
        }

        private static void PrimaryTokens()
        {
            HuntressTrackingSkillDef flurry = Addressables
                .LoadAssetAsync<HuntressTrackingSkillDef>("RoR2/Base/Huntress/FireFlurrySeekingArrow.asset")
                .WaitForCompletion();

            flurry.skillDescriptionToken = "HUNTRESSALTER_FLURRY_DESCRIPTION";
        }

        private static void RecalculateStatsAPI_GetStatCoefficients(CharacterBody sender, RecalculateStatsAPI.StatHookEventArgs args)
        {
            if (!sender ||
                sender.bodyIndex != RoR2Content.BodyPrefabs.HuntressBody.bodyIndex ||
                !IsSwiftBowEquipped(sender))
            {
                return;
            }

            if (sender.HasBuff(swiftBowBuff))
            {
                int stackCount = sender.GetBuffCount(swiftBowBuff);

                if (stackCount > 10)
                {
                    stackCount = 10;
                }

                args.attackSpeedMultAdd += 0.05f * stackCount;
            }
        }

        private static void CharacterBody_RecalculateStats(On.RoR2.CharacterBody.orig_RecalculateStats orig, CharacterBody self)
        {
            orig(self);

            if (!self ||
                self.bodyIndex != RoR2Content.BodyPrefabs.HuntressBody.bodyIndex ||
                (!IsSwiftBowEquipped(self) && !IsLongBowEquipped(self)))
            {
                return;
            }

            if (IsSwiftBowEquipped(self))
            {
                float bonusCritChance = Mathf.Max(0f, self.crit - 1f);
                self.crit -= bonusCritChance;
                self.attackSpeed += bonusCritChance / 100f;

                //Log.Debug($"Converted {bonusCritChance}% bonus crit into attack speed. Crit: {self.crit}%, attack speed: {self.attackSpeed}.");
            }
            else if (IsLongBowEquipped(self))
            {
                float bonusAttackSpeed = Mathf.Max(0f, self.attackSpeed - 1f);
                self.attackSpeed -= bonusAttackSpeed;
                self.crit += bonusAttackSpeed * 100f;

                float overflowCritChance = Mathf.Max(0f, self.crit - 100f);
                self.crit -= overflowCritChance;
                self.critMultiplier += overflowCritChance / 50f;

                //Log.Debug($"Converted {bonusAttackSpeed * 100f}% bonus attack speed into crit and {overflowCritChance}% excess crit into crit multiplier. Crit: {self.crit}%, crit multiplier: {self.critMultiplier}x, attack speed: {self.attackSpeed}.");
            }
        }

        private void AddHooks()
        {
            On.EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow.OnEnter += CustomFlurry;
            On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.OnEnter += ForceFourthStrafeCrit;
            On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.OnExit += OnSeekingAttackExit;
            IL.EntityStates.Huntress.HuntressWeapon.ThrowGlaive.FireOrbGlaive += ThrowGlaiveOnFireOrbGlaive;
            On.RoR2.Orbs.OrbManager.AddOrb += RollFlurryArrowCrit;
            On.RoR2.CharacterBody.RecalculateStats += CharacterBody_RecalculateStats;
            On.EntityStates.GenericBulletBaseState.OnEnter += ModifyBallistaDamage;
            On.EntityStates.GenericBulletBaseState.ModifyBulletAttack += ModifyBallistaCrit;

            RecalculateStatsAPI.GetStatCoefficients += RecalculateStatsAPI_GetStatCoefficients;
        }

        private static void ModifyBallistaCrit(
            On.EntityStates.GenericBulletBaseState.orig_ModifyBulletAttack orig,
            GenericBulletBaseState self,
            ref BulletAttack bulletAttack)
        {
            orig(self, ref bulletAttack);

            if (self is EntityStates.Huntress.Weapon.FireArrowSnipe)
            {
                bulletAttack.isCrit = true;
            }
        }

        private static void ModifyBallistaDamage(
            On.EntityStates.GenericBulletBaseState.orig_OnEnter orig,
            GenericBulletBaseState self)
        {
            if (self is EntityStates.Huntress.Weapon.FireArrowSnipe)
            {
                self.damageCoefficient = 4.5f;

                CharacterBody body = self.characterBody;
                if (IsLongBowEquipped(body) && body.critMultiplier > 0f)
                {
                    float overflowCritMultiplier = body.crit / 50f;
                    self.damageCoefficient *= (body.critMultiplier + overflowCritMultiplier) / body.critMultiplier;
                }
            }

            orig(self);
        }

        private static void CustomFlurry(On.EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow.orig_OnEnter orig, FireFlurrySeekingArrow self)
        {
            orig(self);

            if (self.orbProcCoefficient != 1)
            {
                self.orbProcCoefficient = 1;
            }

            if (self.orbDamageCoefficient != 1)
            {
                self.orbDamageCoefficient = 1;
            }

            int extraArrowCount = Mathf.FloorToInt((self.attackSpeedStat - 1f) / AttackSpeedPerExtraArrow + 0.00001f);

            //Log.Debug($"Calculated extra arrow count: {extraArrowCount} based on attack speed: {self.attackSpeedStat}.");

            if (extraArrowCount > 12)
            {
                extraArrowCount = 12;
            }

            self.maxArrowCount = BaseArrowCount + extraArrowCount;
        }

        private static void ForceFourthStrafeCrit(On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.orig_OnEnter orig, FireSeekingArrow self)
        {
            orig(self);

            if (self.GetType() != typeof(FireSeekingArrow) || !self.characterBody)
            {
                return;
            }

            HuntressShotTracker tracker = self.characterBody.GetComponent<HuntressShotTracker>();
            if (!tracker || !tracker.ConsumeGuaranteedCrit())
            {
                return;
            }

            self.isCrit = true;

            CharacterBody body = self.characterBody;
            if (IsLongBowEquipped(body) && body.critMultiplier > 0f)
            {
                float overflowCritMultiplier = body.crit / 50f;
                self.orbDamageCoefficient *= (body.critMultiplier + overflowCritMultiplier) / body.critMultiplier;
            }
        }

        private static void RollFlurryArrowCrit(On.RoR2.Orbs.OrbManager.orig_AddOrb orig, OrbManager self, Orb orb)
        {
            if (orb is HuntressFlurryArrowOrb flurryArrowOrb && flurryArrowOrb.attacker)
            {
                CharacterBody attackerBody = flurryArrowOrb.attacker.GetComponent<CharacterBody>();

                if (attackerBody)
                {
                    flurryArrowOrb.isCrit = Util.CheckRoll(attackerBody.crit, attackerBody.master);
                }
            }

            orig(self, orb);
        }

        private static void OnSeekingAttackExit(On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.orig_OnExit orig, FireSeekingArrow self)
        {
            orig(self);
            ApplySwiftBowBuff(self.characterBody);
        }

        private void ThrowGlaiveOnFireOrbGlaive(ILContext il)
        {
            ILCursor c = new(il);

            int lightningOrbIndex = -1;

            if(c.TryGotoNext(MoveType.After,
                x => x.MatchLdloc(out lightningOrbIndex),
                x => x.MatchLdsfld<ThrowGlaive>(nameof(ThrowGlaive.maxBounceCount)),
                x => x.MatchStfld<LightningOrb>(nameof(LightningOrb.bouncesRemaining))))
            {
                c.Emit(OpCodes.Ldarg_0);
                c.Emit(OpCodes.Ldloc, lightningOrbIndex);
                c.EmitDelegate<Action<ThrowGlaive, LightningOrb>>((throwGlaive, lightningOrb) =>
                {
                    int extraBounces = Mathf.Max(0, Mathf.FloorToInt((throwGlaive.attackSpeedStat - 1f) / AttackSpeedPerExtraArrow + 0.00001f));

                    lightningOrb.bouncesRemaining += extraBounces;
                });
            }
            else
            {
                Log.Fatal("Failed to apply ThrowGlaiveOnFireOrbGlaive IL hook.");
            }
        }

        private static void ApplySwiftBowBuff(CharacterBody attackerBody)
        {
            if (!attackerBody)
            {
                return;
            }

            if (attackerBody.bodyIndex != RoR2Content.BodyPrefabs.HuntressBody.bodyIndex)
            {
                return;
            }

            if (!IsSwiftBowEquipped(attackerBody))
            {
                return;
            }

            if (!UnityEngine.Networking.NetworkServer.active)
            {
                return;
            }

            int currentStackCount = attackerBody.GetBuffCount(swiftBowBuff);

            if (currentStackCount >= 6)
            {
                currentStackCount = 6;
                attackerBody.ClearTimedBuffs(swiftBowBuff);

                for (int i = 0; i < currentStackCount; i++)
                {
                    attackerBody.AddTimedBuff(swiftBowBuff, 5f);
                }
            }
            else
            {
                attackerBody.ClearTimedBuffs(swiftBowBuff);

                for (int i = 0; i <= currentStackCount; i++)
                {
                    attackerBody.AddTimedBuff(swiftBowBuff, 5f);
                }
            }

            attackerBody.RecalculateStats();
        }

        private static void StartPassiveSkills()
        {
            GameObject huntressPrefab = Addressables
                .LoadAssetAsync<GameObject>("RoR2/Base/Huntress/HuntressBody.prefab")
                .WaitForCompletion();

            Sprite flurryIcon = FindFlurrySkillIcon(huntressPrefab);
            swiftBowSkill = CreatePassiveSkill(
                ScriptableObject.CreateInstance<SkillStates.SwiftBow>(),
                "SwiftBow",
                "Swift Bow",
                "HUNTRESSALTER_SWIFTBOW_NAME",
                "HUNTRESSALTER_SWIFTBOW_DESCRIPTION",
                "HUNTRESSALTER_SWIFTBOW_KEYWORD",
                flurryIcon);
            Sprite strafeIcon = FindStrafeSkillIcon(huntressPrefab);
            longBowSkill = CreatePassiveSkill(
                ScriptableObject.CreateInstance<SkillStates.LongBow>(),
                "LongBow",
                "Laser Long Bow Mk. III",
                "HUNTRESSALTER_LONGBOW_NAME",
                "HUNTRESSALTER_LONGBOW_DESCRIPTION",
                "HUNTRESSALTER_LONGBOW_KEYWORD",
                strafeIcon);

            ContentAddition.AddSkillDef(swiftBowSkill);
            ContentAddition.AddSkillDef(longBowSkill);

            if (huntressPrefab)
            {
                if (!huntressPrefab.GetComponent<HuntressShotTracker>())
                {
                    huntressPrefab.AddComponent<HuntressShotTracker>();
                    Log.Fatal("HuntressShotTracker component added to Huntress prefab.");
                }

                AddPassiveSkillSlot(
                    huntressPrefab,
                    "HuntressPassives",
                    "HUNTRESSALTER_LOADOUT_PASSIVE",
                    [
                        new SkillFamily.Variant
                        {
                            skillDef = swiftBowSkill,
                            unlockableDef = null,
                            viewableNode = new ViewablesCatalog.Node(swiftBowSkill.skillNameToken, false)
                        },
                        new SkillFamily.Variant
                        {
                            skillDef = longBowSkill,
                            unlockableDef = null,
                            viewableNode = new ViewablesCatalog.Node(longBowSkill.skillNameToken, false)
                        }
                    ]);
            }
        }

        private static SkillDef CreatePassiveSkill(SkillDef skillDef, string assetName, string skillName, string nameToken, string descriptionToken, string keywordToken, Sprite icon)
        {
            (skillDef as ScriptableObject).name = assetName;
            skillDef.skillName = skillName;
            skillDef.skillNameToken = nameToken;
            skillDef.skillDescriptionToken = descriptionToken;
            skillDef.keywordTokens = [keywordToken];
            skillDef.icon = icon;
            skillDef.activationState = new EntityStates.SerializableEntityStateType("EntityStates.Idle");
            skillDef.activationStateMachineName = "Body";
            skillDef.baseMaxStock = 1;
            skillDef.baseRechargeInterval = 0f;
            skillDef.beginSkillCooldownOnSkillEnd = false;
            skillDef.isCombatSkill = false;
            skillDef.mustKeyPress = false;
            return skillDef;
        }

        private static GenericSkill AddPassiveSkillSlot(GameObject bodyPrefab, string slotName, string loadoutTitleToken, SkillFamily.Variant[] variants)
        {
            if (!bodyPrefab || variants == null || variants.Length == 0)
            {
                return null;
            }

            SkillFamily skillFamily = ScriptableObject.CreateInstance<SkillFamily>();
            (skillFamily as ScriptableObject).name = slotName;
            skillFamily.variants = variants;
            skillFamily.defaultVariantIndex = 0;
            ContentAddition.AddSkillFamily(skillFamily);

            GenericSkill skillSlot = bodyPrefab.AddComponent<GenericSkill>();
            skillSlot.skillName = $"Passive - {slotName}";
            skillSlot.loadoutTitleToken = loadoutTitleToken;
            skillSlot.hideInCharacterSelect = false;
            skillSlot.hideInLoadoutSelect = false;
            skillSlot._skillFamily = skillFamily;

            return skillSlot;
        }

        private static void RegisterPassiveLanguageTokens()
        {
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_NAME", "Laser Swift Bow Mk. II");
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_DESCRIPTION", "All <style=cIsDamage>Critical Strike Chance</style> is converted into <style=cIsDamage>Attack Speed</style>. Using your primary attack grants <style=cIsUtility>+5% attack speed</style> for 5 seconds, up to 30%.");
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_KEYWORD", "Swift Bow");
            LanguageAPI.Add("HUNTRESSALTER_LONGBOW_NAME", "Laser Long Bow Mk. III");
            LanguageAPI.Add("HUNTRESSALTER_LONGBOW_DESCRIPTION", "All <style=cIsDamage>Attack Speed</style> is converted into <style=cIsDamage>Critical Strike Chance</style>. <style=cIsDamage>Critical Strike Chance</style> above 100% is converted into <style=cIsDamage>Critical Strike Multiplier</style>.</style>");
            LanguageAPI.Add("HUNTRESSALTER_LONGBOW_KEYWORD", "Long Bow");
            LanguageAPI.Add("HUNTRESSALTER_LOADOUT_PASSIVE", "Misc");
        }

        private static void RegisterPrimaryLanguageTokens()
        {
            LanguageAPI.Add(
                "HUNTRESSALTER_FLURRY_DESCRIPTION",
                "<style=cIsUtility>Agile. </style>Draw back a volley of <style=cIsDamage>3</style> seeking arrows for <style=cIsDamage>3x100% damage</style>. Obtain<style=cIsUtility> +1 arrow</style> for every <style=cIsUtility>30% attack speed</style>."
            );
        }

        private static bool IsSwiftBowEquipped(CharacterBody body)
        {
            if (!body || !swiftBowSkill)
            {
                return false;
            }

            SkillLocator skillLocator = body.skillLocator;
            return skillLocator && skillLocator.FindSkillByDef(swiftBowSkill) != null;
        }

        private static bool IsLongBowEquipped(CharacterBody body)
        {
            if (!body || !longBowSkill)
            {
                return false;
            }

            SkillLocator skillLocator = body.skillLocator;
            return skillLocator && skillLocator.FindSkillByDef(longBowSkill) != null;
        }

        private static Sprite FindFlurrySkillIcon(GameObject huntressPrefab)
        {
            if (!huntressPrefab)
            {
                return null;
            }

            SkillLocator skillLocator = huntressPrefab.GetComponent<SkillLocator>();

            if (!skillLocator || !skillLocator.primary || !skillLocator.primary.skillFamily)
            {
                return null;
            }

            foreach (SkillFamily.Variant variant in skillLocator.primary.skillFamily.variants)
            {
                if (variant.skillDef &&
                    variant.skillDef.activationState.stateType == typeof(FireFlurrySeekingArrow))
                {
                    return variant.skillDef.icon;
                }
            }

            return null;
        }

        private static Sprite FindStrafeSkillIcon(GameObject huntressPrefab)
        {
            if (!huntressPrefab)
            {
                return null;
            }

            SkillLocator skillLocator = huntressPrefab.GetComponent<SkillLocator>();

            if (!skillLocator || !skillLocator.primary || !skillLocator.primary.skillFamily)
            {
                return null;
            }

            foreach (SkillFamily.Variant variant in skillLocator.primary.skillFamily.variants)
            {
                if (variant.skillDef &&
                    variant.skillDef.activationState.stateType == typeof(FireSeekingArrow))
                {
                    return variant.skillDef.icon;
                }
            }

            return null;
        }

        public void OnDestroy()
        {
            On.EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow.OnEnter -= CustomFlurry;
            On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.OnEnter -= ForceFourthStrafeCrit;
            On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.OnExit -= OnSeekingAttackExit;
            IL.EntityStates.Huntress.HuntressWeapon.ThrowGlaive.FireOrbGlaive -= ThrowGlaiveOnFireOrbGlaive;
            On.RoR2.Orbs.OrbManager.AddOrb -= RollFlurryArrowCrit;
            On.RoR2.CharacterBody.RecalculateStats -= CharacterBody_RecalculateStats;
            On.EntityStates.GenericBulletBaseState.OnEnter -= ModifyBallistaDamage;
            On.EntityStates.GenericBulletBaseState.ModifyBulletAttack -= ModifyBallistaCrit;

            RecalculateStatsAPI.GetStatCoefficients -= RecalculateStatsAPI_GetStatCoefficients;
        }
    }
}