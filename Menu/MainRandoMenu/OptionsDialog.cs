using System;
using System.Collections.Generic;
using System.Linq;
using Menu;
using Menu.Remix;
using Menu.Remix.MixedUI;
using Menu.Remix.MixedUI.ValueTypes;
using MonoMod.Utils;
using Newtonsoft.Json;
using RWCustom;
using UnityEngine;
using RWMenu = Menu.Menu;

namespace RainWorldRandomizer.Menu;

public class OptionsDialog : Dialog, SelectOneButton.SelectOneButtonOwner
{
    private const float EDGE_MARGIN = 30f;
    private const float CENTER_MARGIN = 80f;

    public enum Mode
    {
        StandaloneNew, StandaloneView, ArchipelagoNew, ArchipelagoView
    }
    
    // Elements
    private SelectOneButton[] tabButtons;
    private Tab[] tabs;
    private SimpleButton exitButton;
    private SimpleButton finishButton;
    private SimpleButton clipboardButton;
    
    // Vars
    public bool failedToInitialize = false;
    public readonly Mode myMode;
    private int currentTab;
    private string slugcat;
    private bool usingDownpour;
    private bool usingWatcher;
    public SaveFile saveFile;
    private Action saveOptionsCallback;
    private string clipboardText;
    
    public OptionsDialog(ProcessManager manager, Mode mode, string slugcat, bool usingDownpour, bool usingWatcher) : base(manager)
    {
        myMode = mode;
        this.slugcat = slugcat;
        this.usingDownpour = usingDownpour;
        this.usingWatcher = usingWatcher;
        Vector2 centerScreen = new Vector2(Custom.GetScreenOffsets()[0], 0f) + manager.rainWorld.screenSize / 2f;
        size = new Vector2(800f, 500f);

        darkSprite.alpha = 0.8f;
        
        // --- Tab Buttons
        tabButtons = new SelectOneButton[3];
        
        tabButtons[0] = new SelectOneButton(this, pages[0], "GENERAL", "OPTAB-GENERAL", 
                centerScreen + new Vector2(30f - size.x / 2, size.y / 2f - 6f), new Vector2(100f, 30f), tabButtons, 0) 
            { fadeAlpha = 4f };
        tabButtons[1] = new SelectOneButton(this, pages[0], "CHECKS", "OPTAB-CHECKS", 
                centerScreen + new Vector2(140f - size.x / 2, size.y / 2f - 6f), new Vector2(100f, 30f), tabButtons, 1) 
            { fadeAlpha = 4f };
        tabButtons[2] = new SelectOneButton(this, pages[0], "ITEMS", "OPTAB-ITEMS", 
                centerScreen + new Vector2(250f - size.x / 2, size.y / 2f - 6f), new Vector2(100f, 30f), tabButtons, 2) 
            { fadeAlpha = 4f };
        pages[0].subObjects.AddRange(tabButtons);
        
        // --- Background
        roundedRect = new RoundedRect(this, pages[0], centerScreen - size / 2f, size, true) 
            { fillAlpha = 1f };
        pages[0].subObjects.Add(roundedRect);
        
        // --- Done Button
        finishButton = new SimpleButton(this, pages[0], "DONE", "CLOSE_OPTIONS_DONE",
            roundedRect.pos + new Vector2(size.x - 105f, 5f),
            new Vector2(100f, 30f));
        backObject = finishButton;
        pages[0].subObjects.Add(finishButton);

        // --- Cancel Button (if applicable)
        if (mode == Mode.StandaloneNew)
        {
            exitButton = new SimpleButton(this, pages[0], "CANCEL", "CLOSE_OPTIONS_EXIT",
                roundedRect.pos + new Vector2(size.x - 210f, 5f),
                new Vector2(100f, 30f));
            backObject = exitButton;
            pages[0].subObjects.Add(exitButton);
        }
        
        // --- Tab Content
        tabs = new Tab[3];

        tabs[0] = new GeneralTab(this, pages[0], roundedRect.pos, slugcat);
        pages[0].subObjects.Add(tabs[0]);
        
        tabs[1] = new ChecksTab(this, pages[0], roundedRect.pos - new Vector2(0f, 2000f));
        pages[0].subObjects.Add(tabs[1]);
        
        tabs[2] = new ItemsTab(this, pages[0], roundedRect.pos - new Vector2(0f, 2000f));
        pages[0].subObjects.Add(tabs[2]);

        // --- Set Selectables
        tabButtons[0].nextSelectable[0] = tabButtons[0];
        tabButtons[0].nextSelectable[1] = tabButtons[0];
        tabButtons[0].nextSelectable[2] = tabButtons[1];
        tabButtons[0].nextSelectable[3] = tabs[currentTab].GetFirstSelectable();
        tabButtons[1].nextSelectable[0] = tabButtons[0];
        tabButtons[1].nextSelectable[1] = tabButtons[1];
        tabButtons[1].nextSelectable[2] = tabButtons[2];
        tabButtons[1].nextSelectable[3] = tabs[currentTab].GetFirstSelectable();
        tabButtons[2].nextSelectable[0] = tabButtons[1];
        tabButtons[2].nextSelectable[1] = tabButtons[2];
        tabButtons[2].nextSelectable[2] = tabButtons[2];
        tabButtons[2].nextSelectable[3] = tabs[currentTab].GetFirstSelectable();
        tabs[0].SetSelectables(tabButtons[0], finishButton);
        tabs[1].SetSelectables(tabButtons[1], finishButton);
        tabs[2].SetSelectables(tabButtons[2], finishButton);
        finishButton.nextSelectable[0] = exitButton ?? finishButton;
        finishButton.nextSelectable[1] = tabs[currentTab].GetFirstSelectable();
        finishButton.nextSelectable[2] = finishButton;
        finishButton.nextSelectable[3] = finishButton;
        if (exitButton is not null)
        {
            exitButton.nextSelectable[0] = exitButton;
            exitButton.nextSelectable[1] = tabs[currentTab].GetFirstSelectable();
            exitButton.nextSelectable[2] = finishButton;
            exitButton.nextSelectable[3] = exitButton;
        }
    }

