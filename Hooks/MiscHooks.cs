using Menu;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using MoreSlugcats;
using System;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using RainWorldRandomizer.Menu;

namespace RainWorldRandomizer
{
    public static class MiscHooks
    {
        public static void ApplyHooks()
        {
            On.Menu.MainMenu.ExitButtonPressed += OnMainMenuExitButtonPressed;
            On.RegionGate.customKarmaGateRequirements += OnGateRequirements;
            On.PlayerProgression.ReloadLocksList += OnReloadLocksList;
            On.SaveState.setDenPosition += OnSetDenPosition;
            On.SaveState.GhostEncounter += EchoEncounter;
            On.WinState.TrackerAllowedOnSlugcat += WinStateOnTrackerAllowedOnSlugcat;
            On.ItemSymbol.SpriteNameForItem += ItemSymbol_SpriteNameForItem;
            On.ItemSymbol.ColorForItem += ItemSymbol_ColorForItem;
            On.ScavengerAI.CollectScore_PhysicalObject_bool += OnScavengerAICollectScore;
            On.PlayerSessionRecord.AddEat += PlayerSessionRecordOnAddEat;

            try
            {
                // In order for used passages to always save, they need to consider their consumed status
                Func<Func<WinState.EndgameTracker, bool>, WinState.EndgameTracker, bool> progressHook =
                    (orig, tracker) => orig(tracker) || tracker.consumed;

                _ = new Hook(typeof(WinState.BoolArrayTracker)
                        .GetProperty(nameof(WinState.BoolArrayTracker.AnyProgressToSave))
                        .GetGetMethod(),
                    progressHook);

                _ = new Hook(typeof(WinState.ListTracker)
                        .GetProperty(nameof(WinState.ListTracker.AnyProgressToSave))
                        .GetGetMethod(),
                    progressHook);

                _ = new Hook(typeof(WinState.FloatTracker)
                        .GetProperty(nameof(WinState.FloatTracker.AnyProgressToSave))
                        .GetGetMethod(),
                    progressHook);

                _ = new Hook(typeof(WinState.IntegerTracker)
                        .GetProperty(nameof(WinState.IntegerTracker.AnyProgressToSave))
                        .GetGetMethod(),
                    progressHook);

                _ = new Hook(typeof(AbstractCreature)
                        .GetProperty(nameof(AbstractCreature.karmicPotential))
                        .GetGetMethod(),
                    AbstractCreatureOnGetKarmicPotential);

                IL.MoreSlugcats.MSCRoomSpecificScript.AddRoomSpecificScript += AddMSCRoomSpecificScriptIL;
                IL.MoreSlugcats.CutsceneArtificer.Update += CutsceneArtificerUpdateIL;
                IL.PlayerSessionRecord.AddEat += PlayerSessionRecord_AddEat;
                IL.HUD.HUD.InitSinglePlayerHud += HUD_InitSinglePlayerHud;
                IL.Spear.HitSomethingWithoutStopping += SpearmasterMushroomAddEat;
                IL.MoreSlugcats.GourmandMeter.UpdatePredictedNextItem += ILFoodQuestUpdateNextPredictedItem;
                IL.DeathPersistentSaveData.CanUseUnlockedGates += CanUseUnlockedGatesIL;
                IL.World.SpawnGhost += ILSpawnGhost;
                IL.WinState.CycleCompleted += ILCycleCompleted;
                IL.ScavengerAI.CheckForScavangeItems += CheckForScavengeItemsIL;
                IL.World.SpawnPupNPCs += WorldOnSpawnPupNPCs;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError(e);
            }
        }

