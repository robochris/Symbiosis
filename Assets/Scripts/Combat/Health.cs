using System;
using UnityEngine;

namespace Shrunk
{
    public enum Team { Player, Enemy }

    /// <summary>
    /// Hit points for anything that can be damaged. Resets every time the object is enabled, so pooled objects come
    /// back fresh. Health and damage are decimals underneath (a shot can do 1.8), so small bonuses count; Current is
    /// the whole number shown, rounded up, so anything still alive shows at least 1.
    /// </summary>
    public class Health : MonoBehaviour
    {
        public Team team = Team.Enemy;
        public int maxHealth = 3;
        [Tooltip("Seconds of invulnerability after taking a hit.")]
        public float hitInvulnerability = 0f;

        float _hp;
        /// <summary>Health left as a whole number, rounded up: hearts, and the bars.</summary>
        public int Current => _hp <= 0f ? 0 : Mathf.Max(1, Mathf.CeilToInt(_hp - 0.001f));
        /// <summary>Health left exactly.</summary>
        public float Exact => Mathf.Max(0f, _hp);
        public bool IsDead => _hp <= 0f;
        public bool Invulnerable => Time.time < _invulnerableUntil;
        public float LastDamageTime { get; private set; }

        /// <summary>Scales incoming damage; 0.5 = takes half. Set by mutations, reset when the object is re-enabled.</summary>
        [NonSerialized] public float damageMultiplier = 1f;
        /// <summary>Given the direction a hit is travelling, returns true to stop it completely (a shell, a shield).</summary>
        [NonSerialized] public Func<Vector3, bool> ShouldBlock;
        /// <summary>Given the direction a hit is travelling, returns a whole-number multiplier (a weak point returns 2).</summary>
        [NonSerialized] public Func<Vector3, int> DamageScaler;

        /// <summary>Amount actually lost (can be 0 for an armored hit), and the direction the hit was travelling.</summary>
        public event Action<float, Vector3> Damaged;
        /// <summary>A hit was stopped by ShouldBlock.</summary>
        public event Action<Vector3> Blocked;
        public event Action Died;

        float _invulnerableUntil;

        void OnEnable()
        {
            _hp = maxHealth;
            _invulnerableUntil = 0f;
            damageMultiplier = 1f;
            ShouldBlock = null;
            DamageScaler = null;
            LastDamageTime = -999f;
        }

        public void SetInvulnerable(float seconds)
        {
            _invulnerableUntil = Mathf.Max(_invulnerableUntil, Time.time + seconds);
        }

        public void ClearInvulnerability()
        {
            _invulnerableUntil = 0f;
        }

        /// <summary>Returns true if the hit connected (even if armor or a shell soaked it up).</summary>
        public bool TakeDamage(float amount, Vector3 hitDirection)
        {
            if (IsDead || Invulnerable || amount <= 0) return false;

            if (ShouldBlock != null && ShouldBlock(hitDirection))
            {
                Blocked?.Invoke(hitDirection);
                return true;
            }

            if (DamageScaler != null) amount *= Mathf.Max(1, DamageScaler(hitDirection));
            // To the hundredth, so the numbers on screen add up to the bar.
            amount = Mathf.Round(amount * damageMultiplier * 100f) / 100f;

            LastDamageTime = Time.time;
            _hp = Mathf.Max(0f, _hp - amount);
            if (_hp < 0.005f) _hp = 0f;
            if (hitInvulnerability > 0f) SetInvulnerable(hitInvulnerability);
            Damaged?.Invoke(amount, hitDirection);
            if (_hp <= 0f) Died?.Invoke();
            return true;
        }

        /// <summary>Raises (or lowers) the health cap, optionally filling up to it.</summary>
        public void SetMaxHealth(int max, bool healFull)
        {
            maxHealth = Mathf.Max(1, max);
            _hp = healFull ? maxHealth : Mathf.Min(_hp, maxHealth);
        }

        /// <summary>Sets health directly, e.g. when a saved run is loaded.</summary>
        public void Restore(float current)
        {
            _hp = Mathf.Clamp(current, 1f, maxHealth);
        }

        public void Heal(float amount)
        {
            if (IsDead) return;
            _hp = Mathf.Min(maxHealth, _hp + amount);
        }

        /// <summary>Dies now, ignoring armor, shells and invulnerability.</summary>
        public void Kill()
        {
            if (IsDead) return;
            _hp = 0f;
            Died?.Invoke();
        }
    }
}
