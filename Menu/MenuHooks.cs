using Menu;
using System;
using System.Reflection;
using Menu.Remix.MixedUI;
using MonoMod.RuntimeDetour;
using RWCustom;
using UnityEngine;

namespace RainWorldRandomizer.Menu
{
    public static class MenuHooks
    {
        private static bool displayScrollMenu;
        public static bool FocusablesLocked;
        
        private static WeakReference<SimpleButton> _spoilerButton = new(null);
        public static SimpleButton SpoilerButton
        {
            get { return _spoilerButton.TryGetTarget(out SimpleButton button) ? button : null; }
            set { _spoilerButton.SetTarget(value); }
        }
        private static WeakReference<SpoilerMenu> _spoilerMenu = new(null);
        public static SpoilerMenu SpoilerMenu
        {
            get { return _spoilerMenu.TryGetTarget(out SpoilerMenu menu) ? menu : null; }
            set { _spoilerMenu.SetTarget(value); }
        }
        private static WeakReference<TextClientMenu> _textClientMenu = new(null);
        public static TextClientMenu TextClientMenu
        {
            get { return _textClientMenu.TryGetTarget(out TextClientMenu menu) ? menu : null; }
            set { _textClientMenu.SetTarget(value); }
        }
        private static WeakReference<PendingItemsDisplay> _pendingItemsDisplay = new(null);
        public static PendingItemsDisplay PendingItemsDisplay
        {
            get { return _pendingItemsDisplay.TryGetTarget(out PendingItemsDisplay menu) ? menu : null; }
            set { _pendingItemsDisplay.SetTarget(value); }
        }
        private static WeakReference<ChatLog> _chatLog = new(null);
        public static ChatLog CurrentChatLog
        {
            get { return _chatLog.TryGetTarget(out ChatLog g) ? g : null; }
            set { _chatLog = new WeakReference<ChatLog>(value); }
        }