        public static void RemoveHooks()
        {
            On.Menu.MainMenu.ExitButtonPressed -= OnMainMenuExitButtonPressed;
            On.RegionGate.customKarmaGateRequirements -= OnGateRequirements;
            On.PlayerProgression.ReloadLocksList -= OnReloadLocksList;
            On.SaveState.setDenPosition -= OnSetDenPosition;
            On.SaveState.GhostEncounter -= EchoEncounter;
            On.ItemSymbol.SpriteNameForItem -= ItemSymbol_SpriteNameForItem;
            On.ItemSymbol.ColorForItem -= ItemSymbol_ColorForItem;
            On.ScavengerAI.CollectScore_PhysicalObject_bool -= OnScavengerAICollectScore;
            On.PlayerSessionRecord.AddEat -= PlayerSessionRecordOnAddEat;

            IL.MoreSlugcats.MSCRoomSpecificScript.AddRoomSpecificScript -= AddMSCRoomSpecificScriptIL;
            IL.MoreSlugcats.CutsceneArtificer.Update -= CutsceneArtificerUpdateIL;
            IL.PlayerSessionRecord.AddEat -= PlayerSessionRecord_AddEat;
            IL.HUD.HUD.InitSinglePlayerHud -= HUD_InitSinglePlayerHud;
            IL.Spear.HitSomethingWithoutStopping -= SpearmasterMushroomAddEat;
            IL.MoreSlugcats.GourmandMeter.UpdatePredictedNextItem -= ILFoodQuestUpdateNextPredictedItem;
            IL.DeathPersistentSaveData.CanUseUnlockedGates -= CanUseUnlockedGatesIL;
            IL.World.SpawnGhost -= ILSpawnGhost;
            IL.WinState.CycleCompleted -= ILCycleCompleted;
            IL.ScavengerAI.CheckForScavangeItems -= CheckForScavengeItemsIL;
            IL.World.SpawnPupNPCs -= WorldOnSpawnPupNPCs;
        }

        /// <summary>
        /// Cleanly disconnect any active AP connection before quitting application
        /// </summary>
        private static void OnMainMenuExitButtonPressed(On.Menu.MainMenu.orig_ExitButtonPressed orig, MainMenu self)
        {
            if (!ArchipelagoConnection.SocketConnected)
            {
                orig(self);
                return;
            }

            ArchipelagoConnection.Session.Socket.SocketClosed += QuitAfterDisconnect;
            ArchipelagoConnection.Disconnect(true);
            return;

            void QuitAfterDisconnect(string reason)
            {
                orig(self);
            }
        }

        /// <summary>
        /// Set a custom starting den when applicable
        /// </summary>
        private static void OnSetDenPosition(On.SaveState.orig_setDenPosition orig, SaveState self)
        {
            orig(self);

            if (RandoOptions.RandomizeSpawnLocation && Plugin.RandoManager is not null)
            {
                // Randomized spawn is done a different way for Watcher (see WatcherIntegration.RoomSpecificScript)
                if (ModManager.Watcher &&
                    Plugin.RandoManager.currentSlugcat == Watcher.WatcherEnums.SlugcatStatsName.Watcher) return;

                if (Plugin.RandoManager.customStartDen.Equals(""))
                {
                    Plugin.Log.LogError("Tried to set starting den while custom den unset");
                    Plugin.QueueNotify(new MessageText("ERROR: Failed to set correct starting den", Color.red));
                    return;
                }

                self.denPosition = Plugin.RandoManager.customStartDen;
            }
        }

        /// <summary>
        /// Sets gate requirements based on currently found gate items
        /// </summary>
        private static void OnGateRequirements(On.RegionGate.orig_customKarmaGateRequirements orig, RegionGate self)
        {
            orig(self);
            if (Plugin.RandomizerActive)
            {
                self.karmaRequirements = Plugin.GetGateRequirement(self.room.abstractRoom.name);
            }
        }

        /// <summary>
        /// Sets gate requirements for map data based on currently found gate items
        /// </summary>
        private static void OnReloadLocksList(On.PlayerProgression.orig_ReloadLocksList orig, PlayerProgression self)
        {
            orig(self);
            if (Plugin.DefaultGateRequirements.Count == 0)
            {
                foreach (string gate in self.karmaLocks)
                {
                    string[] split = Regex.Split(gate, " : ");

                    if (Plugin.DefaultGateRequirements.ContainsKey(split[0])) continue;

                    Plugin.DefaultGateRequirements.Add(split[0],
                    [
                        new RegionGate.GateRequirement(split[1]),
                        new RegionGate.GateRequirement(split[2])
                    ]);
                }
            }
        }

