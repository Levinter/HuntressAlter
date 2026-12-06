using BepInEx;
using EntityStates.Huntress.HuntressWeapon;
using ExamplePlugin;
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

        private static SkillDef skill;
        private static BuffDef swiftBowBuff;
        //private static bool RiskyModLoaded = false;

        public void Awake()
        {
            Log.Init(Logger);
            /*InitRiskyModCompatibility();*/
            PrimaryTokens();
            RegisterPrimaryLanguageTokens();
            CreateSwiftBowBuff();
            RegisterSwiftBowLanguage();
            StartSwiftBowSkill();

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
                !IsSwiftBowEquipped(self))
            {
                return;
            }

            float bonusCritChance = Mathf.Max(0f, self.crit - 1f);
            self.crit -= bonusCritChance;
            self.attackSpeed += bonusCritChance / 100f;

            Log.Debug($"Converted {bonusCritChance}% bonus crit into attack speed. Crit: {self.crit}%, attack speed: {self.attackSpeed}.");
        }

        private void AddHooks()
        {
            On.EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow.OnEnter += CustomFlurry;
            On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.OnExit += OnSeekingAttackExit;
            On.EntityStates.Huntress.HuntressWeapon.FireArrow.OnExit += OnArrowPrimaryExit;
            On.RoR2.Orbs.OrbManager.AddOrb += RollFlurryArrowCrit;
            On.RoR2.CharacterBody.RecalculateStats += CharacterBody_RecalculateStats;

            RecalculateStatsAPI.GetStatCoefficients += RecalculateStatsAPI_GetStatCoefficients;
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

            Log.Debug($"Calculated extra arrow count: {extraArrowCount} based on attack speed: {self.attackSpeedStat}.");

            if (extraArrowCount > 12)
            {
                extraArrowCount = 12;
            }

            self.maxArrowCount = BaseArrowCount + extraArrowCount;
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

        private static void OnArrowPrimaryExit(On.EntityStates.Huntress.HuntressWeapon.FireArrow.orig_OnExit orig, FireArrow self)
        {
            orig(self);
            ApplySwiftBowBuff(self.characterBody);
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

        private static void StartSwiftBowSkill()
        {
            skill = ScriptableObject.CreateInstance<SkillStates.SwiftBow>();

            (skill as ScriptableObject).name = "SwiftBow";

            skill.skillName = "Swift Bow";
            skill.skillNameToken = "HUNTRESSALTER_SWIFTBOW_NAME";
            skill.skillDescriptionToken = "HUNTRESSALTER_SWIFTBOW_DESCRIPTION";
            skill.keywordTokens = ["HUNTRESSALTER_SWIFTBOW_KEYWORD"];

            GameObject huntressPrefab = Addressables
                .LoadAssetAsync<GameObject>("RoR2/Base/Huntress/HuntressBody.prefab")
                .WaitForCompletion();

            skill.icon = FindFlurrySkillIcon(huntressPrefab);

            skill.activationState = new EntityStates.SerializableEntityStateType("EntityStates.Idle");
            skill.activationStateMachineName = "Body";
            skill.baseMaxStock = 1;
            skill.baseRechargeInterval = 0f;
            skill.beginSkillCooldownOnSkillEnd = false;
            skill.isCombatSkill = false;
            skill.mustKeyPress = false;

            ContentAddition.AddSkillDef(skill);

            if (huntressPrefab)
            {
                AddPassiveSkillSlot(
                    huntressPrefab,
                    "SwiftBow",
                    "HUNTRESSALTER_LOADOUT_PASSIVE",
                    [
                        new SkillFamily.Variant
                        {
                            skillDef = skill,
                            unlockableDef = null,
                            viewableNode = new ViewablesCatalog.Node(skill.skillNameToken, false)
                        }
                    ]);
            }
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

        private static void RegisterSwiftBowLanguage()
        {
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_NAME", "Laser Swift Bow Mk. II");
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_DESCRIPTION", "All <style=cIsDamage>Critical Strike Chance</style> is converted into <style=cIsDamage>Attack Speed</style>. Using your primary attack grants <style=cIsUtility>+5% attack speed</style> for 5 seconds, up to 30%.");
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_KEYWORD", "Swift Bow");
            LanguageAPI.Add("HUNTRESSALTER_LOADOUT_PASSIVE", "Passive");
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
            if (!body || !skill)
            {
                return false;
            }

            SkillLocator skillLocator = body.skillLocator;
            return skillLocator && skillLocator.FindSkillByDef(skill) != null;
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

        public void OnDestroy()
        {
            On.EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow.OnEnter -= CustomFlurry;
            On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.OnExit -= OnSeekingAttackExit;
            On.EntityStates.Huntress.HuntressWeapon.FireArrow.OnExit -= OnArrowPrimaryExit;
            On.RoR2.Orbs.OrbManager.AddOrb -= RollFlurryArrowCrit;
            On.RoR2.CharacterBody.RecalculateStats -= CharacterBody_RecalculateStats;
            RecalculateStatsAPI.GetStatCoefficients -= RecalculateStatsAPI_GetStatCoefficients;
        }
    }
}