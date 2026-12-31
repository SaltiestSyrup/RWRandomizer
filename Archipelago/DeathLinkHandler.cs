using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using MonoMod.Cil;
using MoreSlugcats;
using System;
using System.Linq;
using UnityEngine;
using RainWorldRandomizer.Menu;

namespace RainWorldRandomizer
{
    public static class DeathLinkHandler
    {
        private static DeathLinkService _service;

        /// <summary>Cooldown to ensure we don't send a packet for a received death</summary>
        private static int _receiveDeathCooldown;

        /// <summary>When True, the mod is waiting for a proper state to kill the player</summary>
        private static bool _deathPending;

        private static bool _lastDeathWasLink;
        private static int _graceCounter;

        public static bool Active
        {
            get
            {
                return _service is not null && ArchipelagoConnection.Session.ConnectionInfo.Tags.Contains("DeathLink");
            }
            set
            {
                if (value) _service?.EnableDeathLink();
                else _service?.DisableDeathLink();
            }
        }

        public static void ApplyHooks()
        {
            On.RainWorldGame.GoToDeathScreen += OnPlayerDie;
            On.RainWorldGame.Update += OnRainWorldGameUpdate;

            try
            {
                IL.DeathPersistentSaveData.SaveToString += DeathPersistentSaveDataToStringIL;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError(e);
            }
        }

        public static void RemoveHooks()
        {
            On.RainWorldGame.GoToDeathScreen -= OnPlayerDie;
            On.RainWorldGame.Update -= OnRainWorldGameUpdate;

            IL.DeathPersistentSaveData.SaveToString -= DeathPersistentSaveDataToStringIL;
        }

        public static void Init(ArchipelagoSession session)
        {
            _service = session.CreateDeathLinkService();
            _service.OnDeathLinkReceived += OnReceiveDeath;
        }

        public static void Reset()
        {
            if (_service is null) return;
            _service.OnDeathLinkReceived -= OnReceiveDeath;
            _service = null;
        }

        private static void Kill(Creature player)
        {
            // This is the same effect played when Pebbles kills the player
            player.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, player.mainBodyChunk, false, 1f,
                0.5f + UnityEngine.Random.value * 0.5f);
            player.mainBodyChunk.vel += RWCustom.Custom.RNV() * 12f;
            for (int k = 0; k < 20; k++)
            {
                player.room.AddObject(new Spark(player.mainBodyChunk.pos,
                    RWCustom.Custom.RNV() * UnityEngine.Random.value * 40f,
                    new Color(1f, 1f, 1f), null, 30, 120));
            }

            player.Die();
        }