        /// <summary>
        /// Act as if Monk style karma gates is set if player YAML needs it
        /// </summary>
        private static void CanUseUnlockedGatesIL(ILContext il)
        {
            ILCursor c = new(il);

            ILLabel jump = null;
            c.GotoNext(
                MoveType.After,
                x => x.MatchLdsfld(typeof(SlugcatStats.Name).GetField(nameof(SlugcatStats.Name.Yellow))),
                x => x.MatchCallOrCallvirt(out _),
                x => x.MatchBrtrue(out jump)
            );

            c.EmitDelegate(() =>
            {
                if (Plugin.ArchipelagoActive)
                {
                    return RandoOptions.CurGateBehavior != RandoOptions.GateBehavior.OnlyKey;
                }

                return false;
            });
            c.Emit(OpCodes.Brtrue, jump);
        }

        /// <summary>
        /// Modify Echo spawning conditions based on setting
        /// </summary>
        private static void ILSpawnGhost(ILContext il)
        {
            ILCursor c = new(il);

            // Jump towards end of function
            c.GotoNext(x => x.MatchLdstr("Ghost in region"));

            // Right after spawning logic, before checking safari
            c.GotoPrev(
                MoveType.Before,
                x => x.MatchCallOrCallvirt(typeof(World).GetProperty(nameof(World.game)).GetGetMethod()),
                x => x.MatchLdfld(typeof(RainWorldGame).GetField(nameof(RainWorldGame.rainWorld))),
                x => x.MatchLdfld(typeof(RainWorld).GetField(nameof(RainWorld.safariMode)))
            );

            // Modify echo spawning conditions based on settings
            c.Emit(OpCodes.Ldloc_0); // ghostID
            c.Emit(OpCodes.Ldloc_2); // flag for if echo should be spawned
            c.EmitDelegate(CustomEchoLogic);
            c.Emit(OpCodes.Stloc_2);

            c.Emit(OpCodes.Ldarg_0); // We interrupted after a ldarg_0, so put that back before we leave
            return;

            static bool CustomEchoLogic(World self, GhostWorldPresence.GhostID ghostID, bool spawnEcho)
            {
                // Use default logic if karma cap >= 5 or we're not in a mode where this applies
                if (!Plugin.ArchipelagoActive
                    || self.game.GetStorySession?.saveState.deathPersistentSaveData.karmaCap >= 4)
                {
                    return spawnEcho;
                }

                // Use default logic if in Expedition
                if (ModManager.Expedition && self.game.rainWorld.ExpeditionMode)
                {
                    return spawnEcho;
                }

                // Echoes that don't require karma should use default logic
                if (ghostID == GhostWorldPresence.GhostID.UW
                    || ghostID == GhostWorldPresence.GhostID.SB
                    || ModManager.MSC
                    && (ghostID == MoreSlugcatsEnums.GhostID.LC
                        || ghostID == MoreSlugcatsEnums.GhostID.MS))
                {
                    return spawnEcho;
                }

                // Create some locals to improve readability below
                int karma = self.game.GetStorySession.saveState.deathPersistentSaveData.karma;
                int cap = self.game.GetStorySession.saveState.deathPersistentSaveData.karmaCap;
                bool reinforced = self.game.GetStorySession.saveState.deathPersistentSaveData.reinforcedKarma;
                int encounterIndex =
                    self.game.GetStorySession.saveState.deathPersistentSaveData.ghostsTalkedTo.TryGetValue(ghostID,
                        out var v)
                        ? v
                        : 0;
                bool isArtificer = ModManager.MSC &&
                                   self.game.StoryCharacter == MoreSlugcatsEnums.SlugcatStatsName.Artificer;
                bool isSaint = ModManager.MSC && self.game.StoryCharacter == MoreSlugcatsEnums.SlugcatStatsName.Saint;

                // How should we treat echoes when below 5 max karma?
                switch (RandoOptions.EchoDifficulty)
                {
                    case RandoOptions.EchoLowKarmaDifficulty.Impossible:
                        // Disable spawn entirely
                        return false;
                    case RandoOptions.EchoLowKarmaDifficulty.WithFlower:
                        // Require a karma flower and at karma cap
                        if (isArtificer)
                        {
                            // This IS default logic for Artificer
                            return spawnEcho;
                        }

                        if (isSaint)
                        {
                            // Saint will have overwritten logic, so we need to add it again
                            return encounterIndex < 2 && karma == cap && reinforced;
                        }

                        return spawnEcho && reinforced;
                    case RandoOptions.EchoLowKarmaDifficulty.MaxKarma:
                        // Just require karma cap
                        if (isArtificer)
                        {
                            // Artificer will have set to false, logic must be redone
                            return encounterIndex == 1 && karma == cap;
                        }

                        if (isSaint)
                        {
                            // Saint will have overwritten logic, so we need to add it again
                            return encounterIndex < 2 && karma == cap;
                        }

                        // This is default logic for most slugcats, so just return orig
                        return spawnEcho;
                    case RandoOptions.EchoLowKarmaDifficulty.Vanilla:
                    default:
                        // Vanilla logic
                        return spawnEcho;
                }
            }
        }

