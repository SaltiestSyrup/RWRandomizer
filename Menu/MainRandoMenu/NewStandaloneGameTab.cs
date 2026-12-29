using System.Threading.Tasks;
using Menu;
using Menu.Remix;
using Newtonsoft.Json;
using RainWorldRandomizer.Generation;
using RainWorldRandomizer.SaveData;
using RWCustom;
using UnityEngine;
using RWMenu = Menu.Menu;

namespace RainWorldRandomizer.Menu;

public class NewStandaloneGameTab : PositionedMenuObject
{
    // Determines the order and profile illustrations of each selectable slugcat
    private readonly (string, string, string)[] slugcatInfos =
    [
        ("Yellow", "illustrations", MenuHelpers.GetSlugcatPortrait(SlugcatStats.Name.Yellow)),
        ("White", "illustrations", MenuHelpers.GetSlugcatPortrait(SlugcatStats.Name.White)),
        ("Red", "illustrations", MenuHelpers.GetSlugcatPortrait(SlugcatStats.Name.Red)),
        ("Gourmand", "illustrations", MenuHelpers.GetSlugcatPortrait(new SlugcatStats.Name("Gourmand"))),
        ("Artificer", "illustrations", MenuHelpers.GetSlugcatPortrait(new SlugcatStats.Name("Artificer"))),
        ("Spear", "illustrations", MenuHelpers.GetSlugcatPortrait(new SlugcatStats.Name("Spear"))),
        ("Rivulet", "illustrations", MenuHelpers.GetSlugcatPortrait(new SlugcatStats.Name("Rivulet"))),
        ("Saint", "illustrations", MenuHelpers.GetSlugcatPortrait(new SlugcatStats.Name("Saint"))),
        ("Watcher", "illustrations", MenuHelpers.GetSlugcatPortrait(new SlugcatStats.Name("Watcher"))),
        ("Inv", "illustrations", MenuHelpers.GetSlugcatPortrait(new SlugcatStats.Name("Inv"))),
        ("Import", "illustrations", "import_scug")
    ];

    // Elements
    private PortraitButton[] slugcatButtons;
    private DialogBoxAsyncWait generationWaitDialog;
    private DialogNotify generateResultDialog;

    // Vars
    private const float PORTRAIT_START_HEIGHT = 90f;
    private Task generateTask;

    public NewStandaloneGameTab(RWMenu menu, MenuObject owner, Vector2 pos) : base(menu, owner, pos)
    {
        slugcatButtons = new PortraitButton[slugcatInfos.Length];
        for (int i = 0; i < slugcatInfos.Length; i++)
        {
            // The most magical numbers you've ever seen
            // (getting quite sick of programmatic UI)
            Vector2 buttonPos = i switch
            {
                // X = (Portrait & Margin Width * Index Within Row) - ((Portrait & Margin Width / 2) * (Num in row - 1)) - (Portrait Width / 2)
                // Y = Static Offset - (Portrait & Margin Width * Row)
                < 3 => new Vector2(110f * i - 55f * 2 - 47f, PORTRAIT_START_HEIGHT),
                < 8 => new Vector2(110f * (i - 3) - 55f * 4 - 47f, PORTRAIT_START_HEIGHT - 115f),
                _ => new Vector2(110f * (i - 8) - 55f * 2 - 47f, PORTRAIT_START_HEIGHT - 115f * 2f)
            };
            slugcatButtons[i] = new PortraitButton(menu, this, $"SLUG-{slugcatInfos[i].Item1}", buttonPos,
                slugcatInfos[i].Item2, slugcatInfos[i].Item3);
            subObjects.Add(slugcatButtons[i]);

            // Hardcoded selectables!!! Yay!!
            switch (i)
            {
                case 0:
                    slugcatButtons[i].nextSelectable[0] = slugcatButtons[i];
                    slugcatButtons[i].nextSelectable[1] = ((CreateNewGamePage)owner).modeButtons[0];
                    break;
                case 1 or 2:
                    slugcatButtons[i].nextSelectable[1] = ((CreateNewGamePage)owner).modeButtons[0];
                    break;
                case 3:
                    slugcatButtons[i].nextSelectable[1] = slugcatButtons[0];
                    break;
                case 4 or 5 or 6:
                    slugcatButtons[i].nextSelectable[1] = slugcatButtons[i - 4];
                    slugcatButtons[i - 4].nextSelectable[3] = slugcatButtons[i];
                    break;
                case 7:
                    slugcatButtons[i].nextSelectable[1] = slugcatButtons[2];
                    break;
                case 8:
                    slugcatButtons[i].nextSelectable[1] = slugcatButtons[4];
                    slugcatButtons[i].nextSelectable[3] = slugcatButtons[i];
                    slugcatButtons[3].nextSelectable[3] = slugcatButtons[i];
                    slugcatButtons[4].nextSelectable[3] = slugcatButtons[i];
                    break;
                case 9:
                    slugcatButtons[i].nextSelectable[1] = slugcatButtons[5];
                    slugcatButtons[i].nextSelectable[3] = slugcatButtons[i];
                    slugcatButtons[5].nextSelectable[3] = slugcatButtons[i];
                    break;
                case 10:
                    slugcatButtons[i].nextSelectable[1] = slugcatButtons[6];
                    slugcatButtons[i].nextSelectable[2] = slugcatButtons[i];
                    slugcatButtons[i].nextSelectable[3] = slugcatButtons[i];
                    slugcatButtons[6].nextSelectable[3] = slugcatButtons[i];
                    slugcatButtons[7].nextSelectable[3] = slugcatButtons[i];
                    break;
            }

            if (i > 0)
            {
                slugcatButtons[i].nextSelectable[0] = slugcatButtons[i - 1];
                slugcatButtons[i - 1].nextSelectable[2] = slugcatButtons[i];
            }
        }
    }