    public OptionsDialog(ProcessManager manager, Mode mode, SaveFile file, Action saveOptionsCallback = null) 
        : this(manager, mode, file.slugcat, file.isDownpourDLC, file.isWatcherDLC)
    {
        saveFile = file;
        this.saveOptionsCallback = saveOptionsCallback;
        try
        {
            foreach (Tab tab in tabs)
            {
                tab.PopulateFromSaveFile(file);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"An Exception occured while populating OptionsDialog from a SaveFile:\n{e}");
            failedToInitialize = true;
        }
        
        // --- Copy to Clipboard Button (if applicable)
        if (mode == Mode.StandaloneView)
        {
            clipboardButton = new SimpleButton(this, pages[0], "COPY TO CLIPBOARD", "COPY_CLIPBOARD",
                roundedRect.pos + new Vector2(5f, 5f),
                new Vector2(150f, 30f));
            pages[0].subObjects.Add(clipboardButton);

            clipboardText = JsonConvert.SerializeObject(new CompleteOptionStruct 
            { 
                slugcat = file.slugcat, 
                MSC = file.isDownpourDLC, 
                Watcher = file.isWatcherDLC, 
                options = file.options
            });
        }
    }

    public override void Singal(MenuObject sender, string message)
    {
        base.Singal(sender, message);
        switch (message)
        {
            case "CLOSE_OPTIONS_DONE":
                PlaySound(SoundID.MENU_Button_Standard_Button_Pressed);
                manager.StopSideProcess(this);
                saveOptionsCallback?.Invoke();
                break;
            case "CLOSE_OPTIONS_EXIT":
                PlaySound(SoundID.MENU_Button_Standard_Button_Pressed);
                manager.StopSideProcess(this);
                break;
            case "COPY_CLIPBOARD":
                PlaySound(SoundID.MENU_Button_Successfully_Assigned);
                UniClipboard.SetText(clipboardText);
                break;
        }
    }