        /// <summary>
        /// Reset karma increase from Echo encounter and give location
        /// </summary>
        private static void EchoEncounter(On.SaveState.orig_GhostEncounter orig, SaveState self,
            GhostWorldPresence.GhostID ghost, RainWorld rainWorld)
        {
            orig(self, ghost, rainWorld);
            if (!Plugin.RandomizerActive) return;

            self.deathPersistentSaveData.karmaCap = Plugin.RandoManager.CurrentMaxKarma;
            self.deathPersistentSaveData.karma = self.deathPersistentSaveData.karmaCap;

            Plugin.RandoManager.GiveLocation("Echo-" + ghost.value);

            Plugin.Singleton.rainWorld.progression.SaveProgressionAndDeathPersistentDataOfCurrentState(false, false);
        }

        /// <summary>
        /// Hacking for passage progress changes under certain settings
        /// </summary>
        private static void ILCycleCompleted(ILContext il)
        {
            ILCursor c = new(il);

            // Fake the "Passage Progress without Survivor" option if needed
            c.GotoNext(
                MoveType.After,
                x => x.MatchLdsfld(typeof(MMF).GetField(nameof(MMF.cfgSurvivorPassageNotRequired))),
                x => x.MatchCallOrCallvirt(out _)
            );

            c.EmitDelegate<Func<bool, bool>>(OverridePPwS);

            // Get local index of "integerTracker" (tracking Survivor passage)
            int survLoc = -1;
            c.GotoNext(
                x => x.MatchLdloc(out survLoc),
                x => x.MatchCallOrCallvirt(typeof(WinState.EndgameTracker)
                    .GetProperty(nameof(WinState.EndgameTracker.GoalAlreadyFullfilled)).GetGetMethod()));

            // Conditionally remove the hardcoded Survivor checks on other passages
            c.GotoNext(x => x.MatchRet());
            while (c.TryGotoNext(MoveType.After,
                       x => x.MatchLdloc(survLoc),
                       x => x.MatchCallOrCallvirt(typeof(WinState.EndgameTracker)
                           .GetProperty(nameof(WinState.EndgameTracker.GoalAlreadyFullfilled)).GetGetMethod())))
            {
                c.EmitDelegate(OverridePPwS);
            }

            return;

            static bool OverridePPwS(bool origVal)
            {
                return Plugin.RandomizerActive || origVal;
            }
        }

        /// <summary>
        /// Custom PPwS implementation that acts when the game checks if a passage is allowed to exist on the slugcat.
        /// </summary>
        private static bool WinStateOnTrackerAllowedOnSlugcat(On.WinState.orig_TrackerAllowedOnSlugcat orig,
            WinState.EndgameID trackerId, SlugcatStats.Name slugcat)
        {
            bool origVal = orig(trackerId, slugcat);
            if (!Plugin.RandomizerActive) return origVal;

            int PPwS = (int)RandoOptions.CurPPwSBehavior;
            bool hasSurvivor = Plugin.Singleton.Game?.GetStorySession?.saveState.deathPersistentSaveData.winState
                .GetTracker(WinState.EndgameID.Survivor, true).GoalFullfilled 
                               ?? true;

            bool PPwSVal = trackerId.value switch
            {
                // Always
                "Survivor" or "Pilgrim" or "Gourmand" => origVal,
                // If >= Disabled
                "Martyr" or "Mother" => (PPwS >= 1 || hasSurvivor) && origVal,
                // If >= Enabled
                "DragonSlayer" or "Friend" or "Traveller" or "Nomad" => (PPwS >= 2 || hasSurvivor) && origVal,
                // If == Bypassed
                "Hunter" or "Saint" or "Chieftain" or "Monk" or "Outlaw" or "Scholar" => 
                    (PPwS >= 3 || hasSurvivor) && origVal,
                _ => origVal
            };

            return PPwSVal;
        }

