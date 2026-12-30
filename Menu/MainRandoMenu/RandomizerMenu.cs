using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using JollyCoop;
using JollyCoop.JollyMenu;
using Menu;
using Menu.Remix;
using RainWorldRandomizer.SaveData;
using RWCustom;
using UnityEngine;
using RWMenu = Menu.Menu;

namespace RainWorldRandomizer.Menu;

public class RandomizerMenu : RWMenu
{
    public const float TOP_MARGIN = 50f;
    public readonly Vector2 buttonSize = new Vector2(100f, 30f);
    private readonly Vector2 exitButtonPos;

    // Pages
    private CreateNewGamePage createNewGamePage;
    private CampaignSelectPage campaignSelectPage;

    // Elements
    public OptionsDialog optionsDialog;
    private FSprite shade;

    private SimpleButton exitButton;
    
    private SimpleButton toggleJollyButton;
    private MenuLabel jollyMainLabel;
    private List<MenuLabel> jollyPlayerSummaries;

    // Vars
    public SaveTracker saveTracker = new();
    private TaskCompletionSource<bool> progressionIsLoading = null;
    private bool lastDialogOpen;

    /// <summary>
    /// Anchors on left and right side of screen
    /// </summary>
    private Vector2 anchors;

    private bool pagesMoving;
    private Vector2 newPagePos;
    private Vector2[] oldPagePos;
    private float movementCounter;

    internal bool _freezeMenuFunctions;

    public override bool FreezeMenuFunctions
    {
        get { return base.FreezeMenuFunctions || _freezeMenuFunctions; }
    }

    public RandomizerMenu(ProcessManager manager) : base(manager, RandomizerEnums.ProcessID.RandomizerMenu)
    {
        anchors = new Vector2(Custom.GetScreenOffsets()[0], Custom.GetScreenOffsets()[1]);

        pages =
        [
            new Page(this, null, "SCENE", 0),
            new Page(this, null, "SELECT", 1),
            new Page(this, null, "CREATE", 2),
        ];

        scene = new InteractiveMenuScene(this, null, manager.rainWorld.options.subBackground)
        {
            blurMax = 250f,
            blurMin = 150f,
        };
        pages[0].subObjects.Add(scene);

        shade = new FSprite("Futile_White")
        {
            scaleX = 1000f,
            scaleY = 1000f,
            x = 0f,
            y = 0f,
            color = Color.black,
            alpha = 0.9f
        };
        pages[0].Container.AddChild(shade);

        // Exit button
        exitButtonPos = new Vector2(anchors.x + 50f, manager.rainWorld.options.ScreenSize.y - TOP_MARGIN);
        exitButton = new SimpleButton(this, pages[1], Translate("BACK"), "EXIT",
            exitButtonPos, buttonSize);
        pages[1].subObjects.Add(exitButton);
        backObject = exitButton;
        
        // Jolly Menu
        if (ModManager.JollyCoop)
        {
            toggleJollyButton = new SimpleButton(this, pages[1], Translate("SHOW"), "JOLLY_CONFIG",
                new Vector2(manager.rainWorld.options.ScreenSize.x - 160f,  manager.rainWorld.options.ScreenSize.y - 100f),
                new Vector2(110f, 30f));
            pages[1].subObjects.Add(toggleJollyButton);
            jollyMainLabel = new MenuLabel(this, pages[1], Translate("JOLLY COOP"),
                toggleJollyButton.pos + new Vector2(-75f, toggleJollyButton.size.y / 2f),
                Vector2.zero, true);
            jollyMainLabel.pos.x = toggleJollyButton.pos.x - jollyMainLabel.label.textRect.width / 2f - 20f;
            pages[1].subObjects.Add(jollyMainLabel);
            RefreshJollySummary(currentPage);
        }

        // Load existing game page
        campaignSelectPage = new CampaignSelectPage(this, pages[1], default);
        pages[1].subObjects.Add(campaignSelectPage);

        exitButton.nextSelectable[0] = exitButton;
        exitButton.nextSelectable[1] = exitButton;
        exitButton.nextSelectable[2] = campaignSelectPage.GetFirstSelectable();
        exitButton.nextSelectable[3] = campaignSelectPage.GetFirstSelectable();

        // Create new game page
        createNewGamePage = new CreateNewGamePage(this, pages[2], default);
        pages[2].subObjects.Add(createNewGamePage);
        pages[2].pos.x += 1500f;
        pages[2].lastPos = pages[2].pos;

        currentPage = 1;
    }

