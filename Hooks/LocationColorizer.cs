using Archipelago.MultiClient.Net.Colors;
using Archipelago.MultiClient.Net.Enums;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using System;
using System.Linq;
using UnityEngine;
using Menu;
using RainWorldRandomizer.MiscClasses;

namespace RainWorldRandomizer
{
    public static class LocationColorizer
    {
        /// <summary>
        /// Dummy class to make CWT take a <see cref="Color"/>
        /// </summary>
        private class ColorAsClass(Color color) { public Color color = color; }
        private static GCConditionalWeakTable<CollectToken, ColorAsClass> _tokenColors = new();
        private static GCConditionalWeakTable<FSprite, ColorAsClass> _shortcutColors = new();

        public static void ApplyHooks()
        {
            On.DataPearl.UniquePearlMainColor += OnDataPearl_UniquePearlMainColor;
            On.DataPearl.UniquePearlHighLightColor += OnDataPearl_UniquePearlHighLightColor;
            On.ShortcutGraphics.GenerateSprites += OnShortcutGraphics_GenerateSprites;
            On.KarmaFlower.DrawSprites += OnKarmaFlower_DrawSprites;
            On.Menu.EndgameMeter.GrafUpdate += EndgameMeter_GrafUpdate;

            _ = new Hook(typeof(CollectToken).GetProperty(nameof(CollectToken.TokenColor)).GetGetMethod(), OnGetTokenColor);
            IL.CollectToken.GoldCol += DontDarkenGoldTokens;
            IL.CollectToken.DrawSprites += DontDarkenGoldTokens;
            IL.CollectToken.InitiateSprites += DontDarkenGoldTokens;
            IL.CollectToken.AddToContainer += DontDarkenGoldTokens;
            IL.ShortcutGraphics.Draw += ShortcutGraphics_DrawIL;
        }

        public static void RemoveHooks()
        {
            On.DataPearl.UniquePearlMainColor -= OnDataPearl_UniquePearlMainColor;
            On.ShortcutGraphics.GenerateSprites -= OnShortcutGraphics_GenerateSprites;
            On.KarmaFlower.DrawSprites -= OnKarmaFlower_DrawSprites;
            On.Menu.EndgameMeter.GrafUpdate -= EndgameMeter_GrafUpdate;

            IL.CollectToken.GoldCol -= DontDarkenGoldTokens;
            IL.CollectToken.DrawSprites -= DontDarkenGoldTokens;
            IL.CollectToken.InitiateSprites -= DontDarkenGoldTokens;
            IL.CollectToken.AddToContainer -= DontDarkenGoldTokens;
            IL.ShortcutGraphics.Draw -= ShortcutGraphics_DrawIL;
        }

        /// <summary>
        /// Overrides the color of a token in world with its item classification color
        /// </summary>
        private static Color OnGetTokenColor(Func<CollectToken, Color> orig, CollectToken self)
        {
            if (!Plugin.RandomizerActive || !RandoOptions.ColorPickupsWithHints) return orig(self);

            // If color already found, continue to use it
            if (_tokenColors.TryGetValue(self, out ColorAsClass c)) return c.color;

            string tokenString = CollectTokenHandler.TokenToLocationName(self.placedObj?.data as CollectToken.CollectTokenData, self.room?.abstractRoom?.name);
            ColorAsClass color;

            // If the location isn't scouted, make the token white as a fallback
            if (tokenString is null || GetLocationFlags(tokenString) is not ItemFlags flags)
            {
                color = new ColorAsClass(Color.white);
                _tokenColors.Add(self, color);
                return color.color;
            }

            color = new ColorAsClass(ItemFlagsToColor(flags));
            _tokenColors.Add(self, color);
            return color.color;
        }