        /// <summary>
        /// Changes to trigger conditions for MSC RoomSpecificScripts
        /// </summary>
        private static void AddMSCRoomSpecificScriptIL(ILContext il)
        {
            ILCursor c = new(il);

            // --- Completely skip Artificer robo cutscene

            // Check if room is GW_A25 at 018F
            c.GotoNext(x => x.MatchLdstr("GW_A25"));
            // After hasRobo load at 01D8
            c.GotoNext(
                MoveType.After,
                x => x.MatchLdfld(typeof(SaveState).GetField(nameof(SaveState.hasRobo)))
            );
            // Tell check that we always have robo
            c.EmitDelegate(SkipArtificerRobo);

            // --- Stop Saint intro from triggering when start den is randomized

            // Check if room is SI_SAINTINTRO at 043D
            c.GotoNext(x => x.MatchLdstr("SI_SAINTINTRO"));
            // Load cycleNumber for checking at 045A
            c.GotoNext(
                MoveType.After,
                x => x.MatchLdfld(typeof(SaveState).GetField(nameof(SaveState.cycleNumber)))
            );
            // Tell game this isn't cycle 0 if randomizer using random starting location
            c.EmitDelegate(SkipSaintIntro);
            return;

            static bool SkipArtificerRobo(bool origVal)
            {
                return Plugin.RandomizerActive || origVal;
            }

            static int SkipSaintIntro(int cycleNumber)
            {
                return Plugin.RandomizerActive && RandoOptions.RandomizeSpawnLocation ? 1 : cycleNumber;
            }
        }

        private static bool _hasSeenArtyStart;

        /// <summary>
        /// Skip Artificer intro cutscene if player has already seen it
        /// </summary>
        private static void CutsceneArtificerUpdateIL(ILContext il)
        {
            ILCursor c = new(il);
            // After myRobot load at 0018
            c.GotoNext(
                MoveType.After,
                x => x.MatchLdfld(typeof(SaveState).GetField(nameof(SaveState.hasRobo)))
            );
            // Skip cutscene if we saw it instead of if robo is present
            c.EmitDelegate(SkipCutscene);

            // Jump further into method to dodge last call to Destroy()
            c.GotoNext(x =>
                x.MatchLdsfld(typeof(CutsceneArtificer.Phase).GetField(nameof(CutsceneArtificer.Phase.End))));
            // Before call to Destroy at 043A
            c.GotoNext(
                MoveType.Before,
                x => x.MatchLdarg(0),
                x => x.MatchCallOrCallvirt(
                    typeof(UpdatableAndDeletable).GetMethod(nameof(UpdatableAndDeletable.Destroy)))
            );
            c.MoveAfterLabels();
            // Mark cutscene as seen
            c.Emit(OpCodes.Ldarg_0);
            c.EmitDelegate(MarkSceneSeen);
            return;

            static bool SkipCutscene(bool origVal)
            {
                return Plugin.RandomizerActive ? _hasSeenArtyStart : origVal;
            }

            static void MarkSceneSeen(CutsceneArtificer self)
            {
                if (Plugin.RandomizerActive)
                {
                    _hasSeenArtyStart = true;
                    RainWorldGame.ForceSaveNewDenLocation(self.room.game, "GW_A24", true);
                }
            }
        }

        /// <summary>
        /// Allow the food quest to appear on the HUD for any Slugcat.
        /// </summary>
        private static void HUD_InitSinglePlayerHud(ILContext il)
        {
            ILCursor c = new(il);
            c.GotoNext(
                MoveType.After,
                x => x.MatchLdsfld(
                    typeof(MoreSlugcatsEnums.SlugcatStatsName).GetField(nameof(MoreSlugcatsEnums.SlugcatStatsName
                        .Gourmand))),
                x => x.MatchCallOrCallvirt(typeof(ExtEnum<SlugcatStats.Name>).GetMethod("op_Equality"))
            );
            c.MoveAfterLabels();
            c.EmitDelegate(YesItIsMeGourmand);
        }

