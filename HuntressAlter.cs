using BepInEx;
using EntityStates.Huntress.HuntressWeapon;
using RoR2.Orbs;
using UnityEngine;

using ExamplePlugin;
using UnityEngine.AddressableAssets;
using RoR2;
using RoR2.Skills;
using R2API;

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
        private static SkillDef skill;
        private static GenericSkill skillContainer;
        private static BuffDef swiftBowBuff;

        public void Awake()
        {
            Log.Init(Logger);
            CreateSwiftBowBuff();
            RegisterSwiftBowLanguage();
            StartSwiftBowSkill();

            AddHooks();
        }

        private static void CreateSwiftBowBuff()
        {
            swiftBowBuff = ScriptableObject.CreateInstance<BuffDef>();
            swiftBowBuff.name = "SwiftBowBuff";
            swiftBowBuff.iconSprite = Addressables.LoadAssetAsync<Sprite>("BuffDefs/HiddenInvincibility").WaitForCompletion();
            swiftBowBuff.buffColor = new Color(0.55f, 0.85f, 1f);
            swiftBowBuff.canStack = true;
            swiftBowBuff.isDebuff = false;
            swiftBowBuff.isHidden = false;

            ContentAddition.AddBuffDef(swiftBowBuff);
        }

        private static void RecalculateStatsAPI_GetStatCoefficients(CharacterBody sender, RecalculateStatsAPI.StatHookEventArgs args)
        {
            if (sender && IsSwiftBowEquipped(sender) && sender.HasBuff(swiftBowBuff) && sender.bodyIndex == RoR2Content.BodyPrefabs.HuntressBody.bodyIndex)
            {
                int stackCount = sender.GetBuffCount(swiftBowBuff);

                if (stackCount >10)
                {
                    stackCount = 10;
                }

                args.attackSpeedMultAdd += 0.05f * stackCount;
            }
        }

        private void AddHooks()
        {
            On.EntityStates.Huntress.HuntressWeapon.FireFlurrySeekingArrow.OnEnter += CustomFlurry;
            On.EntityStates.Huntress.HuntressWeapon.FireSeekingArrow.OnExit += OnSeekingAttackExit;
            On.EntityStates.Huntress.HuntressWeapon.FireArrow.OnExit += OnArrowPrimaryExit;
            On.RoR2.Orbs.OrbManager.AddOrb += RollFlurryArrowCrit;

            RecalculateStatsAPI.GetStatCoefficients += RecalculateStatsAPI_GetStatCoefficients;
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

            //Log.Debug("Extra arrow: " + extraArrowCount);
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

            if (currentStackCount >= 10)
            {
                currentStackCount = 10;
                attackerBody.ClearTimedBuffs(swiftBowBuff);

                for (int i = 0; i < currentStackCount; i++)
                {
                    attackerBody.AddTimedBuff(swiftBowBuff, 3f);
                }
            }
            else
            {
                attackerBody.ClearTimedBuffs(swiftBowBuff);

                for (int i = 0; i <= currentStackCount; i++)
                {
                    attackerBody.AddTimedBuff(swiftBowBuff, 3f);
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
            skill.keywordTokens = new[] { "HUNTRESSALTER_SWIFTBOW_KEYWORD" };

            GameObject huntressPrefab = Addressables.LoadAssetAsync<GameObject>("RoR2/Base/Huntress/HuntressBody.prefab").WaitForCompletion();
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
                SkillFamily skillFamily = ScriptableObject.CreateInstance<SkillFamily>();
                
                if (skillFamily)
                {
                    (skillFamily as ScriptableObject).name = "SwiftBow";
                    skillFamily.variants = new SkillFamily.Variant[] { new SkillFamily.Variant() {
                        skillDef = skill,
                        unlockableDef = null,
                        viewableNode = new ViewablesCatalog.Node(skill.skillNameToken, false)
                    } };
                }

                ContentAddition.AddSkillFamily(skillFamily);

                skillContainer = huntressPrefab.AddComponent<GenericSkill>();
                skillContainer.skillName = "Misc - Swift Bow";
                skillContainer.loadoutTitleToken = "HUNTRESSALTER_LOADOUT_MISC";
                skillContainer.hideInCharacterSelect = false;
                skillContainer.hideInLoadoutSelect = false;
                skillContainer._skillFamily = skillFamily;

                // Find and assign the Flurry primary SkillDef icon
                skill.icon = FindFlurrySkillIcon(huntressPrefab);
            }
        }

        private static void RegisterSwiftBowLanguage()
        {
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_NAME", "Swift Bow");
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_DESCRIPTION", "Using your primary attack grants a stack of <style=cIsUtility>+5% attack speed</style> for 3 seconds, up to 10 stacks.");
            LanguageAPI.Add("HUNTRESSALTER_SWIFTBOW_KEYWORD", "Swift Bow");
            LanguageAPI.Add("HUNTRESSALTER_LOADOUT_MISC", "Misc");
        }

        private static bool IsSwiftBowEquipped(CharacterBody body)
        {
            if (!body)
            {
                return false;
            }

            foreach (GenericSkill skillSlot in body.GetComponents<GenericSkill>())
            {
                if (skillSlot.skillDef == skill)
                {
                    return true;
                }
            }

            return false;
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
            RecalculateStatsAPI.GetStatCoefficients -= RecalculateStatsAPI_GetStatCoefficients;
        }
    }
}