        /// <summary>
        /// When overriding token colors, make every token think it is a blue token
        /// </summary>
        private static void DontDarkenGoldTokens(ILContext il)
        {
            ILCursor c = new(il);

            while(c.TryGotoNext(MoveType.After, x => x.MatchCallOrCallvirt(typeof(CollectToken).GetProperty(nameof(CollectToken.blueToken)).GetGetMethod())))
            {
                c.EmitDelegate(AlwaysUseLightColor);
            }

            return;

            static bool AlwaysUseLightColor(bool origVal)
            {
                return origVal || (Plugin.RandomizerActive && RandoOptions.ColorPickupsWithHints);
            }
        }

        /// <summary>
        /// Overrides the color of a pearl with its item classification color
        /// </summary>
        private static Color OnDataPearl_UniquePearlMainColor(On.DataPearl.orig_UniquePearlMainColor orig, DataPearl.AbstractDataPearl.DataPearlType pearlType)
        {
            Color origRet = orig(pearlType);
            if (!Plugin.RandomizerActive || !RandoOptions.ColorPickupsWithHints) return origRet;

            string pearlString = Plugin.RandoManager.GetLocations()
                .FirstOrDefault(l => l.kind == LocationInfo.LocationKind.Pearl && l.internalDesc == pearlType.value)
                ?.internalName;

            if (pearlString is null)
            {
                if (pearlType == DataPearl.AbstractDataPearl.DataPearlType.Red_stomach
                    || pearlType == MoreSlugcats.MoreSlugcatsEnums.DataPearlType.Spearmasterpearl)
                {
                    return origRet;
                }
                
                return Color.black;
            }

            // If the location isn't scouted, leave it as default color
            if (GetLocationFlags(pearlString) is not ItemFlags flags)
            {
                return origRet;
            }
            
            return ItemFlagsToColor(flags);
        }
        
        private static Color? OnDataPearl_UniquePearlHighLightColor(On.DataPearl.orig_UniquePearlHighLightColor orig, DataPearl.AbstractDataPearl.DataPearlType pearlType)
        {
            if (!Plugin.RandomizerActive || !RandoOptions.ColorPickupsWithHints
                || pearlType == DataPearl.AbstractDataPearl.DataPearlType.Red_stomach
                || pearlType == MoreSlugcats.MoreSlugcatsEnums.DataPearlType.Spearmasterpearl)
            {
                return orig(pearlType);
            }
            
            return null;
        }

        /// <summary>
        /// Find and store an item classification color for any shelter connection when the room is entered
        /// </summary>
        private static void OnShortcutGraphics_GenerateSprites(On.ShortcutGraphics.orig_GenerateSprites orig, ShortcutGraphics self)
        {
            orig(self);
            if (!Plugin.RandomizerActive || !RandoOptions.ColorPickupsWithHints) return;

            Room myRoom = self.room;
            for (int i = 0; i < myRoom.shortcuts.Length; i++)
            {
                // Shortcut is non-hidden room exit and there is a shelter on the other side
                if (myRoom.shortcuts[i].shortCutType != ShortcutData.Type.RoomExit) continue;
                if (myRoom.world.GetAbstractRoom(myRoom.abstractRoom.connections[myRoom.shortcuts[i].destNode]) is not AbstractRoom destRoom) continue;
                if (self.entranceSprites[i, 0] is null) continue;
                if (!destRoom.shelter) continue;

                // Additionally ignore already collected shelter locations
                string shelterString = Plugin.RandoManager.GetLocations()
                    .FirstOrDefault(l => l.kind == LocationInfo.LocationKind.Shelter && l.internalDesc == destRoom.name && !l.Collected)
                    ?.internalName;

                if (shelterString is null || GetLocationFlags(shelterString) is not ItemFlags flags) continue;

                _shortcutColors.Add(self.entranceSprites[i, 0], new ColorAsClass(ItemFlagsToColor(flags)));
            }
        }