        public static void ApplyHooks()
        {
            On.Menu.MainMenu.ctor += MainMenuOnCtor;
            On.Menu.PauseMenu.ctor += OnPauseMenuCtor;
            On.Menu.PauseMenu.Singal += OnMenuSignal;
            On.Menu.PauseMenu.ShutDownProcess += OnMenuShutdownProcess;
            On.Menu.PauseMenu.SpawnExitContinueButtons += OnSpawnExitContinueButtons;
            On.Menu.PauseMenu.SpawnConfirmButtons += OnSpawnConfirmButtons;
            On.HUD.HUD.InitSinglePlayerHud += OnInitSinglePlayerHud;

            _ = new Hook(typeof(UIfocusable)
                    .GetProperty(nameof(UIfocusable.CurrentlyFocusableMouse), 
                        BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetGetMethod(true),
                UIfocusableOnGetCurrentlyFocusableMouse);
        }
        
        public static void RemoveHooks()
        {
            On.Menu.PauseMenu.ctor -= OnPauseMenuCtor;
            On.Menu.PauseMenu.Singal -= OnMenuSignal;
            On.Menu.PauseMenu.ShutDownProcess -= OnMenuShutdownProcess;
            On.Menu.PauseMenu.SpawnExitContinueButtons -= OnSpawnExitContinueButtons;
            On.Menu.PauseMenu.SpawnConfirmButtons -= OnSpawnConfirmButtons;
            On.HUD.HUD.InitSinglePlayerHud -= OnInitSinglePlayerHud;
        }
        
        private static void MainMenuOnCtor(On.Menu.MainMenu.orig_ctor orig, MainMenu self, ProcessManager manager, bool showRegionSpecificBkg)
        {
            orig(self, manager, showRegionSpecificBkg);
            
            float buttonWidth = MainMenu.GetButtonWidth(self.CurrLang);
            Vector2 pos = new Vector2(683f - buttonWidth / 2f, 0f);
            Vector2 size = new Vector2(buttonWidth, 30f);
            
            self.AddMainMenuButton(new SimpleButton(self, self.pages[0], self.Translate("RANDOMIZER"), "RANDOMIZER", pos, size),
                RandomizerButtonPressed, self.mainMenuButtons.Count - 1);
            
            return;

            void RandomizerButtonPressed()
            {
                self.PlaySound(SoundID.MENU_Switch_Page_In);
                self.manager.RequestMainProcessSwitch(RandomizerEnums.ProcessID.RandomizerMenu);
            }
        }

        private static void OnPauseMenuCtor(On.Menu.PauseMenu.orig_ctor orig, PauseMenu self, ProcessManager manager, RainWorldGame game)
        {
            orig(self, manager, game);
            if (!Plugin.RandomizerActive) return;

            // Control scheme display is just in the way
            self.controlMap.RemoveSprites();
            
            Vector2 screenSize = manager.rainWorld.screenSize;

            float xOffset = Custom.GetScreenOffsets()[0] / 2 + screenSize.x > 1280 ? 120f : 40f;
            
            // AP Menus
            if (Plugin.RandoManager is ManagerArchipelago)
            {
                // Connect Status
                ConnectionStatusDisplay connectStatusDisplay = new(self, self.pages[0],
                    new Vector2(screenSize.x / 2f, screenSize.y - 20f));
                self.pages[0].subObjects.Add(connectStatusDisplay);
                
                // Text Client
                try
                {
                    TextClientMenu = new TextClientMenu(self, self.pages[0],
                        new Vector2(xOffset, screenSize.y - (screenSize.y * 0.75f) - 70f));
                    self.pages[0].subObjects.Add(TextClientMenu);
                    xOffset += TextClientMenu.size.x + 10f;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Failed to initialize text client");
                    Plugin.Log.LogError(e);
                }
            }
            
            // Gate Summary Menu
            RectangularMenuObject gateDisplay;
            if (RandoOptions.useGateMap.Value && (Plugin.RandoManager is ManagerArchipelago || !Plugin.AnyThirdPartyRegions))
            {
                // Gate Map
                gateDisplay = new GateMapDisplay(self, self.pages[0],
                    new Vector2(xOffset, screenSize.y - (GateMapDisplay.Scug is "Watcher" ? 310f : 250f) - 60f));
            }
            else
            {
                // Gate List
                gateDisplay = new GatesDisplay(self, self.pages[0],
                    new Vector2(xOffset, screenSize.y - 60f));
            }

            self.pages[0].subObjects.Add(gateDisplay);
            
            // Item Menus
            if (Plugin.RandoManager.itemDeliveryQueue.Count > 0)
            {
                PendingItemsDisplay = new(self, self.pages[0],
                    new Vector2(xOffset, screenSize.y - gateDisplay.size.y - 80f));
                self.pages[0].subObjects.Add(PendingItemsDisplay);
            }
            else { PendingItemsDisplay = null; }

            if (CurrentBuffsDisplay.AnyBuffsToDisplay)
            {
                xOffset += PendingItemsDisplay?.size.x + 10f ?? 0f;
                CurrentBuffsDisplay buffsDisplay = new(self, self.pages[0],
                    new Vector2(xOffset, screenSize.y - gateDisplay.size.y - 80f));
                self.pages[0].subObjects.Add(buffsDisplay);
            }
        }

        private static void OnMenuShutdownProcess(On.Menu.PauseMenu.orig_ShutDownProcess orig, PauseMenu self)
        {
            displayScrollMenu = false;
            TextClientMenu?.Remove();
            if (SpoilerMenu != null)
            {
                SpoilerMenu?.RemoveSprites();
                self.pages[0].RemoveSubObject(SpoilerMenu);
                SpoilerMenu = null;
            }
            
            orig(self);
        }

        private static void OnSpawnExitContinueButtons(On.Menu.PauseMenu.orig_SpawnExitContinueButtons orig, PauseMenu self)
        {
            orig(self);
            if (!Plugin.RandomizerActive || Plugin.RandoManager is ManagerArchipelago) return;

            SpoilerButton = new SimpleButton(self, self.pages[0], self.Translate("RANDOMIZER"), "SHOW_SPOILERS",
                new Vector2(self.ContinueAndExitButtonsXPos - 460.2f - self.moveLeft, 15f),
                new Vector2(110f, 30f));

            self.pages[0].subObjects.Add(SpoilerButton);
            SpoilerButton.nextSelectable[1] = SpoilerButton;
            SpoilerButton.nextSelectable[3] = SpoilerButton;
        }

        private static void OnSpawnConfirmButtons(On.Menu.PauseMenu.orig_SpawnConfirmButtons orig, PauseMenu self)
        {
            orig(self);
            if (SpoilerButton != null)
            {
                SpoilerButton.RemoveSprites();
                self.pages[0].RemoveSubObject(SpoilerButton);
            }
            SpoilerButton = null;
        }

        private static void OnMenuSignal(On.Menu.PauseMenu.orig_Singal orig, PauseMenu self, MenuObject sender, string message)
        {
            orig(self, sender, message);
            if (!Plugin.RandomizerActive) return;

            if (message is "SHOW_SPOILERS")
            {
                ToggleSpoilerMenu(self);
                self.PlaySound(SoundID.MENU_Button_Standard_Button_Pressed);
            }
        }
        
        private static void OnInitSinglePlayerHud(On.HUD.HUD.orig_InitSinglePlayerHud orig, HUD.HUD self, RoomCamera cam)
        {
            orig(self, cam);
            if (!Plugin.RandomizerActive) return;

            CurrentChatLog = new ChatLog(self, self.fContainers[1]);
            self.AddPart(CurrentChatLog);
        }

        private static void ToggleSpoilerMenu(PauseMenu self)
        {
            displayScrollMenu = !displayScrollMenu;
            if (displayScrollMenu)
            {
                SpoilerMenu = new SpoilerMenu(self, self.pages[0],
                    new Vector2(self.manager.rainWorld.screenSize.x * 0.35f, self.manager.rainWorld.screenSize.y * 0.125f + 60f));
                self.pages[0].subObjects.Add(SpoilerMenu);
            }
            else
            {
                if (SpoilerMenu != null)
                {
                    SpoilerMenu.RemoveSprites();
                    self.pages[0].RemoveSubObject(SpoilerMenu);
                    SpoilerMenu = null;
                }
            }
        }
        
        /// <summary>
        /// Stops other UIfocusables from stealing focus from OpComboBoxes when they're behind the selection box
        /// </summary>
        private static bool UIfocusableOnGetCurrentlyFocusableMouse(Func<UIfocusable, bool> orig, UIfocusable self)
        {
            return orig(self) && (!FocusablesLocked || self.Focused || self.held);
        }
    }
}