    public override void Singal(MenuObject sender, string message)
    {
        base.Singal(sender, message);

        if (message.StartsWith("SLUG-"))
        {
            // Paste from clipboard
            if (message == "SLUG-Import")
            {
                ImportFromClipboard();
            }
            // Prompt option creation
            else if (ExtEnumBase.TryParse(typeof(SlugcatStats.Name), message.Substring(5), false, out ExtEnumBase slugcat))
            {
                ((CreateNewGamePage)owner).chosenSlugcat = (SlugcatStats.Name)slugcat;
                SaveFile file = new SaveFile
                {
                    slugcat = slugcat.value,
                    isDownpourDLC = ModManager.MSC,
                    isWatcherDLC = ModManager.Watcher
                };
                ((RandomizerMenu)menu).optionsDialog = new OptionsDialog(menu.manager,
                    OptionsDialog.Mode.StandaloneNew, file,
                    () =>
                    {
                        ((RandomizerMenu)menu).optionsDialog.OutputToSaveFile(ref file);
                        RandoOptions.LoadedOptions = file.options;
                        Generate((SlugcatStats.Name)slugcat, file.options);
                    });
                menu.PlaySound(SoundID.MENU_Button_Standard_Button_Pressed);
                menu.manager.ShowDialog(((RandomizerMenu)menu).optionsDialog);
            }
        }
    }

    public override void Update()
    {
        base.Update();
        if (generateTask?.IsCompleted ?? false)
        {
            page.subObjects.Remove(generationWaitDialog);
            generationWaitDialog.RemoveSprites();
            generationWaitDialog = null;

            if (SaveTracker.ActiveGenerator.CurrentStage == VanillaGenerator.GenerationStep.Complete)
            {
                Singal(this, "START_NEW_GAME");
                Plugin.Log.LogDebug(SaveTracker.ActiveGenerator.generationLog);
            }
            else
            {
                string message;
                if (generateTask.IsFaulted && generateTask.Exception is not null)
                {
                    message = $"Failed to generate with exception:\n\n" +
                              $"{generateTask.Exception.InnerException?.Message ?? generateTask.Exception.Message}\n\n" +
                              $"See BepInEx/LogOutput.log for more details.";
                }
                else
                {
                    message = "Failed to generate due to an unknown error.\n\n" +
                              "See BepInEx/LogOutput.log for more details.";
                }

                Plugin.Log.LogDebug(SaveTracker.ActiveGenerator.generationLog);
                Plugin.Log.LogError("Failed to generate with exception:\n" +
                                    $"{generateTask.Exception?.InnerException?.Message
                                       ?? generateTask.Exception?.Message
                                       ?? "UNKNOWN??"}");

                generateResultDialog = new DialogNotify(
                    message,
                    new Vector2(350f, 200f),
                    menu.manager, () => { });
                menu.manager.ShowDialog(generateResultDialog);
            }

            generateTask = null;
        }
    }