        /// <summary>
        /// Overrides the color of a shelter room connection with its item classification color
        /// </summary>
        private static void ShortcutGraphics_DrawIL(ILContext il)
        {
            ILCursor c = new(il);

            // Fetch the index for the local variable "l"
            int indexOfl = -1;
            c.GotoNext(x => x.MatchLdfld(typeof(ShortcutGraphics).GetField(nameof(ShortcutGraphics.entranceSprites), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)),
                x => x.MatchLdloc(out indexOfl));

            while (c.TryGotoNext(MoveType.After, x => x.MatchLdfld(typeof(RoomPalette).GetField(nameof(RoomPalette.shortCutSymbol)))))
            {
                c.Emit(OpCodes.Ldarg_0);
                c.Emit(OpCodes.Ldloc, indexOfl);
                c.EmitDelegate(ReplaceWithCustomColor);
            }

            return;

            static Color ReplaceWithCustomColor(Color origColor, ShortcutGraphics self, int index)
            {
                return _shortcutColors.TryGetValue(self.entranceSprites[index, 0], out ColorAsClass color) ? color.color : origColor;
            }
        }

        /// <summary>
        /// Overrides the color of a karma flower with its item classification color
        /// </summary>
        private static void OnKarmaFlower_DrawSprites(On.KarmaFlower.orig_DrawSprites orig, KarmaFlower self, RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            orig(self, sLeaser, rCam, timeStacker, camPos);
            if (!Plugin.RandomizerActive || !RandoOptions.ColorPickupsWithHints) return;

            if (!FlowerCheckHandler.TrackedFlowers.TryGetValue(self.abstractPhysicalObject, out LocationInfo loc)) return;
            if (loc.internalName is null || loc.Collected || GetLocationFlags(loc.internalName) is not ItemFlags flags) return;

            sLeaser.sprites[self.EffectSprite(0)].color = ItemFlagsToColor(flags);
        }

        /// <summary>
        /// Overrides the color of a passage meter with its item classification color
        /// </summary>
        private static void EndgameMeter_GrafUpdate(On.Menu.EndgameMeter.orig_GrafUpdate orig, EndgameMeter self, float timeStacker)
        {
            orig(self, timeStacker);
            if (!Plugin.RandomizerActive || !RandoOptions.ColorPickupsWithHints) return;

            string passageString = Plugin.RandoManager.GetLocations()
                .FirstOrDefault(l => l.kind == LocationInfo.LocationKind.Passage && l.internalDesc == self.tracker.ID.value)
                ?.internalName;

            if (passageString is null || GetLocationFlags(passageString) is not ItemFlags flags) return;

            self.glowSprite.color = ItemFlagsToColor(flags);
            self.circleSprite.color = Color.Lerp(self.circleSprite.color, ItemFlagsToColor(flags), 0.5f);
            self.symbolSprite.color = Color.Lerp(self.symbolSprite.color, ItemFlagsToColor(flags), 0.5f);
        }

        private static ItemFlags? GetLocationFlags(string locInternalName)
        {
            if (Plugin.ArchipelagoActive)
            {
                return SaveManager.ScoutedLocations.TryGetValue(locInternalName, out ItemFlags flags) ? flags : null;
            }

            if (Plugin.VanillaManager.GetUnlockAtLocation(locInternalName)?.importance is Unlock.Importance flag)
            {
                return flag switch
                {
                    Unlock.Importance.Useful => ItemFlags.NeverExclude,
                    Unlock.Importance.Trap => ItemFlags.Trap,
                    Unlock.Importance.Progression => ItemFlags.Advancement,
                    _ => ItemFlags.None
                };
            }

            return null;
        }
        
        /// <summary>
        /// Get the color associated with an <see cref="ItemFlags"/>
        /// </summary>
        private static Color ItemFlagsToColor(ItemFlags flags)
        {
            if ((int)(flags & ItemFlags.Advancement) > 0) return ArchipelagoConnection.palette[PaletteColor.Magenta];
            if ((int)(flags & (ItemFlags.NeverExclude | ItemFlags.Trap)) > 0) return ArchipelagoConnection.palette[PaletteColor.Blue];
            return ArchipelagoConnection.palette[PaletteColor.Cyan];
        }
    }
}
