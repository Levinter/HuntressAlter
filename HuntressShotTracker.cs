using EntityStates.Huntress.HuntressWeapon;
using ExamplePlugin;
using HG;
using RoR2;
using UnityEngine;

namespace HuntressAlter
{
    public class HuntressShotTracker : MonoBehaviour
    {
        private CharacterBody body;
        private bool guaranteedCritPending;

        public int shotCount;

        private void OnEnable()
        {
            body = GetComponent<CharacterBody>();
            if (!body.AsValidOrNull()) return;

            shotCount = 0;
            guaranteedCritPending = false;
            body.onSkillActivatedServer += OnSkillActivated;
        }

        private void OnDisable()
        {
            if (!body.AsValidOrNull()) return;
            body.onSkillActivatedServer -= OnSkillActivated;
        }

        private void OnSkillActivated(GenericSkill genericSkill)
        {
            if (genericSkill.skillDef &&
                genericSkill.skillDef.activationState.stateType == typeof(FireSeekingArrow))
            {
                shotCount++;
                Log.Debug($"Huntress Strafe shot count: {shotCount}");

                if (shotCount == 4)
                {
                    shotCount = 0;
                    guaranteedCritPending = true;
                }
            }
        }

        public bool ConsumeGuaranteedCrit()
        {
            if (!guaranteedCritPending)
            {
                return false;
            }

            guaranteedCritPending = false;
            return true;
        }
    }
}