        private static void FakeoutKill(Creature player)
        {
            // This is the same effect played when Pebbles kills the player
            player.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, player.mainBodyChunk, false, 0.4f,
                0.5f + UnityEngine.Random.value * 0.5f);
            player.mainBodyChunk.vel += RWCustom.Custom.RNV() * 6f;
            for (int k = 0; k < 20; k++)
            {
                player.room.AddObject(new Spark(player.mainBodyChunk.pos,
                    RWCustom.Custom.RNV() * UnityEngine.Random.value * 40f,
                    new Color(1f, 1f, 1f), null, 30, 120));
            }
        }

        private static void OnReceiveDeath(DeathLink deathLink)
        {
            Plugin.Log.LogInfo($"Received DeathLink packet from {deathLink.Source}");

            if (!RandoOptions.archipelagoIgnoreMenuDL.Value // Ignore menu DeathLinks if setting
                || Plugin.Singleton.rainWorld.processManager.currentMainLoop is RainWorldGame)
            {
                string deathMessage = deathLink.Cause ?? $"{deathLink.Source} has died!";
                Plugin.QueueNotify(new MessageText(
                    [deathMessage, RandoOptions.archipelagoDLGraceCounter.Value > 0 
                        ? $" ({RandoOptions.archipelagoDLGraceCounter.Value - _graceCounter - 1})" 
                        : " "],
                    [Color.white, Color.red]));
                _receiveDeathCooldown = 40; // 1 second
                _deathPending = true;
            }
            else
            {
                Plugin.Log.LogInfo(
                    $"Ignoring DeathLink as main process is {Plugin.Singleton.rainWorld.processManager.currentMainLoop.GetType().Name}");
            }
        }

        private static void OnPlayerDie(On.RainWorldGame.orig_GoToDeathScreen orig, RainWorldGame self)
        {
            if (Active
                && !_lastDeathWasLink
                && _receiveDeathCooldown <= 0
                && self.manager.upcomingProcess == null)
            {
                Plugin.Log.LogInfo("Sending DeathLink packet...");
                try
                {
                    _service.SendDeathLink(new DeathLink(ArchipelagoConnection.playerName));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"Failed to send DeathLink packet:\n{e}");
                }
            }
            
            orig(self);
        }

        private static void OnRainWorldGameUpdate(On.RainWorldGame.orig_Update orig, RainWorldGame self)
        {
            orig(self);
            if (self.GamePaused || !self.processActive) return;

            if (_deathPending
                && self.FirstAlivePlayer?.realizedCreature is Player firstPlayer // Player exists
                && firstPlayer.room != null // Player is in a room
                && self.manager.fadeToBlack == 0 // The screen has fully faded in
                && firstPlayer.controller == null) // There are no external forces controlling us
            {
                _deathPending = false;

                // If we are below grace threshold, increment grace and do fakeout kill.
                if (_graceCounter < RandoOptions.archipelagoDLGraceCounter.Value - 1)
                {
                    _graceCounter++;
                    foreach (AbstractCreature abstractPlayer in self.AlivePlayers)
                    {
                        // Make sure player is realized
                        if (abstractPlayer.realizedCreature is Player player)
                        {
                            Plugin.Log.LogInfo("DeathLink Pretending to Kill Player...");
                            FakeoutKill(player);
                        }
                    }
                }
                // Else if we find a pup to kill and RNG check passes
                else if (firstPlayer.room.abstractRoom.creatures
                             .FirstOrDefault(crit =>
                                 crit.creatureTemplate.type == MoreSlugcatsEnums.CreatureTemplateType.SlugNPC
                                 && crit.state.alive
                                 && UnityEngine.Random.value < RandoOptions.archipelagoPupsBlockDL.Value)
                         is AbstractCreature slugpup)
                {
                    Kill(slugpup.realizedCreature);
                }
                // Else reset grace and kill for real.
                else
                {
                    _graceCounter = 0;
                    _lastDeathWasLink = true;
                    foreach (AbstractCreature abstractPlayer in self.AlivePlayers)
                    {
                        // Make sure player is realized
                        if (abstractPlayer.realizedCreature is Player player)
                        {
                            Plugin.Log.LogInfo("DeathLink Killing Player...");
                            Kill(player);
                        }
                    }
                }
            }

            // Cooldown Counter
            if (_receiveDeathCooldown > 0) _receiveDeathCooldown--;
            else if (_deathPending) _receiveDeathCooldown = 40;
        }

        // TODO: DeathLink deaths currently still display karma decreasing animation even when overwritten
        private static void DeathPersistentSaveDataToStringIL(ILContext il)
        {
            ILCursor c = new(il);

            c.GotoNext(
                MoveType.After,
                x => x.MatchLdstr("KARMA<dpB>{0}<dpA>"),
                x => x.MatchLdarg(0),
                x => x.MatchLdfld(typeof(DeathPersistentSaveData).GetField(nameof(DeathPersistentSaveData.karma))),
                x => x.MatchLdcI4(1)
            );

            c.EmitDelegate<Func<int, int>>((orig) =>
            {
                bool preventDeath = RandoOptions.archipelagoPreventDLKarmaLoss.Value && _lastDeathWasLink;
                _lastDeathWasLink = false;
                return preventDeath ? 0 : 1;
            });
        }
    }
}