        /// <summary>
        /// Allows all non-Gourmands to progress the food quest and collect the relevant checks.
        /// </summary>
        private static void PlayerSessionRecord_AddEat(ILContext il)
        {
            ILCursor c = new(il);
            for (int i = 0; i < 2; i++)
            {
                c.GotoNext(
                    MoveType.After,
                    x => x.MatchLdsfld(
                        typeof(MoreSlugcatsEnums.SlugcatStatsName).GetField(nameof(MoreSlugcatsEnums.SlugcatStatsName
                            .Gourmand))),
                    x => x.MatchCallOrCallvirt(typeof(ExtEnum<SlugcatStats.Name>).GetMethod("op_Equality"))
                );
                c.MoveAfterLabels();
                c.EmitDelegate(YesItIsMeGourmand);
            }

            // Allow popcorn seeds to count as popcorn plants (argument interception at 0231).
            c.GotoNext(x =>
                x.MatchCallOrCallvirt(
                    typeof(WinState).GetMethod(nameof(WinState.GourmandPassageRequirementAtIndex)))); // 0221
            c.GotoNext(MoveType.After,
                x => x.MatchLdfld(
                    typeof(AbstractPhysicalObject).GetField(nameof(AbstractPhysicalObject.type)))); // 022c

            c.EmitDelegate(TreatSeedsAsCobs);
            return;

            static AbstractPhysicalObject.AbstractObjectType TreatSeedsAsCobs(
                AbstractPhysicalObject.AbstractObjectType prev)
            {
                return Plugin.RandomizerActive
                       && ModManager.DLCShared
                       && prev == DLCSharedEnums.AbstractObjectType.Seed
                    ? AbstractPhysicalObject.AbstractObjectType.SeedCob
                    : prev;
            }
        }
        
        /// <summary>
        /// Make eggbug eggs count as eggbugs for food quest
        /// </summary>
        private static void PlayerSessionRecordOnAddEat(On.PlayerSessionRecord.orig_AddEat orig, 
            PlayerSessionRecord self, PhysicalObject eatenObject)
        {
            orig(self, eatenObject);
            if (Plugin.RandomizerActive 
                && ModManager.MSC
                && RandoOptions.UseFoodQuest
                && eatenObject.abstractPhysicalObject.type == AbstractPhysicalObject.AbstractObjectType.EggBugEgg)
            {
                // Code mostly copied from orig AddEat function
                WinState.GourFeastTracker tracker =
                    eatenObject.room?.game.GetStorySession?.saveState.deathPersistentSaveData.winState.GetTracker(
                        MoreSlugcatsEnums.EndgameID.Gourmand, true) as WinState.GourFeastTracker;
                // Skips for loop if tracker is null
                for (int i = 0; i < (tracker?.currentCycleProgress.Length ?? 0); i++)
                {
                    int num = WinState.GourmandPassageCreaturesAtIndexContains(CreatureTemplate.Type.EggBug, i);
                    if (num > 0)
                    {
                        if (tracker.currentCycleProgress[i] <= 0)
                        {
                            (eatenObject.room.game.Players[self.playerNumber].realizedCreature as Player)
                                .showKarmaFoodRainTime = 300;
                            eatenObject.room.PlaySound(MoreSlugcatsEnums.MSCSoundID.Karma_Pitch_Discovery, 0f, 1f,
                                0.9f + UnityEngine.Random.value * 0.3f);
                        }

                        tracker.currentCycleProgress[i] = num;
                    }
                }
            }
        }

        private static bool YesItIsMeGourmand(bool prev) =>
            (Plugin.RandomizerActive && RandoOptions.UseFoodQuest) || prev;