    public override void Singal(MenuObject sender, string message)
    {
        base.Singal(sender, message);
        switch (message)
        {
            // Called from our exit button
            case "EXIT":
                if (pagesMoving) break;
                switch (currentPage)
                {
                    case 0 or 1:
                        PlaySound(SoundID.MENU_Switch_Page_Out);
                        manager.RequestMainProcessSwitch(ProcessManager.ProcessID.MainMenu);
                        break;
                    case 2 or _:
                        MovePage(true);
                        UpdatePage(1);
                        break;
                }

                break;
            case "JOLLY_CONFIG":
                JollySetupDialog dialog = new(SlugcatStats.Name.White, manager, toggleJollyButton.pos);
                manager.ShowDialog(dialog);
                manager.rainWorld.options.playersBeforeEnterJollyMenu =
                    manager.rainWorld.options.JollyPlayerCount;
                manager.rainWorld.options.ResetJollyProfileRequest();
                PlaySound(SoundID.MENU_Switch_Page_In);
                break;
            // Called from our new game button
            case "NEW_GAME":
                MovePage(false);
                UpdatePage(2);
                break;
            // Called from a menu slot when we're continuing a saved game 
            case "CONTINUE_GAME":
                SlotSelector.Slot slot = sender as SlotSelector.Slot ?? sender.owner as SlotSelector.Slot;
                if (slot is not null)
                {
                    ContinueGame(slot.saveSlot, new SlugcatStats.Name(slot.saveFile.slugcat),
                        slot.saveFile.legacySaveSlot >= 0);
                }
                else
                {
                    Plugin.Log.LogError("Failed to determine slot to begin game with");
                }

                break;
            // Called from either standalone or AP menus to trigger starting the game
            case "START_NEW_GAME":
                CreateNewGame(((CreateNewGamePage)sender.owner).chosenSlugcat, false);
                break;
            // Called from AP new game menu if a legacy game was found and player chose to use it,
            // or a standalone slot if it was detected as a not yet loaded legacy slot
            case "CONTINUE_FROM_LEGACY":
                SlugcatStats.Name slugcat = (sender.owner as CreateNewGamePage)?.chosenSlugcat
                                            ?? new SlugcatStats.Name((sender.owner as SlotSelector.Slot)?.saveFile
                                                .slugcat);
                CreateNewGame(slugcat, true);
                break;
        }
    }

    public override void Update()
    {
        base.Update();
        if (progressionIsLoading is not null
            && !manager.rainWorld.progression.requestLoad
            && !manager.rainWorld.progression.loadInProgress)
        {
            progressionIsLoading.TrySetResult(manager.rainWorld.progression.progressionLoaded);
        }
        
        // Refresh Jolly Co-op slugcats whenever a dialog closes (mainly the Jolly one)
        if (manager.IsRunningAnyDialog)
        {
            lastDialogOpen = true;
        }
        else if (lastDialogOpen)
        {
            RefreshJollySummary(currentPage);
            lastDialogOpen = false;
        }

        // Page switching animation
        if (!pagesMoving) return;

        // Code taken from ExpeditionMenu.Update
        movementCounter += 0.195f;
        float scurveVal = Mathf.Lerp(8f, 125f, Custom.SCurve(movementCounter, 0.85f));
        for (int i = 1; i < pages.Count; i++)
        {
            Vector2 target = oldPagePos[i] + newPagePos;
            float totalDist = Vector2.Distance(oldPagePos[i], target);
            float remainingDist = Vector2.Distance(pages[i].pos, target);
            float speed = Mathf.Lerp(1f, 0.01f, Mathf.InverseLerp(totalDist, 0.1f, remainingDist));
            pages[i].pos = Custom.MoveTowards(pages[i].pos, target, scurveVal * speed);
            if (pages[i].pos == target) pagesMoving = false;
        }

        if (!pagesMoving) PlaySound(SoundID.MENU_Checkbox_Check);
        exitButton.pos = exitButtonPos - exitButton.page.pos - new Vector2(anchors.x, 0f);
        exitButton.lastPos = exitButtonPos - exitButton.page.lastPos - new Vector2(anchors.x, 0f);
    }

