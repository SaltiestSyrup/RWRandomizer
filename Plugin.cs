using BepInEx;
using MoreSlugcats;
using RainWorldRandomizer.Generation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using RainWorldRandomizer.Menu;
using RainWorldRandomizer.SaveData;

namespace RainWorldRandomizer
{
    [BepInDependency("rwmodding.coreorg.rk", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("franklygd.extendedcollectiblestracker", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("aissurtievos.improvedcollectiblestracker", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("slime-cubed.devconsole", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInPlugin(PLUGIN_GUID, PLUGIN_NAME, PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PLUGIN_GUID = "salty_syrup.check_randomizer_beta";
        public const string PLUGIN_NAME = "Randomizer BETA";
        public const string PLUGIN_VERSION = "1.7.0";

        internal static BepInEx.Logging.ManualLogSource Log;

        public static Plugin Singleton;
        public static ManagerBase RandoManager = null;

        private static List<LogicAddon> _logicAddons = [];

        // A map of every region to its display name
        public static Dictionary<string, string> RegionNamesMap = [];

        // A map of the 'correct' region acronyms for each region depending on current slugcat
        public static Dictionary<SlugcatStats.Name, Dictionary<string, string>> ProperRegionMap = [];
        public static Dictionary<string, RegionGate.GateRequirement[]> DefaultGateRequirements = [];

        public static bool RandomizerActive
        {
            get { return RandoManager?.isRandomizerActive is true; }
        }

        public static bool ArchipelagoActive
        {
            get { return RandoManager is ManagerArchipelago; }
        }

        public static ManagerArchipelago ArchipelagoManager
        {
            get { return RandoManager as ManagerArchipelago; }
        }

        public static ManagerVanilla VanillaManager
        {
            get { return RandoManager as ManagerVanilla; }
        }

        public static ModManager.Mod Mod
        {
            get { return ModManager.ActiveMods.First(m => m.id == PLUGIN_GUID); }
        }

        /// <summary>Whether there are any third-party regions.</summary>
        public static bool AnyThirdPartyRegions
        {
            get
            {
                return RegionNamesMap.Keys
                    .Except(
                    [
                        "CC", "CL", "DM", "DS", "GW", "HI", "HR", "LC", "LF", "LM", "MS",
                        "OE", "RM", "SB", "SH", "SI", "SL", "SS", "SU", "UG", "UW", "VS",
                        "WVWA", "WVWB", "WRRA", "WPGA", "WARA", "WARB", "WARC", "WARD",
                        "WARE", "WARF", "WARG", "WMPA", "WAUA", "WBLA", "WPTA", "WRFA",
                        "WRFB", "WRSA", "WSKA", "WSKB", "WSKC", "WSKD", "WTDA", "WTDB",
                        "WORA", "WDSR", "WGWR", "WHIR", "WSSR", "WSUR",
                    ])
                    .Any();
            }
        }

        private OptionsMenu options;

        // Queue of pending notifications to be sent to the player in-game
        private static Queue<MessageText> _notifQueue = new();

        public RainWorld rainWorld;
        private WeakReference<RainWorldGame> _game = new(null);

        public RainWorldGame Game
        {
            get { return _game.TryGetTarget(out RainWorldGame g) ? g : null; }
            set { _game = new WeakReference<RainWorldGame>(value); }
        }

        // --- LOADING STEPS ---

        public void OnEnable()
        {
            // Register Enums
            RandomizerEnums.RegisterAllValues();
            Log = Logger;

            if (Singleton == null)
            {
                Singleton = this;
            }
            else
            {
                // Something has gone terribly wrong
                Log.LogFatal("Tried to initialize multiple instances of main class!");
                return;
            }

            options = new OptionsMenu();

            // Create hooks
            try
            {
                CollectTokenHandler.ApplyHooks();
                MenuHooks.ApplyHooks();
                TokenCachePatcher.ApplyHooks();

                GameLoopHooks.ApplyHooks();
                PlayerHooks.ApplyHooks();
                MiscHooks.ApplyHooks();
                IteratorHooks.ApplyHooks();
                SpearmasterCutscenes.ApplyHooks();
                SleepScreenHooks.ApplyHooks();
                FlowerCheckHandler.ApplyHooks();
                SaveDataHooks.ApplyHooks();

                LocationColorizer.ApplyHooks();
                TrapsHandler.ApplyHooks();
                DeathLinkHandler.ApplyHooks();

                On.RainWorld.UnloadResources += UnloadResources;
                On.RainWorld.LoadModResources += LoadResources;
                On.RainWorld.OnModsInit += OnModsInit;
                On.RainWorld.PostModsInit += PostModsInit;
                On.ExtEnumInitializer.InitTypes += OnInitExtEnumTypes;
                On.StaticWorld.InitStaticWorld += OnInitStaticWorld;

                if (ExtCollectibleTrackerComptability.Enabled)
                {
                    ExtCollectibleTrackerComptability.ApplyHooks();
                }

                if (ImprovedCollectibleTrackerCompat.Enabled)
                {
                    ImprovedCollectibleTrackerCompat.ApplyHooks();
                }

                WatcherIntegration.EntryPoint.ApplyHooks();
            }
            catch (Exception e)
            {
                Log.LogError(e);
            }
        }

        public void OnDisable()
        {
            // Deregister Enums
            RandomizerEnums.UnregisterAllValues();

            // Remove hooks
            try
            {
                CollectTokenHandler.RemoveHooks();
                MenuHooks.RemoveHooks();
                TokenCachePatcher.RemoveHooks();

                GameLoopHooks.RemoveHooks();
                PlayerHooks.RemoveHooks();
                MiscHooks.RemoveHooks();
                IteratorHooks.RemoveHooks();
                SpearmasterCutscenes.RemoveHooks();
                SleepScreenHooks.RemoveHooks();
                FlowerCheckHandler.RemoveHooks();
                SaveDataHooks.RemoveHooks();

                LocationColorizer.RemoveHooks();
                TrapsHandler.RemoveHooks();
                DeathLinkHandler.RemoveHooks();

                On.RainWorld.UnloadResources -= UnloadResources;
                On.RainWorld.LoadModResources -= LoadResources;
                On.RainWorld.OnModsInit -= OnModsInit;
                On.RainWorld.PostModsInit -= PostModsInit;
                On.ExtEnumInitializer.InitTypes -= OnInitExtEnumTypes;
                On.StaticWorld.InitStaticWorld -= OnInitStaticWorld;

                WatcherIntegration.EntryPoint.RemoveHooks();
            }
            catch (Exception e)
            {
                Log.LogError(e);
            }
        }

        public void UnloadResources(On.RainWorld.orig_UnloadResources orig, RainWorld self)
        {
            orig(self);
            Futile.atlasManager.UnloadAtlas("Atlases/randomizer");
        }

        public void LoadResources(On.RainWorld.orig_LoadModResources orig, RainWorld self)
        {
            orig(self);
            Futile.atlasManager.LoadAtlas("Atlases/randomizer");
            Futile.atlasManager.LoadImage("illustrations/randomizerpage");
            Futile.atlasManager.LoadImage("illustrations/inv_neutral");
            Futile.atlasManager.LoadImage("illustrations/inv_agony");
            Futile.atlasManager.LoadImage("illustrations/inv_blush");
            Futile.atlasManager.LoadImage("illustrations/inv_tired");
            Futile.atlasManager.LoadImage("illustrations/inv_angy");
            Futile.atlasManager.LoadImage("illustrations/inv_emotion");
            Futile.atlasManager.LoadImage("illustrations/inv_dead");
            Futile.atlasManager.LoadImage("illustrations/inv_thonk");
            Futile.atlasManager.LoadImage("illustrations/inv_ditto");
            Futile.atlasManager.LoadImage("illustrations/inv_glitch");
            Futile.atlasManager.LoadImage("illustrations/import_scug");
            // Texture2D texture2D = new(0, 0);
            // texture2D.LoadRawTextureData(File.ReadAllBytes(AssetManager.ResolveFilePath("illustrations/randomizerpage.png")));
            // texture2D.filterMode = FilterMode.Point;
            // Futile.atlasManager.LoadAtlasFromTexture("randomizerpage", texture2D, false);

            // If you try to load an already loaded AssetBundle,
            // a message gets logged to exceptionLog.txt but no exception is actually thrown.
            if (AssetBundle.GetAllLoadedAssetBundles().Any(a => a.name == "rando")) return;

            AssetBundle assetBundle = AssetBundle.LoadFromFile(AssetManager.ResolveFilePath("AssetBundles/rando"));
            self.Shaders.Add("Rando.WarpTear",
                FShader.CreateShader("Rando.WarpTear",
                    assetBundle.LoadAsset<Shader>("Assets/Shaders/RandoWarpTear.shader")));
        }

        public void OnModsInit(On.RainWorld.orig_OnModsInit orig, RainWorld self)
        {
            orig(self);
            Log.LogInfo("Init Randomizer Mod");

            rainWorld = self;

            try
            {
                MachineConnector.SetRegisteredOI(PLUGIN_GUID, options);
            }
            catch (Exception e)
            {
                Log.LogError(e);
            }

            Constants.InitializeConstants();
            CustomRegionCompatability.Init();
            _logicAddons.Clear();
        }

        public void PostModsInit(On.RainWorld.orig_PostModsInit orig, RainWorld self)
        {
            orig(self);

            RegionNamesMap.Clear();
            foreach (string regionShort in Region.GetFullRegionOrder())
            {
                RegionNamesMap.Add(regionShort, Region.GetRegionFullName(regionShort, null));
            }

            // Don't even need to save this, it's stored in the addon list
            if (ModManager.MSC) _ = new InvCompat();
            if (ModManager.Watcher) _ = new WatcherCompat();
        }

        /// <summary>
        /// Initialize custom <see cref="ExtEnumType"/>s
        /// </summary>
        public void OnInitExtEnumTypes(On.ExtEnumInitializer.orig_InitTypes orig)
        {
            orig();
            RandomizerEnums.InitExtEnumTypes();
        }

        /// <summary>
        /// Hook for inits that need to run after <see cref="StaticWorld"/> is initialized
        /// </summary>
        private static void OnInitStaticWorld(On.StaticWorld.orig_InitStaticWorld orig)
        {
            orig();
            AccessRuleConstants.InitConstants();
            CustomLogicBuilder.ClearDefinedLogic();

            CustomLogicBuilder.InitNewSlugcats([.. Constants.CompatibleSlugcats]);

            // Make the logic time
            CustomLogicBuilder.DefineLogic();
            foreach (LogicAddon addon in _logicAddons) addon.DefineLogic();

            if (DevConsoleCompatibility.Enabled)
                DevConsoleCompatibility.RegisterCommands();
        }

        // --- HELPERS ---

        public static void AddLogicAddon(LogicAddon addon) => _logicAddons.Add(addon);

        public static AbstractPhysicalObject ItemToAbstractObject(Unlock.Item item, Room spawnRoom)
        {
            AbstractPhysicalObject output = ItemToAbstractObject(item, spawnRoom.game.world, spawnRoom.abstractRoom);

            if (output == null)
            {
                Log.LogError($"Failed to provide abstract object with id {item.id} of type {item.type}");
            }

            return output;
        }

        public static AbstractPhysicalObject ItemToAbstractObject(Unlock.Item item, World world, AbstractRoom spawnRoom)
        {
            if (item.name == "" || spawnRoom == null || world.game == null)
            {
                Log.LogError("ItemToAbstractObject did not receive valid world conditions");
                return null;
            }

            switch (item.type)
            {
                // Spearmaster Pearl
                case DataPearl.AbstractDataPearl.DataPearlType itemPearlType 
                    when itemPearlType == MoreSlugcatsEnums.DataPearlType.Spearmasterpearl:
                    
                    return new SpearMasterPearl.AbstractSpearMasterPearl(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), -1, -1, null);
                // Specific Pearl
                case DataPearl.AbstractDataPearl.DataPearlType itemPearlType:
                    
                    return new DataPearl.AbstractDataPearl(world, AbstractPhysicalObject.AbstractObjectType.DataPearl,
                        null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), -1, -1, null,
                        itemPearlType);
                // Generic Pearl
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when itemObjectType == AbstractPhysicalObject.AbstractObjectType.DataPearl:
                    
                    return new DataPearl.AbstractDataPearl(world, AbstractPhysicalObject.AbstractObjectType.DataPearl,
                        null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), -1, -1, null,
                        DataPearl.AbstractDataPearl.DataPearlType.Misc);
                // Various spear types are all still "Spear"
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when itemObjectType == AbstractPhysicalObject.AbstractObjectType.Spear:
                    
                    return new AbstractSpear(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(),
                        item.id is "FireSpear" or "ExplosiveSpear", item.id == "ElectricSpear")
                    {
                        poison = item.id is "PoisonSpear" ? 1 : 0,
                        poisonHue = UnityEngine.Random.value,
                        // Whether the spear is a hell spear is solely determined by whether it has a hue assigned
                        hue = item.id is "HellSpear"
                            ? Mathf.Lerp(0.35f, 0.6f, RWCustom.Custom.ClampedRandomVariation(0.5f, 0.5f, 2f))
                            : 0f
                    };
                // Lillypuck
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when ModManager.DLCShared && itemObjectType == DLCSharedEnums.AbstractObjectType.LillyPuck:
                    
                    return new LillyPuck.AbstractLillyPuck(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), 3, -1, -1, null);
                // Bubble Fruit
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when itemObjectType == AbstractPhysicalObject.AbstractObjectType.WaterNut:
                    
                    return new WaterNut.AbstractWaterNut(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), -1, -1, null, false);
                // Blue / Rot Fruit
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when itemObjectType == AbstractPhysicalObject.AbstractObjectType.DangleFruit:
                    
                    return new DangleFruit.AbstractDangleFruit(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), -1, -1,
                        item.id == "RotFruit", null);
                // Beehive
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when itemObjectType == AbstractPhysicalObject.AbstractObjectType.SporePlant:
                    
                    return new SporePlant.AbstractSporePlant(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), -1, -1, null, false,
                        true);
                // Graffiti Bomb
                case AbstractPhysicalObject.AbstractObjectType itemObjectType when ModManager.Watcher &&
                    itemObjectType == AbstractPhysicalObject.AbstractObjectType.GraffitiBomb:
                    
                    return new GraffitiBomb.AbstractGraffitiBomb(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), -1, -1, null);
                // Handles all generic consumables
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when AbstractConsumable.IsTypeConsumable(itemObjectType):
                    