        /// <summary>
        /// Allow Spearmaster to eat mushrooms for the food quest, and detect spearing a neuron for Eat Neuron check
        /// </summary>
        private static void SpearmasterMushroomAddEat(ILContext il)
        {
            ILCursor c = new(il);

            c.GotoNext(x => x.MatchIsinst<Mushroom>());
            c.GotoNext(MoveType.After,
                x => x.MatchCallOrCallvirt(
                    typeof(UpdatableAndDeletable).GetMethod(nameof(UpdatableAndDeletable.Destroy))));

            c.Emit(OpCodes.Ldarg_0);
            c.Emit(OpCodes.Ldarg_1);
            c.EmitDelegate(Delegate);

            // Detect spearing neuron for Eat_Neuron check
            c.GotoNext(x => x.MatchIsinst<OracleSwarmer>());
            c.GotoNext(MoveType.After,
                x => x.MatchCallOrCallvirt(
                    typeof(UpdatableAndDeletable).GetMethod(nameof(UpdatableAndDeletable.Destroy))));

            c.Emit(OpCodes.Ldarg_0);
            c.EmitDelegate<Action<Spear>>(self => { IteratorHooks.EatenNeuron(self.thrownBy as Player); });
            return;

            static void Delegate(Spear self, PhysicalObject obj)
            {
                // Previous IL has already checked whether it's a live Spearmaster needle.
                if (Plugin.RandomizerActive
                    && self.room?.game.GetStorySession?.playerSessionRecords is PlayerSessionRecord[] records)
                {
                    records[((self.thrownBy as Player).abstractCreature.state as PlayerState).playerNumber].AddEat(obj);
                }
            }
        }

        /// <summary>
        /// Filter the next predicted food quest item to be accessible to the current slugcat
        /// </summary>
        private static void ILFoodQuestUpdateNextPredictedItem(ILContext il)
        {
            ILCursor c = new(il);

            ILLabel jump = null;
            c.GotoNext(
                MoveType.After,
                x => x.MatchLdloc(2),
                x => x.MatchCallOrCallvirt(out _),
                x => x.MatchLdcI4(0),
                x => x.MatchBgt(out jump)
            );

            c.Emit(OpCodes.Ldloc_2); // i
            c.EmitDelegate<Func<int, bool>>((i) =>
            {
                if (Plugin.ArchipelagoActive && RandoOptions.UseExpandedFoodQuest)
                {
                    return (ArchipelagoConnection.foodQuestAccessibility & (1L << i)) != 0;
                }

                // Returns whether the current slugcat can eat this food
                return Constants.SlugcatFoodQuestAccessibility[Plugin.RandoManager.currentSlugcat][i];
            });
            c.Emit(OpCodes.Brfalse, jump);
        }

        /// <summary>
        /// Add sprite name definitions for custom icon symbols
        /// </summary>
        private static string ItemSymbol_SpriteNameForItem(On.ItemSymbol.orig_SpriteNameForItem orig,
            AbstractPhysicalObject.AbstractObjectType itemType, int intData)
        {
            return itemType.value switch
            {
                "KarmaFlower" => "Symbol_KarmaFlower",
                "Spear" => intData == 4 ? "Symbol_PoisonSpear" : orig(itemType, intData),
                _ => orig(itemType, intData)
            };
        }

        /// <summary>
        /// Add color definitions for symbols that need them
        /// </summary>
        private static Color ItemSymbol_ColorForItem(On.ItemSymbol.orig_ColorForItem orig,
            AbstractPhysicalObject.AbstractObjectType itemType, int intdata)
        {
            return itemType.value switch
            {
                "SeedCob" => new Color(0.4117f, 0.1608f, 0.2275f),
                "KarmaFlower" => RainWorld.SaturatedGold,
                "Spear" => intdata == 4 ? new Color(0f, 1f, 1f) : orig(itemType, intdata),
                _ => orig(itemType, intdata)
            };
        }

        /// <summary>
        /// Restrict scavengers from taking certain objects from the ground on their own
        /// to avoid needed items for checks disappearing.
        /// </summary>
        private static int OnScavengerAICollectScore(On.ScavengerAI.orig_CollectScore_PhysicalObject_bool orig,
            ScavengerAI self, PhysicalObject obj, bool weaponFiltered)
        {
            int origValue = orig(self, obj, weaponFiltered);

            // Items are allowed to be a part of social events
            if (!Plugin.RandomizerActive
                && self.scavenger.room?.socialEventRecognizer.ItemOwnership(obj) is not null) return origValue;

            bool setNoValue = false;
            // Do not take unpicked flowers
            setNoValue |= RandoOptions.UseKarmaFlowerChecks
                          && obj is KarmaFlower flower
                          && flower.growPos is not null;
            // Do not take unique data pearls
            setNoValue |= RandoOptions.UsePearlChecks
                          && obj is DataPearl pearl
                          && DataPearl.PearlIsNotMisc(pearl.AbstractPearl.dataPearlType)
                          && pearl.grabbedBy.Count == 0; // Allowed to value already carried pearls

            return setNoValue ? 0 : origValue;
        }