    private void UpdatePage(int newPage)
    {
        currentTab = newPage;
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i].pos = roundedRect.pos + (i == newPage ? 0f : -1f) * new Vector2(0f, 2000f);
            tabs[i].lastPos = tabs[i].pos;
        }
        tabButtons[0].nextSelectable[3] = tabs[currentTab].GetFirstSelectable();
        tabButtons[1].nextSelectable[3] = tabs[currentTab].GetFirstSelectable();
        tabButtons[2].nextSelectable[3] = tabs[currentTab].GetFirstSelectable();
        finishButton.nextSelectable[1] = tabs[currentTab].GetFirstSelectable();
    }

    public void OutputToSaveFile(ref SaveFile file)
    {
        foreach (Tab tab in tabs)
        {
            tab.OutputToSaveFile(ref file);
        }
    }
    
    public int GetCurrentlySelectedOfSeries(string series)
    {
        return series.StartsWith("OPTAB-") ? currentTab : 0;
    }

    public void SetCurrentlySelectedOfSeries(string series, int to)
    {
        if (series.StartsWith("OPTAB-") && currentTab != to)
        {
            UpdatePage(to);
        }
    }

    /// <summary>
    /// Base class for option tab content containers
    /// </summary>
    private abstract class Tab(RWMenu menu, MenuObject owner, Vector2 pos) : PositionedMenuObject(menu, owner, pos)
    {
        /// <summary>
        /// Dict matching all the option menu objects with string identifiers
        /// </summary>
        protected Dictionary<string, Option> options;
        /// <summary>
        /// Set the values of the options based on a <see cref="SaveFile"/>
        /// </summary>
        /// <param name="save"><see cref="SaveFile"/> to populate from</param>
        public abstract void PopulateFromSaveFile(SaveFile save);
        /// <summary>
        /// Update the option values of a <see cref="SaveFile"/> with what the player has set
        /// </summary>
        /// <param name="save">Reference to the save file to update</param>
        public abstract void OutputToSaveFile(ref SaveFile save);

        public MenuObject GetFirstSelectable()
        {
            return options.FirstOrDefault().Value?.GetSelectable();
        }

        /// <summary>
        /// Define how the controller should navigate this tab
        /// </summary>
        /// <param name="myTabButton">This tab's respective button, for the top options to lead to</param>
        /// <param name="doneButton">The done button for the bottom options to lead to</param>
        public virtual void SetSelectables(MenuObject myTabButton, MenuObject doneButton)
        {
            // Group the options by their x position, so we can assign selectables by vertical column
            var grouped = options.Values.GroupBy(
                o => o.pos.x, // Group by x position
                o => o, // Keep the full Option objects
                (key, val) => new
                {
                    posX = key,
                    optionsInGroup = val.ToList()
                }).ToList();
            // Sort by x position
            grouped.Sort(((x, y) => x.posX.CompareTo(y.posX)));

            for (int i = 0; i < grouped.Count; i++)
            {
                for (int j = 0; j < grouped[i].optionsInGroup.Count; j++)
                {
                    MenuObject option = grouped[i].optionsInGroup[j].GetSelectable();
                    // Left goes to self if this is left column,
                    // the lowest element in last column if self is further down than last column's length,
                    // else the left adjacent element 
                    option.nextSelectable[0] = i == 0
                        ? option
                        : grouped[i - 1].optionsInGroup.Count <= j 
                            ? grouped[i - 1].optionsInGroup.Last().GetSelectable()
                            : grouped[i - 1].optionsInGroup[j].GetSelectable();
                    // Up goes to the current tab's button if this is top row, else the above element
                    option.nextSelectable[1] = j == 0 
                        ? myTabButton 
                        : grouped[i].optionsInGroup[j - 1].GetSelectable();
                    // Right side has same logic as left
                    option.nextSelectable[2] = i == grouped.Count - 1
                        ? option
                        : grouped[i + 1].optionsInGroup.Count <= j 
                            ? grouped[i + 1].optionsInGroup.Last().GetSelectable()
                            : grouped[i + 1].optionsInGroup[j].GetSelectable();
                    // Down goes to exit button if this is the bottom of the column, else the below element
                    option.nextSelectable[3] = j == grouped[i].optionsInGroup.Count - 1
                        ? doneButton
                        : grouped[i].optionsInGroup[j + 1].GetSelectable();
                }
            }
        }
    }

    private class GeneralTab : Tab
    {
        private MenuLabel slugcatLabel;
        private MenuLabel randomSpawnLabel;
        private MenuLabel goalLabel;
        
        public GeneralTab(OptionsDialog menu, MenuObject owner, Vector2 pos, string slugcat) : base(menu, owner, pos)
        {
            float runningY = menu.size.y - 40f;
            float rightRowX = menu.size.x / 2f + CENTER_MARGIN / 2f;

            options = new Dictionary<string, Option>();

            // Slugcat
            MenuLabel slugcatLabel1 = new MenuLabel(menu, this, "Slugcat", 
                    new Vector2(EDGE_MARGIN, (runningY -= 40f) + 15f), default, true) 
                { label = { alignment = FLabelAlignment.Left }};
            subObjects.Add(slugcatLabel1);
            
            slugcatLabel = new MenuLabel(menu, this, 
                    Constants.SlugcatReadableNames.TryGetValue(slugcat, out string name) 
                        ? name : "UNKNOWN", 
                    new Vector2(menu.size.x / 2f - CENTER_MARGIN / 2f, runningY + 15f), default, true) 
                { label = { alignment = FLabelAlignment.Right } };
            subObjects.Add(slugcatLabel);

            // Checkbox toggle for creation, show chosen region otherwise
            if (menu.myMode == Mode.StandaloneNew)
            {
                options.Add("RandomSpawn", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                    RandoOptions.randomizeSpawnLocation));
            }
            else
            {
                MenuLabel randomSpawnLabel1 = new MenuLabel(menu, this, "Starting Region", 
                        new Vector2(EDGE_MARGIN, (runningY -= 40f) + 15f), default, true) 
                    { label = { alignment = FLabelAlignment.Left }};
                subObjects.Add(randomSpawnLabel1);
                randomSpawnLabel = new MenuLabel(menu, this, "", 
                        new Vector2(menu.size.x / 2f - CENTER_MARGIN / 2f, runningY + 15f), default, true) 
                    { label = { alignment = FLabelAlignment.Right } };
                subObjects.Add(randomSpawnLabel);
            }

            if (menu.myMode >= Mode.ArchipelagoNew) // Archipelago
            {
                MenuLabel goalLabel1 = new MenuLabel(menu, this, "Victory Condition", 
                        new Vector2(EDGE_MARGIN, (runningY -= 40f) + 15f), default, true) 
                    { label = { alignment = FLabelAlignment.Left }};
                subObjects.Add(goalLabel1);
                goalLabel = new MenuLabel(menu, this, "",
                        new Vector2(menu.size.x / 2f - CENTER_MARGIN / 2f, runningY + 15f), default, true)
                    { label = { alignment = FLabelAlignment.Right } };
                subObjects.Add(goalLabel);
                options.Add("DeathLink", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                    RandoOptions.archipelagoDeathLinkOverride));
                
                options.Add("GateBehavior", new DropdownOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                    RandoOptions.gateBehavior, ["Only Key", "Key and Karma", "Key or Karma", "Only Karma"]));
                options.Add("PPwSBehavior", new DropdownOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                    RandoOptions.ppwsBehavior, ["None", "Disabled", "Enabled", "Bypassed"]));
                options.Add("EchoBehavior", new DropdownOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                    RandoOptions.echoBehavior, ["Impossible", "With Flower", "Max Karma", "Vanilla"]));

                if (slugcat is "Watcher")
                {
                    options.Add("RotTarget", new UpDownIntOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                        RandoOptions.rottedRegionTarget));
                }
                
                options.Add("HostName", new TextFieldOption(menu, this, new Vector2(rightRowX, runningY = menu.size.y - 80f),
                    ConnectInfoEntry.HostNameConfig, 200f, false, true));
                options.Add("Port", new TextFieldIntOption(menu, this, new Vector2(rightRowX, runningY -= 40f),
                    ConnectInfoEntry.PortConfig, 55f));
                options.Add("SlotName", new TextFieldOption(menu, this, new Vector2(rightRowX, runningY -= 40f),
                    ConnectInfoEntry.SlotNameConfig, 180f, true));
                options.Add("Password", new TextFieldOption(menu, this, new Vector2(rightRowX, runningY -= 40f),
                    ConnectInfoEntry.PasswordConfig, 200f, true));
            }
            else // Standalone
            {
                if (slugcat is not "Watcher")
                {
                    options.Add("StartMinKarma", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                        RandoOptions.startMinKarma));

                    if (slugcat is not "Rivulet" && slugcat is not "Artificer" && slugcat is not "Spear")
                    {
                        options.Add("OpenSubmerged", new CheckBoxOption(menu, this,
                            new Vector2(EDGE_MARGIN, runningY -= 40f),
                            RandoOptions.allowSubmergedForOthers));
                    }

                    if (slugcat is not "Artificer" && slugcat is not "Saint")
                    {
                        options.Add("OpenMetro", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                            RandoOptions.allowMetroForOthers));
                    }

                    if (slugcat is "Inv")
                    {
                        options.Add("OpenExterior", new CheckBoxOption(menu, this,
                            new Vector2(EDGE_MARGIN, runningY -= 40f),
                            RandoOptions.allowExteriorForInv));
                    }
                    
                    if (slugcat is "Rivulet")
                    {
                        options.Add("EnergyCell", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                            RandoOptions.useEnergyCell));
                    }
                }
                
                options.Add("PPwSBehavior", new DropdownOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                    RandoOptions.ppwsBehavior, ["None", "Disabled", "Enabled", "Bypassed"]));
                
                options.Add("Seed", new TextFieldOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                    RandoOptions.seed, 150f));
            }
            
            subObjects.AddRange(options.Values);

            if (menu.myMode > Mode.StandaloneNew)
            {
                foreach (KeyValuePair<string, Option> option in 
                         options.Where(option => !new[]
                         {
                             "DeathLink", "HostName", "Port", "SlotName", "Password"
                         }.Contains(option.Key) || menu.myMode == Mode.ArchipelagoNew))
                {
                    option.Value.GreyedOut = true;
                }
            }
        }

        public override void PopulateFromSaveFile(SaveFile save)
        {
            if (randomSpawnLabel is not null)
                randomSpawnLabel.text = save.startingDen?.Equals("") ?? true
                    ? Constants.SlugcatStartingRegion[new SlugcatStats.Name(save.slugcat)]
                    : save.startingDen.Split('_')[0].ToUpperInvariant();
            else options["RandomSpawn"].ValueBool = save.options.randomizeSpawnLocation;
            if (goalLabel is not null) goalLabel.text = save.options.goalCondition.ToString();
            if (options.TryGetValue("DeathLink", out Option opt1)) opt1.ValueBool = save.options.archipelagoDeathLink;
            if (options.TryGetValue("GateBehavior", out Option opt2)) opt2.ValueInt = (int)save.options.gateBehavior;
            if (options.TryGetValue("PPwSBehavior", out Option opt3)) opt3.ValueInt = (int)save.options.PPwSBehavior;
            if (options.TryGetValue("EchoBehavior", out Option opt4)) opt4.ValueInt = (int)save.options.echoDifficulty;
            if (options.TryGetValue("RotTarget", out Option opt5)) opt5.ValueInt = save.options.rottedRegionTarget;
            if (options.TryGetValue("StartMinKarma", out Option opt6)) opt6.ValueBool = save.options.startMinKarma;
            if (options.TryGetValue("OpenSubmerged", out Option opt7)) opt7.ValueBool = save.options.allowSubmergedForOthers;
            if (options.TryGetValue("OpenMetro", out Option opt8)) opt8.ValueBool = save.options.allowMetroForOthers;
            if (options.TryGetValue("OpenExterior", out Option opt9)) opt9.ValueBool = save.options.allowExteriorForInv;
            if (options.TryGetValue("EnergyCell", out Option opt10)) opt10.ValueBool = save.options.useEnergyCell;
            if (options.TryGetValue("Seed", out Option opt11)) opt11.ValueString = save.options.seed;
            
            if (options.TryGetValue("HostName", out Option opt12)) opt12.ValueString = save.connectionInfo.hostName;
            if (options.TryGetValue("Port", out Option opt13)) opt13.ValueInt = save.connectionInfo.port;
            if (options.TryGetValue("SlotName", out Option opt14)) opt14.ValueString = save.connectionInfo.slotName;
            if (options.TryGetValue("Password", out Option opt15)) opt15.ValueString = save.connectionInfo.password;
        }

        public override void OutputToSaveFile(ref SaveFile save)
        {
            if (options.TryGetValue("DeathLink", out Option opt1)) save.options.archipelagoDeathLink = opt1.ValueBool;
            if (options.TryGetValue("HostName", out Option opt2)) save.connectionInfo.hostName = opt2.ValueString;
            if (options.TryGetValue("Port", out Option opt3)) save.connectionInfo.port = opt3.ValueInt;
            if (options.TryGetValue("SlotName", out Option opt4)) save.connectionInfo.slotName = opt4.ValueString;
            if (options.TryGetValue("Password", out Option opt5)) save.connectionInfo.password = opt5.ValueString;
            
            // Return if not editing mode
            if (((OptionsDialog)menu).myMode is Mode.StandaloneView or Mode.ArchipelagoView) return;

            if (options.TryGetValue("RandomSpawn", out Option opt16))
                save.options.randomizeSpawnLocation = opt16.ValueBool;
            if (options.TryGetValue("GateBehavior", out Option opt6)) 
                save.options.gateBehavior = (RandoOptions.GateBehavior)opt6.ValueInt;
            if (options.TryGetValue("PPwSBehavior", out Option opt7)) 
                save.options.PPwSBehavior = (RandoOptions.PPwSBehavior)opt7.ValueInt;
            if (options.TryGetValue("EchoBehavior", out Option opt8)) 
                save.options.echoDifficulty = (RandoOptions.EchoLowKarmaDifficulty)opt8.ValueInt;
            if (options.TryGetValue("RotTarget", out Option opt9)) save.options.rottedRegionTarget = opt9.ValueInt;
            if (options.TryGetValue("StartMinKarma", out Option opt10)) save.options.startMinKarma = opt10.ValueBool;
            if (options.TryGetValue("OpenSubmerged", out Option opt11)) save.options.allowSubmergedForOthers = opt11.ValueBool;
            if (options.TryGetValue("OpenMetro", out Option opt12)) save.options.allowMetroForOthers = opt12.ValueBool;
            if (options.TryGetValue("OpenExterior", out Option opt13)) save.options.allowExteriorForInv = opt13.ValueBool;
            if (options.TryGetValue("EnergyCell", out Option opt14)) save.options.useEnergyCell = opt14.ValueBool;
            if (options.TryGetValue("Seed", out Option opt15)) save.options.seed = 
                opt15.ValueString == "" ? UnityEngine.Random.Range(0, int.MaxValue).ToString() : opt15.ValueString;
        }
    }
    
    private class ChecksTab : Tab
    {
        public ChecksTab(OptionsDialog menu, MenuObject owner, Vector2 pos) : base(menu, owner, pos)
        {
            float runningY = menu.size.y - 100f;
            float rightRowX = menu.size.x / 2f + CENTER_MARGIN / 2f;

            MenuLabel baseGameLabel = new MenuLabel(menu, this, "Base Game",
                new Vector2(menu.size.x * 0.25f, menu.size.y - 40f), default, true);
            subObjects.Add(baseGameLabel);
            
            options = new Dictionary<string, Option>
            {
                { "Sandbox", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY), 
                    RandoOptions.useSandboxTokenChecks) },
                { "Pearl", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                    RandoOptions.usePearlChecks) },
                { "Echo", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                    RandoOptions.useEchoChecks) },
                { "Passage", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                    RandoOptions.usePassageChecks) },
                { "Special", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                    RandoOptions.useSpecialChecks) },
                { "Shelter", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                    RandoOptions.useShelterChecks) },
                { "Flower", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                    RandoOptions.useKarmaFlowerChecks) },
            };

            // Downpour Exclusive
            if (menu.usingDownpour)
            {
                MenuLabel downpourLabel = new MenuLabel(menu, this, "Downpour",
                    new Vector2(menu.size.x * 0.75f, menu.size.y - 40f), default, true);
                subObjects.Add(downpourLabel);
                
                options.AddRange(new Dictionary<string, Option>
                {
                    { "Dev", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY = menu.size.y - 100f), 
                        RandoOptions.useDevTokenChecks) },
                    { "FoodQuest", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.useFoodQuestChecks) },
                    { "FoodQuestEx", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.useExpandedFoodQuestChecks) },
                });

                if (menu.slugcat is "Spear")
                {
                    options.Add("Broadcast", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.useSMTokens));
                }
            }

            // Watcher Exclusive
            if (menu.slugcat is "Watcher")
            {
                MenuLabel watcherLabel = new MenuLabel(menu, this, "Watcher",
                    new Vector2(menu.size.x * 0.75f, menu.size.y - 240f), default, true);
                subObjects.Add(watcherLabel);
                
                options.AddRange(new Dictionary<string, Option>
                {
                    { "SpreadRot", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 120f),
                            RandoOptions.useSpreadRotChecks) },
                    { "Weaver", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40),
                            RandoOptions.useWeaverChecks) }
                });
            }
            
            subObjects.AddRange(options.Values);
            
            if (menu.myMode > Mode.StandaloneNew)
            {
                foreach (Option option in options.Values)
                {
                    option.GreyedOut = true;
                }
            }
        }

        public override void Update()
        {
            base.Update();
            // Expanded FQ greyed out if FQ disabled
            if (options.ContainsKey("FoodQuest"))
            {
                options["FoodQuestEx"].GreyedOut = options["FoodQuest"].GreyedOut || !options["FoodQuest"].ValueBool;
            }
        }

        public override void PopulateFromSaveFile(SaveFile save)
        {
            if (options.TryGetValue("Sandbox", out Option opt1)) opt1.ValueBool = save.options.useSandboxTokenChecks;
            if (options.TryGetValue("Pearl", out Option opt2)) opt2.ValueBool = save.options.usePearlChecks;
            if (options.TryGetValue("Echo", out Option opt3)) opt3.ValueBool = save.options.useEchoChecks;
            if (options.TryGetValue("Passage", out Option opt4)) opt4.ValueBool = save.options.usePassageChecks;
            if (options.TryGetValue("Special", out Option opt5)) opt5.ValueBool = save.options.useSpecialChecks;
            if (options.TryGetValue("Shelter", out Option opt6)) opt6.ValueBool = save.options.useShelterChecks;
            if (options.TryGetValue("Flower", out Option opt7)) opt7.ValueBool = save.options.useKarmaFlowerChecks;
            if (options.TryGetValue("Dev", out Option opt8)) opt8.ValueBool = save.options.useDevTokenChecks;
            if (options.TryGetValue("Broadcast", out Option opt9)) opt9.ValueBool = save.options.useSMTokens;
            if (options.TryGetValue("FoodQuest", out Option opt10)) opt10.ValueBool = 
                save.options.foodQuestBehavior != RandoOptions.FoodQuestBehavior.Disabled;
            if (options.TryGetValue("FoodQuestEx", out Option opt11)) opt11.ValueBool = 
                save.options.foodQuestBehavior == RandoOptions.FoodQuestBehavior.Expanded;
            if (options.TryGetValue("SpreadRot", out Option opt12)) opt12.ValueBool = save.options.spreadRotChecks;
            if (options.TryGetValue("Weaver", out Option opt13)) opt13.ValueBool = save.options.weaverChecks;
        }

        public override void OutputToSaveFile(ref SaveFile save)
        {
            // Return if not editing mode
            if (((OptionsDialog)menu).myMode is Mode.StandaloneView or Mode.ArchipelagoView) return;
            
            if (options.TryGetValue("Sandbox", out Option opt1)) save.options.useSandboxTokenChecks = opt1.ValueBool;
            if (options.TryGetValue("Pearl", out Option opt2)) save.options.usePearlChecks = opt2.ValueBool;
            if (options.TryGetValue("Echo", out Option opt3)) save.options.useEchoChecks = opt3.ValueBool;
            if (options.TryGetValue("Passage", out Option opt4)) save.options.usePassageChecks = opt4.ValueBool;
            if (options.TryGetValue("Special", out Option opt5)) save.options.useSpecialChecks = opt5.ValueBool;
            if (options.TryGetValue("Shelter", out Option opt6)) save.options.useShelterChecks = opt6.ValueBool;
            if (options.TryGetValue("Flower", out Option opt7)) save.options.useKarmaFlowerChecks = opt7.ValueBool;
            if (options.TryGetValue("Dev", out Option opt8)) save.options.useDevTokenChecks = opt8.ValueBool;
            if (options.TryGetValue("Broadcast", out Option opt9)) save.options.useSMTokens = opt9.ValueBool;
            if (options.TryGetValue("FoodQuest", out Option opt10)
                && options.TryGetValue("FoodQuestEx", out Option opt11))
            {
                save.options.foodQuestBehavior = opt10.ValueBool
                    ? opt11.ValueBool 
                        ? RandoOptions.FoodQuestBehavior.Expanded 
                        : RandoOptions.FoodQuestBehavior.Enabled
                    : RandoOptions.FoodQuestBehavior.Disabled;
            }
            if (options.TryGetValue("SpreadRot", out Option opt12)) save.options.spreadRotChecks = opt12.ValueBool;
            if (options.TryGetValue("Weaver", out Option opt13)) save.options.weaverChecks = opt13.ValueBool;
        }
    }

    private class ItemsTab : Tab
    {
        public ItemsTab(OptionsDialog menu, MenuObject owner, Vector2 pos) : base(menu, owner, pos)
        {
            float runningY = menu.size.y - 80f;
            float rightRowX = menu.size.x / 2f + CENTER_MARGIN / 2f;

            options = new Dictionary<string, Option>
            { { "Passage", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY), 
                RandoOptions.givePassageUnlocks) } };

            if (menu.myMode <= Mode.StandaloneView)
            {
                options.AddRange(new Dictionary<string, Option>
                {
                    { "DamageUp", new UpDownIntOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                        RandoOptions.numDamageIncreases) },
                    { "ExtraKarma", new UpDownIntOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                        RandoOptions.extraKarmaIncreases) },
                    { "PercentTraps", new UpDownFloatOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                        RandoOptions.trapsDensity) },
                });

                if (menu.slugcat == "Red")
                {
                    options.Add("PercentHunter", new UpDownFloatOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f),
                        RandoOptions.hunterCyclesDensity));
                }
            }

            if (menu.slugcat == "Watcher")
            {
                options.AddRange(new Dictionary<string, Option>
                {
                    { "STKeys", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                        RandoOptions.spinningTopKeys) },
                    { "DaemonKeys", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                        RandoOptions.daemonKeys) },
                    { "Weaver", new CheckBoxOption(menu, this, new Vector2(EDGE_MARGIN, runningY -= 40f), 
                        RandoOptions.weaverItems) },
                });
            }

            if (menu.usingDownpour)
            {
                MenuLabel perkLabel = new MenuLabel(menu, this, "Expedition Perks",
                    new Vector2(menu.size.x * 0.75f, menu.size.y - 40f), default, true);
                subObjects.Add(perkLabel);
                
                options.AddRange(new Dictionary<string, Option>
                {
                    { "BackSpear", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY = menu.size.y - 100f), 
                        RandoOptions.expeditionPerks[0]) },
                    { "DualWield", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.expeditionPerks[1]) },
                    { "ExpResistance", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.expeditionPerks[2]) },
                    { "ExpParry", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.expeditionPerks[3]) },
                    { "ExpJump", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.expeditionPerks[4]) },
                    { "Crafting", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.expeditionPerks[5]) },
                    { "Aquatic", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.expeditionPerks[6]) },
                    { "Agility", new CheckBoxOption(menu, this, new Vector2(rightRowX, runningY -= 40f), 
                        RandoOptions.expeditionPerks[7]) },
                });
            }
            
            subObjects.AddRange(options.Values);
            
            if (menu.myMode > Mode.StandaloneNew)
            {
                foreach (Option option in options.Values)
                {
                    option.GreyedOut = true;
                }
            }
        }

        public override void PopulateFromSaveFile(SaveFile save)
        {
            if (options.TryGetValue("Passage", out Option opt1)) opt1.ValueBool = save.options.givePassageUnlocks;
            if (options.TryGetValue("STKeys", out Option opt2)) opt2.ValueBool = save.options.spinningTopKeys;
            if (options.TryGetValue("DaemonKeys", out Option opt3)) opt3.ValueBool = save.options.daemonKeys;
            if (options.TryGetValue("Weaver", out Option opt4)) opt4.ValueBool = save.options.weaverRandomized;
            if (options.TryGetValue("DamageUp", out Option opt5)) opt5.ValueInt = save.options.numDamageIncreases;
            if (options.TryGetValue("ExtraKarma", out Option opt6)) opt6.ValueInt = save.options.extraKarmaIncreases;
            if (options.TryGetValue("PercentTraps", out Option opt7)) opt7.ValueFloat = save.options.trapsDensity;
            if (options.TryGetValue("PercentHunter", out Option opt8)) opt8.ValueFloat = save.options.hunterCyclesDensity;
            if (options.TryGetValue("BackSpear", out Option opt9)) opt9.ValueBool = save.options.expeditionPerks[0];
            if (options.TryGetValue("DualWield", out Option opt10)) opt10.ValueBool = save.options.expeditionPerks[1];
            if (options.TryGetValue("ExpResistance", out Option opt11)) opt11.ValueBool = save.options.expeditionPerks[2];
            if (options.TryGetValue("ExpParry", out Option opt12)) opt12.ValueBool = save.options.expeditionPerks[3];
            if (options.TryGetValue("ExpJump", out Option opt13)) opt13.ValueBool = save.options.expeditionPerks[4];
            if (options.TryGetValue("Crafting", out Option opt14)) opt14.ValueBool = save.options.expeditionPerks[5];
            if (options.TryGetValue("Aquatic", out Option opt15)) opt15.ValueBool = save.options.expeditionPerks[6];
            if (options.TryGetValue("Agility", out Option opt16)) opt16.ValueBool = save.options.expeditionPerks[7];
        }

        public override void OutputToSaveFile(ref SaveFile save)
        {
            // Return if not editing mode
            if (((OptionsDialog)menu).myMode is Mode.StandaloneView or Mode.ArchipelagoView) return;
            
            if (options.TryGetValue("Passage", out Option opt1)) save.options.givePassageUnlocks = opt1.ValueBool;
            if (options.TryGetValue("STKeys", out Option opt2)) save.options.spinningTopKeys = opt2.ValueBool;
            if (options.TryGetValue("DaemonKeys", out Option opt3)) save.options.daemonKeys = opt3.ValueBool;
            if (options.TryGetValue("Weaver", out Option opt4)) save.options.weaverRandomized = opt4.ValueBool;
            if (options.TryGetValue("DamageUp", out Option opt5)) save.options.numDamageIncreases = opt5.ValueInt;
            if (options.TryGetValue("ExtraKarma", out Option opt6)) save.options.extraKarmaIncreases = opt6.ValueInt;
            if (options.TryGetValue("PercentTraps", out Option opt7)) save.options.trapsDensity = opt7.ValueFloat;
            if (options.TryGetValue("PercentHunter", out Option opt8)) save.options.hunterCyclesDensity = opt8.ValueFloat;
            if (options.TryGetValue("BackSpear", out Option opt9)) save.options.expeditionPerks[0] = opt9.ValueBool;
            if (options.TryGetValue("DualWield", out Option opt10)) save.options.expeditionPerks[1] = opt10.ValueBool;
            if (options.TryGetValue("ExpResistance", out Option opt11)) save.options.expeditionPerks[2] = opt11.ValueBool;
            if (options.TryGetValue("ExpParry", out Option opt12)) save.options.expeditionPerks[3] = opt12.ValueBool;
            if (options.TryGetValue("ExpJump", out Option opt13)) save.options.expeditionPerks[4] = opt13.ValueBool;
            if (options.TryGetValue("Crafting", out Option opt14)) save.options.expeditionPerks[5] = opt14.ValueBool;
            if (options.TryGetValue("Aquatic", out Option opt15)) save.options.expeditionPerks[6] = opt15.ValueBool;
            if (options.TryGetValue("Agility", out Option opt16)) save.options.expeditionPerks[7] = opt16.ValueBool;
        }
    }
    
    /// <summary>
    /// Pairs text labels with option entry fields, and makes it easier to fetch option values
    /// </summary>
    private abstract class Option : PositionedMenuObject
    {
        protected MenuTabWrapper tabWrapper;
        protected UIelementWrapper fieldWrapper;

        private MenuLabel label;
        public UIconfig field;
        
        // Each option class overrides some of these depending on what kind of option it is
        public virtual bool ValueBool { get; set; }
        public virtual int ValueInt { get; set; }
        public virtual float ValueFloat { get; set; }
        public virtual string ValueString { get; set; }
        public virtual bool GreyedOut
        {
            get { return field.greyedOut; }
            set { field.greyedOut = value; }
        }

        protected Option(RWMenu menu, MenuObject owner, Vector2 pos, ConfigurableBase config) 
            : base(menu, owner, pos)
        {
            tabWrapper = new MenuTabWrapper(menu, this);

            label = new MenuLabel(menu, this, config.info.Tags[0] as string, new Vector2(0f, 15f), default, true) 
                { label = { alignment = FLabelAlignment.Left } };
            
            subObjects.Add(label);
            subObjects.Add(tabWrapper);
        }
        
        public virtual MenuObject GetSelectable()
        {
            return fieldWrapper;
        }
    } 

    private class CheckBoxOption : Option
    {
        public override bool ValueBool
        {
            get { return ((OpCheckBox)field).GetValueBool(); }
            set { ((OpCheckBox)field).SetValueBool(value); }
        }

        public CheckBoxOption(RWMenu menu, MenuObject owner, Vector2 pos, Configurable<bool> config) 
            : base(menu, owner, pos, config)
        {
            field = new OpCheckBox(config, 
                new Vector2(((Dialog)menu).size.x / 2f - CENTER_MARGIN / 2f - EDGE_MARGIN - 24f, 0f))
            {
                description = config.info.description
            };
            fieldWrapper = new UIelementWrapper(tabWrapper, field);
        }
    }

    private class UpDownIntOption : Option
    {
        public override int ValueInt
        {
            get { return ((OpUpdown)field).GetValueInt(); }
            set { ((OpUpdown)field).SetValueInt(value); }
        }
        
        public UpDownIntOption(RWMenu menu, MenuObject owner, Vector2 pos, Configurable<int> config) 
            : base(menu, owner, pos, config) 
        {
            field = new OpUpdown(config, 
                new Vector2(((Dialog)menu).size.x / 2f - CENTER_MARGIN / 2f - EDGE_MARGIN - 60f, -3f), 60f)
            {
                description = config.info.description
            };
            fieldWrapper = new UIelementWrapper(tabWrapper, field);
        }
    }
    
    private class UpDownFloatOption : Option
    {
        public override float ValueFloat
        {
            get { return ((OpUpdown)field).GetValueFloat(); }
            set { ((OpUpdown)field).SetValueFloat(value); }
        }
        
        public UpDownFloatOption(RWMenu menu, MenuObject owner, Vector2 pos, Configurable<float> config) 
            : base(menu, owner, pos, config) 
        {
            field = new OpUpdown(config, 
                new Vector2(((Dialog)menu).size.x / 2f - CENTER_MARGIN / 2f - EDGE_MARGIN - 60f, -3f), 60f, 2)
            {
                description = config.info.description
            };
            fieldWrapper = new UIelementWrapper(tabWrapper, field);
        }
    }

    private class DropdownOption : Option
    {
        // Vars
        private string[] choices;
        
        public override int ValueInt
        {
            get { return choices.IndexOf(((OptionsMenu.OpComboBox2)field).value); }
            set { ((OptionsMenu.OpComboBox2)field).value = choices[value]; }
        }

        public override string ValueString
        {
            get { return ((OptionsMenu.OpComboBox2)field).value; }
            set { ((OptionsMenu.OpComboBox2)field).value = value; }
        }
    
        public DropdownOption(RWMenu menu, MenuObject owner, Vector2 pos, Configurable<string> config, string[] choices)
            : base(menu, owner, pos, config)
        {
            this.choices = choices;
            field = new OptionsMenu.OpComboBox2(config, 
                new Vector2(((Dialog)menu).size.x / 2f - CENTER_MARGIN / 2f - EDGE_MARGIN - 100f, -3f), 
                100f, choices)
            {
                description = config.info.description
            };
            
            ((OptionsMenu.OpComboBox2)field).OnListOpen += _ => MenuHooks.FocusablesLocked = true;
            ((OptionsMenu.OpComboBox2)field).OnListClose += _ => MenuHooks.FocusablesLocked = false;
            fieldWrapper = new UIelementWrapper(tabWrapper, field);
        }
    }

    private class TextFieldOption : Option
    {
        public override string ValueString
        {
            get { return ((OpTextBox)field).value; }
            set { ((OpTextBox)field).value = value; }
        }
        
        public TextFieldOption(RWMenu menu, MenuObject owner, Vector2 pos, Configurable<string> config, float sizeX, 
            bool allowSpace = false, bool infiniteLength = false)
            : base(menu, owner, pos, config)
        {
            field = new OpTextBox(config, 
                new Vector2(((Dialog)menu).size.x / 2f - CENTER_MARGIN / 2f - EDGE_MARGIN - sizeX, -3f), 
                sizeX)
            {
                description = config.info.description
            };
            if (allowSpace) ((OpTextBox)field).allowSpace = true;
            if (infiniteLength) ((OpTextBox)field).maxLength = int.MaxValue;
            fieldWrapper = new UIelementWrapper(tabWrapper, field);
        }
    }
    
    private class TextFieldIntOption : Option
    {
        public override int ValueInt
        {
            get { return ((OpTextBox)field).valueInt; }
            set { ((OpTextBox)field).valueInt = value; }
        }

        public override string ValueString
        {
            get { return ((OpTextBox)field).value; }
            set { ((OpTextBox)field).value = value; }
        }
        
        public TextFieldIntOption(RWMenu menu, MenuObject owner, Vector2 pos, Configurable<int> config, float sizeX)
            : base(menu, owner, pos, config)
        {
            field = new OpTextBox(config, 
                new Vector2(((Dialog)menu).size.x / 2f - CENTER_MARGIN / 2f - EDGE_MARGIN - sizeX, -3f), 
                sizeX)
            {
                description = config.info.description
            };
            fieldWrapper = new UIelementWrapper(tabWrapper, field);
        }
    }
}