                    return new AbstractConsumable(world, itemObjectType, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), -1, -1, null);
                // Vulture Mask
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when itemObjectType == AbstractPhysicalObject.AbstractObjectType.VultureMask:
                {
                    EntityID newID = world.game.GetNewID();
                    return new VultureMask.AbstractVultureMask(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), newID, newID.RandomSeed, false);
                }
                // Bubble Weed
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when itemObjectType == AbstractPhysicalObject.AbstractObjectType.BubbleGrass:
                    
                    return new BubbleGrass.AbstractBubbleGrass(world, null,
                            new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), 1f, -1, -1, null)
                        { isConsumed = false };
                // Eggbug Egg
                case AbstractPhysicalObject.AbstractObjectType itemObjectType
                    when itemObjectType == AbstractPhysicalObject.AbstractObjectType.EggBugEgg:
                    
                    return new EggBugEgg.AbstractBugEgg(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(),
                        Mathf.Lerp(-0.15f, 0.1f, RWCustom.Custom.ClampedRandomVariation(0.5f, 0.5f, 2f)));
                // Fire Egg
                case AbstractPhysicalObject.AbstractObjectType itemObjectType 
                    when ModManager.MSC && itemObjectType == MoreSlugcatsEnums.AbstractObjectType.FireEgg:
                    
                    return new FireEgg.AbstractBugEgg(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(), 
                        Mathf.Lerp(0.35f, 0.6f, RWCustom.Custom.ClampedRandomVariation(0.5f, 0.5f, 2f)));
                // Joke Rifle
                case AbstractPhysicalObject.AbstractObjectType itemObjectType 
                    when ModManager.MSC && itemObjectType == MoreSlugcatsEnums.AbstractObjectType.JokeRifle:
                    
                    return new JokeRifle.AbstractRifle(world, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID(),
                        JokeRifle.AbstractRifle.AmmoType.Rock);
                // Default case
                case AbstractPhysicalObject.AbstractObjectType itemObjectType:
                    
                    return new AbstractPhysicalObject(world, itemObjectType, null,
                        new WorldCoordinate(spawnRoom.index, -1, -1, 0), world.game.GetNewID());
                default:
                    Log.LogError($"Item type \"{item.type}\" is not a valid object type");
                    return null;
            }
        }

        /// <summary>
        /// Returns the requirements for a gate based on found items and settings
        /// </summary>
        /// <param name="gateName">The gate to get the requirements of</param>
        public static RegionGate.GateRequirement[] GetGateRequirement(string gateName)
        {
            bool hasKeyForGate = RandoManager.IsGateOpen(gateName) ?? false;
            RegionGate.GateRequirement[] newRequirements =
                DefaultGateRequirements.TryGetValue(gateName, out RegionGate.GateRequirement[] v)
                    ? (RegionGate.GateRequirement[])v.Clone()
                    : [RegionGate.GateRequirement.OneKarma, RegionGate.GateRequirement.OneKarma];
            RegionGate.GateRequirement[] origRequirements = (RegionGate.GateRequirement[])newRequirements.Clone();

            // Change default Metropolis gate karma
            if (gateName.Equals("GATE_UW_LC") 
                && RandoManager is not ManagerArchipelago
                && RandoOptions.ForceOpenMetropolis
                && RandoManager.currentSlugcat != MoreSlugcatsEnums.SlugcatStatsName.Artificer)
            {
                origRequirements[0] = RegionGate.GateRequirement.FiveKarma;
                newRequirements[0] = RegionGate.GateRequirement.FiveKarma;
            }

            // Decide gate behavior
            RandoOptions.GateBehavior gateBehavior;
            if (RandoManager is ManagerArchipelago)
            {
                gateBehavior = RandoOptions.CurGateBehavior;
            }
            else if (RandoOptions.StartMinimumKarma)
            {
                gateBehavior = RandoOptions.GateBehavior.OnlyKey;
            }
            else
            {
                gateBehavior = RandoOptions.GateBehavior.KeyAndKarma;
            }

            // Apply behavior
            switch (gateBehavior)
            {
                case RandoOptions.GateBehavior.OnlyKey:
                    if (hasKeyForGate)
                    {
                        newRequirements[0] = RegionGate.GateRequirement.OneKarma;
                        newRequirements[1] = RegionGate.GateRequirement.OneKarma;
                    }
                    else
                    {
                        newRequirements[0] = RegionGate.GateRequirement.DemoLock;
                        newRequirements[1] = RegionGate.GateRequirement.DemoLock;
                    }

                    break;
                case RandoOptions.GateBehavior.KeyAndKarma:
                    if (!hasKeyForGate)
                    {
                        newRequirements[0] = RegionGate.GateRequirement.DemoLock;
                        newRequirements[1] = RegionGate.GateRequirement.DemoLock;
                    }

                    break;
                case RandoOptions.GateBehavior.KeyOrKarma:
                    if (hasKeyForGate)
                    {
                        newRequirements[0] = RegionGate.GateRequirement.OneKarma;
                        newRequirements[1] = RegionGate.GateRequirement.OneKarma;
                    }

                    break;
                case RandoOptions.GateBehavior.OnlyKarma:
                    // Nothing to be done here, use vanilla mechanics
                    hasKeyForGate = true;
                    break;
            }

            // Force open relevant gates
            if (Constants.ForceOpenGates.Contains(gateName))
            {
                newRequirements[0] = RegionGate.GateRequirement.OneKarma;
                newRequirements[1] = RegionGate.GateRequirement.OneKarma;
            }

            // Ensure proper Metro gate behavior for Arty
            if (ModManager.MSC)
            {
                if (origRequirements[0] == MoreSlugcatsEnums.GateRequirement.RoboLock && hasKeyForGate)
                    newRequirements[0] = origRequirements[0];
                if (origRequirements[1] == MoreSlugcatsEnums.GateRequirement.RoboLock && hasKeyForGate)
                    newRequirements[1] = origRequirements[1];
                if (gateName == "GATE_SB_OE"
                    && RandoManager.currentSlugcat == MoreSlugcatsEnums.SlugcatStatsName.Gourmand
                    && !RandoManager.GivenMark)
                {
                    newRequirements[0] = MoreSlugcatsEnums.GateRequirement.OELock;
                    newRequirements[1] = MoreSlugcatsEnums.GateRequirement.OELock;
                }
            }

            return newRequirements;
        }

        /// <summary>
        /// Update <see cref="PlayerProgression.karmaLocks"></see> to accurately reflect current randomizer state.
        /// Used for <see cref="HUD.Map"/> displaying karma gates
        /// </summary>
        public static void UpdateKarmaLocks()
        {
            for (int i = 0; i < Singleton.rainWorld.progression.karmaLocks.Length; i++)
            {
                string[] split = Regex.Split(Singleton.rainWorld.progression.karmaLocks[i], " : ");

                RegionGate.GateRequirement[] newRequirements = GetGateRequirement(split[0]);
                split[1] = newRequirements[0].value;
                split[2] = newRequirements[1].value;

                Singleton.rainWorld.progression.karmaLocks[i] = string.Join(" : ", split);
            }
        }

        public static void QueueNotify(MessageText msg)
        {
            _notifQueue.Enqueue(msg);
        }

        public static void DisplayNextNotification()
        {
            if (_notifQueue.Count > 0)
            {
                if (RandoOptions.DisableNotificationQueue)
                {
                    _notifQueue.Dequeue();
                }
                else if (RandoOptions.legacyNotifications.Value)
                {
                    Singleton.DisplayLegacyNotification();
                }
                else if (MenuHooks.CurrentChatLog is not null)
                {
                    MenuHooks.CurrentChatLog.AddMessage(_notifQueue.Dequeue());
                }
            }
        }

        public void DisplayLegacyNotification()
        {
            if (Game == null) return;

            // If there are several messages waiting, move through them quicker
            bool hurry = _notifQueue.Count > 3;
            // If we have any pending messages and are in the actual game loop

            if (Game.session.Players[0]?.realizedCreature?.room != null
                && Game.cameras[0].hud?.textPrompt?.messages.Count < 1
                && Game.manager.currentMainLoop.ID == ProcessManager.ProcessID.Game)

            {
                string message = string.Join("", _notifQueue.Dequeue().strings);
                if (message.Contains("//"))
                {
                    string[] split = Regex.Split(message, "//");
                    Game.cameras[0].hud.textPrompt.AddMessage(split[0], 0, hurry ? 60 : 120, false, true, 100f,
                        [new MultiplayerUnlocks.SandboxUnlockID(split[1])]);
                }
                else
                {
                    Game.cameras[0].hud.textPrompt.AddMessage(message, 0, hurry ? 60 : 120, false, false);
                }

                if (!hurry)
                {
                    Game.session.Players[0].realizedCreature.room.PlaySound(SoundID.MENU_Passage_Button, 0, 1f, 1f);
                }
            }
        }

        public static string GateToString(string gate, SlugcatStats.Name slugcat)
        {
            string[] gateSplit = Regex.Split(gate, "_");
            if (gateSplit.Length < 3) return gate;

            string properAcro1 = ProperRegionMap[slugcat].ContainsKey(gateSplit[1])
                ? ProperRegionMap[slugcat][gateSplit[1]]
                : "";
            string properAcro2 = ProperRegionMap[slugcat].ContainsKey(gateSplit[2])
                ? ProperRegionMap[slugcat][gateSplit[2]]
                : "";
            string name1 = RegionNamesMap.TryGetValue(properAcro1, out var reg1) ? reg1 : "nullRegion";
            string name2 = RegionNamesMap.TryGetValue(properAcro2, out var reg2) ? reg2 : "nullRegion";
            string output = gate switch
            {
                "GATE_SS_UW" => "Five Pebbles <-> The Wall",
                "GATE_UW_SS" => "Five Pebbles <-> Underhang",
                _ => $"{name1} <-> {name2}",
            };
            if (Constants.OneWayGates.TryGetValue(gate, out bool oneWay))
            {
                output = $"{name1}" +
                         $" {(oneWay ? "<-" : "->")} " +
                         $"{name2}";
            }

            return output;
        }

        public static string GateToShortString(string gate, SlugcatStats.Name slugcat)
        {
            string[] gateSplit = Regex.Split(gate, "_");
            if (gateSplit.Length < 3) return gate;

            string output = $"{gateSplit[1]} <-> {gateSplit[2]}";

            if (Constants.OneWayGates.ContainsKey(gate))
            {
                output = $"{gateSplit[1]} {(Constants.OneWayGates[gate] ? "<-" : "->")} {gateSplit[2]}";
            }

            return output;
        }

        /// <summary>
        /// Populate the proper region map for a given slugcat.
        /// This operation is extremely costly, avoid calling until a loading screen or something when this is needed.
        /// </summary>
        public static void SetupProperRegionMap(SlugcatStats.Name slugcat)
        {
            // It's the GetProperRegionAcronym that's the costly part.
            // It loops through the entire world folder and reads in every single equivalences file.
            // This combined with needing to do it once for each region makes this function
            // take up to 5 seconds with both DLCs enabled.
            if (ProperRegionMap.ContainsKey(slugcat)) return;

            ProperRegionMap[slugcat] = [];
            foreach (string region in Region.GetFullRegionOrder()
                         .Where(region => !ProperRegionMap[slugcat].ContainsKey(region)))
            {
                ProperRegionMap[slugcat][region] =
                    Region.GetProperRegionAcronym(SlugcatStats.SlugcatToTimeline(slugcat), region);
            }
        }
    }
}