    private void Generate(SlugcatStats.Name slugcat, OptionStruct options)
    {
        if (!TokenCachePatcher.hasLoadedCache)
        {
            generateResultDialog = new DialogNotify(
                "Failed to start randomizer, token cache data missing or corrupt. Try reloading mods to update cache",
                menu.manager, () => { });
            menu.manager.dialogStack.Add(generateResultDialog);
            return;
        }

        generationWaitDialog = new DialogBoxAsyncWait(menu, page, "Generating...",
                new Vector2(Custom.GetScreenOffsets()[0] + menu.manager.rainWorld.screenSize.x / 2 - 125f,
                    menu.manager.rainWorld.screenSize.y / 2 - 75f),
                new Vector2(250f, 150f))
            { loadingSpinner = { animSpeed = 0.5f } };
        page.subObjects.Add(generationWaitDialog);

        SaveTracker.ActiveGenerator = new VanillaGenerator(slugcat, SlugcatStats.SlugcatToTimeline(slugcat), options);
        generateTask = SaveTracker.ActiveGenerator.BeginGeneration();
    }

    private void ImportFromClipboard()
    {
        string clipboardText = UniClipboard.GetText();
        
        CompleteOptionStruct options;
        try
        {
            options = JsonConvert.DeserializeObject<CompleteOptionStruct>(clipboardText);
        }
        catch (JsonException e)
        {
            Plugin.Log.LogWarning($"Failed to deserialize game from clipboard:\n{e}");
            DialogNotify dialog = new DialogNotify("Failed to parse clipboard text.", 
                menu.manager, () => { });
            menu.manager.ShowDialog(dialog);
            return;
        }
        
        if (ModManager.MSC != options.MSC || ModManager.Watcher != options.Watcher)
        {
            DialogNotify dialog = new DialogNotify(
                "Enabled DLCs do not match the ones specified in the options.\n" +
                "With these options, you must have the following DLCs set:\n\n" +
                $"More Slugcats - {options.MSC}\nWatcher - {options.Watcher}", 
                menu.manager, () => { });
            menu.manager.ShowDialog(dialog);
            return;
        }
        
        ((CreateNewGamePage)owner).chosenSlugcat = new SlugcatStats.Name(options.slugcat);
        
        SaveFile file = new SaveFile
        {
            slugcat = options.slugcat,
            isDownpourDLC = options.MSC,
            isWatcherDLC = options.Watcher,
            options = options.options
        };

        ((RandomizerMenu)menu).optionsDialog = new OptionsDialog(menu.manager,
            OptionsDialog.Mode.StandaloneNew, file,
            () =>
            {
                RandoOptions.LoadedOptions = file.options;
                Generate(new SlugcatStats.Name(options.slugcat), file.options);
            });
        
        if (!((RandomizerMenu)menu).optionsDialog.failedToInitialize)
        {
            menu.PlaySound(SoundID.MENU_Button_Standard_Button_Pressed);
            menu.manager.ShowDialog(((RandomizerMenu)menu).optionsDialog);
        }
        else
        {
            menu.manager.StopSideProcess(((RandomizerMenu)menu).optionsDialog);
            DialogNotify dialog = new DialogNotify("Failed to start game, options are invalid.", 
                menu.manager, () => { });
            menu.manager.ShowDialog(dialog);
        }
        
    }

    private class PortraitButton : SimpleButton
    {
        private MenuIllustration portrait;
        private MenuLabel hintLabel;

        public PortraitButton(RWMenu menu, MenuObject owner, string signalText, Vector2 pos,
            string folderName, string fileName)
            : base(menu, owner, "", signalText, pos, new Vector2(94f, 94f))
        {
            portrait = new MenuIllustration(menu, this, folderName, fileName, new Vector2(5f, 5f), true, false);
            subObjects.Add(portrait);

            if (signalText == "SLUG-Import")
            {
                hintLabel = new MenuLabel(menu, this, "Paste options from clipboard", 
                    new Vector2(size.x / 2f, -15f), new Vector2(), false);
                subObjects.Add(hintLabel);
            }
        }

        public override void Update()
        {
            base.Update();

            if (signalText == "SLUG-Import")
            {
                hintLabel.label.alpha = Selected ? 1f : 0f;
            }

            portrait.color = buttonBehav.greyedOut ? new Color(0.2f, 0.2f, 0.2f) : Color.white;
        }
    }
}