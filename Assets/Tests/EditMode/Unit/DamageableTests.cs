using NUnit.Framework;
using UnityEngine;

namespace EllenQA.Unit
{
    public sealed class DamageableTests : KitFixture
    {
        Component health, source;
        int damageEvents, deaths;
        int Hp => (int)health.GetType().GetProperty("CurrentHealth").GetValue(health);
        void Hit() => Call(health, "TakeDamage", source, false);

        [SetUp]
        public void PrepareHealth()
        {
            health = Add("Damageable");
            source = Add("Damager");
            damageEvents = deaths = 0;
            Field(source, "damage").SetValue(source, 1);
            Field(health, "startingHealth").SetValue(health, 5);
            InitEvent(health, "OnHealthSet");
            InitEvent(health, "OnGainHealth");
            InitEvent(health, "OnTakeDamage", (s, t) => damageEvents++);
            InitEvent(health, "OnDie", (s, t) => deaths++);
            Call(health, "SetHealth", 5);
            Call(health, "DisableInvulnerability");
            Assert.AreEqual(5, Hp, "SETUP starting health");
        }

        [Test]
        public void UT06_OneHitCostsOneHealth()
        {
            Hit();
            Check("HP.afterHit", 4, Hp);
            Check("OnTakeDamage", 1, damageEvents);
            Check("OnDie", 0, deaths);
        }

        [Test]
        public void UT07_InvulnerabilityBlocksNormalDamageUntilDisabled()
        {
            Call(health, "EnableInvulnerability", false);
            Hit();
            Check("HP.invulnerable", 5, Hp);
            Check("OnTakeDamage.blocked", 0, damageEvents);
            Call(health, "DisableInvulnerability");
            Hit();
            Check("HP.afterDisable", 4, Hp);
            Check("OnTakeDamage.accepted", 1, damageEvents);
        }

        [Test]
        public void UT08_HealingStopsAtStartingHealth()
        {
            Call(health, "SetHealth", 4);
            Assert.AreEqual(4, Hp, "SETUP before heal");
            Call(health, "GainHealth", 3);
            Check("HP.afterHealing", 5, Hp);
        }
    }
}