    private void MovePage(bool moveLeft)
    {
        if (pagesMoving) return;
        pagesMoving = true;
        movementCounter = 0f;
        newPagePos = new Vector2(1500f * (moveLeft ? 1f : -1f), 0f);
        oldPagePos = new Vector2[pages.Count];
        for (int i = 0; i < oldPagePos.Length; i++)
            oldPagePos[i] = pages[i].pos;
        PlaySound(SoundID.MENU_Next_Slugcat);
    }

    private void UpdatePage(int newPage)
    {
        // Menu objects that persist across pages
        exitButton.RemoveSprites();
        pages[currentPage].RemoveSubObject(exitButton);
        exitButton = new SimpleButton(this, pages[newPage], Translate("BACK"), "EXIT",
            exitButtonPos, buttonSize);
        pages[newPage].subObjects.Add(exitButton);
        backObject = exitButton;
        exitButton.nextSelectable[0] = exitButton;
        exitButton.nextSelectable[1] = exitButton;
        exitButton.nextSelectable[2] = newPage == 1 ? campaignSelectPage.GetFirstSelectable() : null;
        exitButton.nextSelectable[3] = newPage == 1 ? campaignSelectPage.GetFirstSelectable() : null;

        if (ModManager.JollyCoop)
        {
            toggleJollyButton.RemoveSprites();
            pages[currentPage].RemoveSubObject(toggleJollyButton);
            toggleJollyButton = new SimpleButton(this, pages[newPage], toggleJollyButton.menuLabel.text,
                toggleJollyButton.signalText, toggleJollyButton.pos, toggleJollyButton.size);
            pages[newPage].subObjects.Add(toggleJollyButton);
            jollyMainLabel.RemoveSprites();
            pages[currentPage].RemoveSubObject(jollyMainLabel);
            jollyMainLabel = new MenuLabel(this, pages[newPage], jollyMainLabel.text, jollyMainLabel.pos,
                jollyMainLabel.size, true);
            pages[newPage].subObjects.Add(jollyMainLabel);
            RefreshJollySummary(newPage);
        }

        if (newPage == 2) // New game page
        {
            createNewGamePage.Enable();
        }
        else
        {
            createNewGamePage.Disable();
        }

        selectedObject = newPage switch
        {
            1 => campaignSelectPage.GetFirstSelectable(),
            _ => null
        };

        currentPage = newPage;
    }
    
    private void RefreshJollySummary(int newPage)
    {
        if (!ModManager.JollyCoop) return;

        jollyPlayerSummaries ??= [];
        if (jollyPlayerSummaries is null)
        {
            jollyPlayerSummaries = [];
        }
        else
        {
            foreach (MenuLabel label in jollyPlayerSummaries)
            {
                label.RemoveSprites();
                pages[currentPage].RemoveSubObject(label);
            }

            jollyPlayerSummaries.Clear();
        }

        for (int i = 0; i < Custom.rainWorld.options.JollyPlayerCount; i++)
        {
            SlugcatStats.Name slugcat = JollyCustom.SlugClassMenu(i, null);
            string text = slugcat is null
                ? Translate("DEFAULT")
                : Translate($"The {SlugcatStats.getSlugcatName(slugcat)}");
            
            MenuLabel label = new MenuLabel(this, pages[newPage], text,
                toggleJollyButton.pos - new Vector2(0f, 30f + 25f * i),
                new Vector2(110f, 30f), false);
            jollyPlayerSummaries.Add(label);
            pages[newPage].subObjects.Add(label);
        }
    }