        /// <summary>
        /// Restrict scavengers from taking certain objects from the ground on their own
        /// to avoid needed items for checks disappearing. 
        /// This only stops them from taking things they found, will not prevent player gifting them
        /// </summary>
        private static void CheckForScavengeItemsIL(ILContext il)
        {
            ILCursor c = new(il);
            int localForIterationVar = -1;

            // Find for loop iteration at 0102
            c.GotoNext(
                x => x.MatchCallOrCallvirt(
                    typeof(ItemTracker).GetProperty(nameof(ItemTracker.ItemCount)).GetGetMethod()),
                x => x.MatchBlt(out _)
            );
            c.GotoPrev(MoveType.Before,
                x => x.MatchLdloc(out localForIterationVar),
                x => x.MatchLdcI4(1),
                x => x.MatchAdd(),
                x => x.MatchStloc(localForIterationVar)
            );
            ILLabel continueJump = c.MarkLabel();

            // After assigning PickUpItemScore to a local at 0072
            c.GotoPrev(MoveType.After,
                x => x.MatchCallOrCallvirt(typeof(ScavengerAI).GetMethod(nameof(ScavengerAI.PickUpItemScore),
                    BindingFlags.Instance | BindingFlags.NonPublic)),
                x => x.MatchStloc(out _)
            );

            // Emit a conditional jump to the next loop iteration if the current item should not be scavenged
            c.Emit(OpCodes.Ldarg_0);
            c.Emit(OpCodes.Ldloc, localForIterationVar);
            c.EmitDelegate(ShouldNotScavengeItem);
            c.Emit(OpCodes.Brtrue, continueJump);
            return;

            static bool ShouldNotScavengeItem(ScavengerAI self, int j)
            {
                if (!Plugin.RandomizerActive) return false;

                PhysicalObject obj = self.itemTracker.GetRep(j).representedItem.realizedObject;
                // Do not take unpicked flowers
                if (RandoOptions.UseKarmaFlowerChecks
                    && obj is KarmaFlower flower
                    && flower.growPos is not null)
                {
                    return true;
                }

                // Do not take unique data pearls
                if (RandoOptions.UsePearlChecks
                    && obj is DataPearl pearl
                    && DataPearl.PearlIsNotMisc(pearl.AbstractPearl.dataPearlType))
                {
                    return true;
                }

                return false;
            }
        }

        private static int AbstractCreatureOnGetKarmicPotential(Func<AbstractCreature, int> orig, AbstractCreature self)
        {
            return Plugin.RandomizerActive && RandoOptions.LoadedOptions.useScavengerKarma
                ? Mathf.Clamp(Plugin.RandoManager.ScavKarma - self.RemovedKarma, 0, 5) 
                : orig(self);
        }
        
        /// <summary>
        /// Greatly increase the chance of a pup spawning while the passage is still needed.
        /// </summary>
        private static void WorldOnSpawnPupNPCs(ILContext il)
        {
            ILCursor c = new(il);

            c.GotoNext(MoveType.After, x => x.MatchLdfld(typeof(Region.RegionParams)
                .GetField(nameof(Region.RegionParams.slugPupSpawnChance))));

            c.Emit(OpCodes.Ldarg_0); // this
            c.Emit(OpCodes.Ldloc_0); // num (# of pups in room)
            c.EmitDelegate(ModifyPupChances);
            
            return;
            
            static float ModifyPupChances(float origVal, World self, int curPupCount)
            {
                bool hasMother = ModManager.MSC && (self.game.GetStorySession.saveState.deathPersistentSaveData.winState
                    .GetTracker(MoreSlugcatsEnums.EndgameID.Mother, false)?.GoalFullfilled ?? false);
                if (Plugin.RandomizerActive && !hasMother && curPupCount == 0)
                {
                    return origVal + 0.7f;
                }

                return origVal;
            }
        }
    }
}