    private void CreateNewGame(SlugcatStats.Name slugcat, bool fromLegacy)
    {
        SaveTracker.OrigSaveSlot = manager.rainWorld.options.saveSlot;
        SaveTracker.CustomSlotActive = true;
        if (!saveTracker.TryGetNextSaveSlot(manager.rainWorld.options.saveSlot, out int newSlot))
        {
            Plugin.Log.LogError("Failed to find new valid save slot number");
            return;
        }

        // For legacy files, remember which randomizer slot number this should be rather than switching to it
        if (fromLegacy)
        {
            SaveTracker.ActiveLegacySlot = newSlot;
        }
        else
        {
            manager.rainWorld.options.saveSlot = newSlot;
            manager.rainWorld.progression.Destroy(SaveTracker.OrigSaveSlot);
            manager.rainWorld.progression = new PlayerProgression(manager.rainWorld, true, false);
        }

        StartGame(slugcat);
    }

    private void ContinueGame(int slot, SlugcatStats.Name slugcat, bool fromLegacy)
    {
        SaveTracker.OrigSaveSlot = manager.rainWorld.options.saveSlot;
        SaveTracker.CustomSlotActive = true;

        // For legacy files, remember which randomizer slot number this should be rather than switching to it
        if (fromLegacy)
        {
            SaveTracker.ActiveLegacySlot = slot;
        }
        else
        {
            manager.rainWorld.options.saveSlot = slot;
            manager.rainWorld.progression.Destroy(SaveTracker.OrigSaveSlot);
            manager.rainWorld.progression = new PlayerProgression(manager.rainWorld, true, false);
        }

        StartGame(slugcat);
    }

    private async void StartGame(SlugcatStats.Name slugcat)
    {
        try
        {
            // New progression object was just made, needs to wait until the game finishes loading it (which happens asynchronously)
            progressionIsLoading = new TaskCompletionSource<bool>();
            await progressionIsLoading.Task;

            if (!progressionIsLoading.Task.Result) throw new LoadDataException();

            progressionIsLoading = null;

            // Jolly Co-op stuff
            if (ModManager.CoopAvailable)
            {
                Custom.Log("JollyCoop Player Count is:", manager.rainWorld.options.JollyPlayerCount.ToString());
                for (int i = 1; i < manager.rainWorld.options.JollyPlayerCount; i++)
                {
                    manager.rainWorld.ActivatePlayer(i);
                }

                for (int j = manager.rainWorld.options.JollyPlayerCount; j < 4; j++)
                {
                    manager.rainWorld.DeactivatePlayer(j);
                }
            }

            manager.rainWorld.inGameSlugCat = slugcat;
            manager.arenaSitting = null;
            manager.rainWorld.progression.currentSaveState = null;
            manager.rainWorld.progression.miscProgressionData.currentlySelectedSinglePlayerSlugcat = slugcat;

            if (manager.rainWorld.progression.IsThereASavedGame(slugcat))
            {
                manager.menuSetup.startGameCondition = ProcessManager.MenuSetup.StoryGameInitCondition.Load;
                PlaySound(SoundID.MENU_Continue_Game);
            }
            else
            {
                manager.menuSetup.startGameCondition = ProcessManager.MenuSetup.StoryGameInitCondition.New;
                PlaySound(SoundID.MENU_Start_New_Game);
            }

            manager.RequestMainProcessSwitch(ProcessManager.ProcessID.Game);
        }
        catch (Exception e)
        {
            manager.ShowDialog(new DialogNotify($"Encountered exception while attempting to start game:\n{e}", manager,
                () => { }));
            Plugin.Log.LogError($"Encountered exception while attempting to start game:\n{e}");
        }
    }
}