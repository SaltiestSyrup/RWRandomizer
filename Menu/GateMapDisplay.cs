using Menu;
using RainWorldRandomizer.WatcherIntegration;
using RWCustom;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using RWMenu = Menu.Menu;

namespace RainWorldRandomizer.Menu
{
    public sealed class GateMapDisplay : RoundedRect
    {
        // Constants
        private static readonly Color COLOR_ACCESSIBLE = Color.white;

        private static readonly Color COLOR_INACCESSIBLE = new(0.2f, 0.2f, 0.2f);

        // public static Dictionary<string, string> regionCodeLookup = Plugin.RegionNamesMap.ToDictionary(x => x.Value, x => x.Key);
        private static readonly List<string> WatcherNodeOrder =
        [
            null, "WARB", "WARC", "WSSR", "WORA", "WRSA", "WARA", "WARB*",
            null, "WARE", "WVWB", null, "WBLA", "WAUA", "WPTA", "WARC*",
            "WRFB", "WTDA", "WSKC", "WARD", "WMPA", "WTDA*", "WSKC*", "WVWA*",
            "WVWA", "WTDB", "WARG", "WSKD", null, null, null, null,
            "WRRA", "WRFA", "WPGA", "WSKA", null, "WHIR", "WGWR", "<P>",
            null, "WSKB", null, null, "WARF", "WSUR", "WDSR", "<FQ>",
        ];

        // Elements
        private Dictionary<string, Node> nodes = [];
        private Dictionary<string, Connector> connectors = [];
        private MenuLabel regionLabel;
        private CheckIconContainer checkIconContainer;

        // Vars
        public bool inputDisabled;
        private List<LocationInfo> locationInfos;
        private Node highlightedNode;
        private bool highlightLocked;

        public static string Scug
        {
            get { return Plugin.RandoManager.currentSlugcat?.value ?? "White"; }
        }

        private static string CurrentRegion
        {
            get { return (Custom.rainWorld.processManager.currentMainLoop as RainWorldGame)?.world.name; }
        }

        private static string ActualStartRegion
        {
            get { return Plugin.RandoManager.customStartDen.Split('_')[0].ToUpperInvariant(); }
        }

        public GateMapDisplay(RWMenu menu, MenuObject owner, Vector2 pos) : base(menu, owner, pos, default, true)
        {
            bool warpMenu = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("LeeMoriya.Warp");
            size = Scug is "Watcher" ? new Vector2(540f, 300f) : new Vector2(320f, 240f);
            fillAlpha = 1f;

            // --- Node Graph ---

            // Nodes have to exist before the connectors, but we want the connectors to be behind the nodes.
            CreateNodes();
            CreateConnectors();
            ParseLocationStatus();
            foreach (Connector connector in connectors.Values)
            {
                Container.AddChild(connector);
                // For some reason, nested containers get this screen size offset applied from somewhere.
                // This doesn't happen when Warp Menu is enabled, I guess because it fixes the bug?
                // So correct for the ghost offset only if Warp Menu isn't present.
                if (!warpMenu)
                {
                    connector.SetPosition(connector.GetPosition() -
                                          new Vector2((1366 - Custom.rainWorld.screenSize.x) / 2, 0f));
                }
            }

            subObjects.AddRange(nodes.Values);

            HashSet<string> gates =
                Plugin.RandoManager.GetGatesStatus()
                    .Where(x => x.Value)
                    .Select(x => x.Key)
                    .Union(Plugin.RandoManager.GetAllOpenWarps().Select(x => $"Warp-{x}"))
                    .Union(Constants.ForceOpenGates)
                    .ToHashSet();

            foreach (string gate in gates)
            {
                if (connectors.TryGetValue(gate, out Connector connector)) connector.SetAccessible(true);
            }

            foreach (string nodeName in GetAccessibleNodes(gates))
            {
                if (nodes.TryGetValue(nodeName, out Node node)) node.Accessible = true;
            }

            // --- Other Elements ---

            regionLabel = new MenuLabel(menu, this, "", new Vector2(size.x / 2 + 0.01f, 15.01f), default, false);
            subObjects.Add(regionLabel);

            checkIconContainer = new CheckIconContainer(menu, this,
                new Vector2(size.x + 10f, 0f),
                new Vector2(260f, size.y));
            subObjects.Add(checkIconContainer);

            SetHighlightedRegion(CurrentRegion);
        }

        /// <summary>
        /// Determine whether a particular gate is usable in either direction.
        /// </summary>
        /// <param name="key">The gate name ("GATE_A_B").</param>
        /// <returns>Two <see cref="bool"/>s - one for whether going from region A to region B is possible, and one for B to A.
        /// Note that which region is A and which is B is dependent only on the gate name, not on the physical position of the regions.</returns>
        public static bool[] CanUseGate(string key)
        {
            if (key.StartsWith("GATE_") || key.StartsWith("Warp-")) key = key.Substring(5);

            // (Most) Daemon warps are one way entering Daemon
            if (key.Contains("WRSA") && !key.Contains("WORA") && !key.Contains("WARA"))
            {
                if (Plugin.RandoManager.Ripple.y < 5f) return [false, false]; // No access unless at Ripple 9
                string[] split = key.Split('-');
                if (split[0] == "WRSA") return [false, true];
                return [true, false];
            }

            return key switch
            {
                "LF_SB" => Scug is "Saint" ? [true, true] : [true, false],
                "SL_MS" => [false, true],
                "OE_SU" => [true, false],
                "UW_SL" => Scug is "Artificer" or "Spear" ? [true, true] : [false, false],
                "SL_VS" => Scug is "Artificer" ? [false, false] : [true, true],

                "WRFB-WTDB" => [false, true],
                "WARE-WRFB" => [false, true],
                "WARE-WSKC" => [true, false],
                "WARD-WVWB" => [false, true],
                "WBLA-WVWB" => [true, false],
                "WBLA-WTDA" => [false, true],
                "WARF-WTDA" => [true, false],
                "WPTA-WSKC" => [false, true],
                "WARA-WPTA" => [false, true],
                "WARC-WVWA" => [false, true],
                "WARA-WARC" => [false, true],
                "WARA-WARB" => [false, true],
                "WARA-WAUA" => [true, false],
                "WARD-WSSR" => [true, false],
                "WORA-WSSR" => [false, true],
                "WARA-WRSA" => [false, true],

                _ => [true, true],
            };
        }

        public override void Update()
        {
            base.Update();

            // So incredibly hacky, but we need to stop input when spoiler menu is active 
            inputDisabled = MenuHooks.SpoilerMenu != null;
            
            if (MouseOver
                && !highlightLocked
                && !inputDisabled
                && nodes.FirstOrDefault(x => x.Value.MouseOver) is { Key: string, Value: Node node })
            {
                SetHighlightedRegion(node);
            }
        }

        public override void Singal(MenuObject sender, string message)
        {
            base.Singal(sender, message);
            if (message.Equals("NODE_TOGGLE_HIGHLIGHT") && !inputDisabled)
            {
                if (highlightLocked && ((sender as Node)?.current ?? false))
                {
                    highlightLocked = false;
                }
                else
                {
                    highlightLocked = true;
                    SetHighlightedRegion(sender as Node);
                }
            }
        }

        private void ParseLocationStatus()
        {
            locationInfos = Plugin.RandoManager.GetLocations().OrderBy(l => l.internalName).ToList();
            foreach (KeyValuePair<string, Node> pair in nodes)
            {
                LocationInfo[] nodeInfos = locationInfos.Where(x => GetNodeName(x.region) == pair.Key).ToArray();
                pair.Value.completion = nodeInfos.Count(x => x.Collected) / (float)nodeInfos.Length;
            }
        }

        private void CreateNodes()
        {
            if (Scug is "Watcher")
            {
                Vector2 runningPos = new(40f, 40f);

                foreach (string nodeName in WatcherNodeOrder)
                {
                    if (nodeName is not null)
                    {
                        string displayName = nodeName switch
                        {
                            "<FQ>" => "FQ",
                            "<P>" => "P",
                            _ => nodeName.Substring(1, 3)
                        };
                        nodes[nodeName] = new Node(menu, this, runningPos, nodeName, displayName);

                        // Change color if Sentient Rot present
                        if (Plugin.Singleton.Game.GetStorySession?.saveState.miscWorldSaveData
                                .regionsInfectedBySentientRot.Contains($"w{displayName.ToLowerInvariant()}") is true
                            || Region.IsSentientRotRegion($"w{displayName.ToLowerInvariant()}"))
                        {
                            nodes[nodeName].colorAccessible = RainWorld.RippleColor;
                            nodes[nodeName].colorInaccessible = RainWorld.RippleColor * 0.6f;
                            nodes[nodeName].Accessible = false; // Refresh color
                        }
                    }

                    runningPos += runningPos.x < 460f ? new Vector2(60f, 0f) : new Vector2(-420f, 40f);
                }

                return;
            }

            // Nodes which are always present, regardless of gamestate.
            nodes["SB"] = new Node(menu, this, new Vector2(40f, 40f), "SB");
            nodes["DS"] = new Node(menu, this, new Vector2(100f, 40f), Scug is "Saint" ? "UG" : "DS");
            nodes["LF"] = new Node(menu, this, new Vector2(40f, 80f), "LF");
            nodes["SU"] = new Node(menu, this, new Vector2(100f, 80f), "SU");
            nodes["GW"] = new Node(menu, this, new Vector2(160f, 80f), "GW");
            nodes["HI"] = new Node(menu, this, new Vector2(100f, 120f), "HI");
            nodes["SH"] = new Node(menu, this, new Vector2(160f, 120f), Scug is "Saint" ? "CL" : "SH");
            nodes["SL"] = new Node(menu, this, new Vector2(220f, 120f), Scug is "Artificer" or "Spear" ? "LM" : "SL");
            nodes["SI"] = new Node(menu, this, new Vector2(40f, 160f), "SI");
            nodes["CC"] = new Node(menu, this, new Vector2(100f, 160f), "CC");
            nodes["<P>"] = new Node(menu, this, new Vector2(280f, 40f), "<P>", "P");

            if (ModManager.MSC)
            {
                nodes["VS"] = new Node(menu, this, new Vector2(40f, 120f), "VS");
                if (Scug is "White" or "Yellow" or "Gourmand")
                    nodes["OE"] = new Node(menu, this, new Vector2(70f, 60f), "OE");
                if (Scug is "Artificer" || (RandoOptions.ForceOpenMetropolis && Scug is not "Saint")) 
                    nodes["LC"] = new Node(menu, this, new Vector2(160f, 200f), "LC");
                if (Scug is not "Artificer")
                    nodes["MS"] = new Node(menu, this, new Vector2(280f, 160f), Scug is "Spear" ? "DM" : "MS");
                if (Scug is "Saint")
                    nodes["HR"] = new Node(menu, this, new Vector2(70f, 60f), "HR");
                nodes["<FQ>"] = new Node(menu, this, new Vector2(280f, 80f), "<FQ>", "FQ");
            }

            if (Scug is not "Saint")
            {
                nodes["UW"] = new Node(menu, this, new Vector2(160f, 160f), "UW");
                nodes["SS"] = new Node(menu, this, new Vector2(220f, 160f), Scug is "Rivulet" ? "RM" : "SS");
            }
        }

        private void CreateConnectors()
        {
            if (Scug is "Watcher")
            {
                // List every node that is connected to neighboring nodes in a specific way.
                // The first item is how many places to jump in the array to get from A to B.
                // The second and third items are which side of node A and which side of node B to connect.
                List<ValueTuple<int, int, int, List<int>>> directives =
                [
                    new(1, 0, 4, [1, 3, 4, 5, 6, 18, 19, 25, 26, 32, 33, 34]), // to right
                    new(8, 2, 6, [1, 2, 6, 9, 12, 14, 15, 16, 19]), // to above
                    new(9, 1, 5, [6, 9, 10, 12, 14, 16, 17, 32, 35]), // to upper right
                    new(7, 3, 7, [6, 9, 19, 25, 27]), // to upper left
                    new(2, 0, 4, [10]), // 2 to the right
                    new(16, 2, 6, [3]), // 2 to above
                    new(3, 0, 4, [41]), // 3 to the right
                    new(24, 2, 6, [20]), // 3 to above
                    new(11, 1, 5, [33]), // 3 right, 1 above
                    new(17, 1, 5, [27]), // 1 right, 2 above
                    new(23, 3, 7, [21]) // 1 left, 3 above
                ];

                foreach ((int, int, int, List<int>) directive in directives)
                {
                    foreach (int num in directive.Item4)
                    {
                        string leftName = WatcherNodeOrder[num];
                        string rightName = WatcherNodeOrder[num + directive.Item1];
                        string keyName = string.Join("-",
                            (new[] { leftName.TrimEnd('*'), rightName.TrimEnd('*') }).OrderBy(x => x));

                        // One-ways
                        if (CanUseGate(keyName)[0] ^ CanUseGate(keyName)[1])
                        {
                            Vector2[] vertices =
                            [
                                nodes[leftName].FetchDirection(directive.Item2),
                                nodes[rightName].FetchDirection(directive.Item3)
                            ];
                            // Invert direction if ST is on the other side of the warp string XOR the nodes were swapped when making the warp string
                            if (!CanUseGate(keyName)[0] ^
                                string.Compare(leftName, rightName, StringComparison.InvariantCulture) > 0)
                                vertices = [vertices[1], vertices[0]];

                            connectors[$"Warp-{keyName}"] = Connector.OneWay(vertices);
                        }
                        else
                        {
                            connectors[$"Warp-{keyName}"] = new(
                                nodes[leftName].FetchDirection(directive.Item2),
                                nodes[rightName].FetchDirection(directive.Item3));
                        }

                        if ((Plugin.Singleton.Game.GetStorySession?.saveState)
                            .WarpIsSealed(leftName.TrimEnd('*'), rightName.TrimEnd('*')))
                        {
                            connectors[$"Warp-{keyName}"].colorAccessible =
                                RainWorld.GoldRGB * 2.3f; // new Color(1f, 199f / 255f, 124 / 255f);
                            connectors[$"Warp-{keyName}"].colorInaccessible =
                                RainWorld.GoldRGB * 1.1f; // new Color(129f / 255f, 86f / 255f, 29f / 255f);
                            connectors[$"Warp-{keyName}"].SetAccessible(false); // Refresh color
                        }
                    }
                }

                return;
            }

            // Vanilla connections that always exist (except SI_LF).
            connectors["GATE_SU_DS"] = new Connector(nodes["SU"].Bottom, nodes["DS"].Top);
            connectors["GATE_SU_HI"] = new Connector(nodes["HI"].Bottom, nodes["SU"].Top);
            connectors["GATE_LF_SU"] = new Connector(nodes["LF"].Right, nodes["SU"].Left);
            connectors["GATE_DS_GW"] = new Connector(false, nodes["DS"].Right, 45, 30);
            connectors["GATE_DS_SB"] = new Connector(nodes["SB"].Right, nodes["DS"].Left);
            connectors["GATE_GW_SL"] = new Connector(nodes["GW"].TopRight, nodes["SL"].BottomLeft);
            connectors["GATE_HI_CC"] = new Connector(nodes["CC"].Bottom, nodes["HI"].Top);
            connectors["GATE_HI_GW"] = new Connector(nodes["HI"].BottomRight, nodes["GW"].TopLeft);
            connectors["GATE_HI_SH"] = new Connector(nodes["HI"].Right, nodes["SH"].Left);
            connectors["GATE_LF_SB"] = Connector.OneWay(nodes["LF"].Bottom, nodes["SB"].Top);
            connectors["GATE_SB_SL"] = new Connector(true, nodes["SB"].Bottom, -10, 180, 90);
            connectors["GATE_SI_CC"] = new Connector(nodes["SI"].Right, nodes["CC"].Left);


            if (Scug is not "Saint")
            {
                connectors["GATE_CC_UW"] = new Connector(nodes["CC"].Right, nodes["UW"].Left);
                connectors["GATE_SH_UW"] = new Connector(nodes["UW"].Bottom, nodes["SH"].Top);
                connectors["GATE_SS_UW"] = new Connector(nodes["UW"].TopRight, nodes["SS"].TopLeft);
                connectors["GATE_UW_SS"] = new Connector(nodes["UW"].BottomRight, nodes["SS"].BottomLeft);
                connectors["GATE_SH_SL"] = new Connector(nodes["SH"].Right, nodes["SL"].Left);
            }

            if (ModManager.MSC)
            {
                connectors["GATE_HI_VS"] = new Connector(nodes["VS"].Right, nodes["HI"].Left);
                connectors["GATE_SI_VS"] = new Connector(nodes["SI"].Bottom, nodes["VS"].Top);
                connectors["GATE_GW_SH"] = new Connector(nodes["SH"].Bottom, nodes["GW"].Top);
                connectors["GATE_SI_LF"] =
                    new Connector(false, nodes["SI"].Left, -10, -57, 0, float.NaN, -5, 0, -18, 10);
                connectors["GATE_SB_VS"] = new Connector(true, nodes["VS"].Bottom, -10, -25, -60, 10);

                connectors["GATE_SI_LF"] = Connector.Broken(
                    nodes["SI"].BottomRight,
                    new Vector2(20f, 0f), new Vector2(0f, -31f), default, new Vector2(0f, -5f), new Vector2(0f, -32f),
                    new Vector2(-20f, 0f));

                connectors["GATE_DS_CC"] = Connector.Wrapping(nodes["DS"].Bottom, new Vector2(0f, -30f),
                    nodes["CC"].Top, new Vector2(0f, 30f));
                connectors["GATE_SL_VS"] = Connector.Wrapping(nodes["VS"].Left, new Vector2(-30f, 0f),
                    nodes["SL"].Right, new Vector2(30f, 0f));

                if (Scug is "Artificer" || (RandoOptions.ForceOpenMetropolis && Scug is not "Saint")) 
                    connectors["GATE_UW_LC"] = new Connector(nodes["UW"].Top, nodes["LC"].Bottom);
                if (Scug is "Spear")
                {
                    connectors["GATE_DM_SL"] = new Connector(nodes["SL"].TopRight, nodes["MS"].Bottom);
                    connectors["GATE_SL_DM"] = new Connector(nodes["SL"].Top, nodes["MS"].BottomLeft);
                }

                if (Scug is not "Artificer" and not "Spear")
                {
                    connectors["GATE_MS_SL"] = new Connector(nodes["SL"].TopRight, nodes["MS"].Bottom);
                }

                if (Scug is "Rivulet" or "Saint")
                {
                    connectors["GATE_SL_MS"] = Connector.OneWay(nodes["MS"].BottomLeft, nodes["SL"].Top);
                }

                if (Scug is "Saint")
                {
                    connectors["GATE_SL_CL"] = new Connector(nodes["SH"].Right, nodes["SL"].Left);
                    connectors["GATE_SB_HR"] = new Connector(nodes["SB"].Right, nodes["HR"].Bottom);
                    connectors["GATE_SB_HR"].SetAccessible(Plugin.RandoManager.CurrentMaxKarma >= 9);
                }
                else
                {
                    connectors["GATE_UW_SL"] = new Connector(nodes["SL"].TopLeft, nodes["UW"].BottomRight);
                }

                if (Scug is "White" or "Yellow" or "Gourmand")
                {
                    connectors["GATE_OE_SU"] = Connector.OneWay(nodes["OE"].Right, nodes["SU"].Bottom);
                    connectors["GATE_SB_OE"] = new Connector(nodes["SB"].Top, nodes["OE"].Left);
                    // connectors["GATE_OE_SU"] = new Connector(true, nodes["SU"].Bottom + new Vector2(-5f, 0f), -10, -10);
                    // connectors["GATE_SB_OE"] = new Connector(true, nodes["SB"].Top + new Vector2(5f, 0f), 10, 10);
                }
            }
            else
            {
                // Without MSC, VS is not in the way of the SI_LF connection.
                connectors["GATE_SI_LF"] = new Connector(nodes["SI"].Bottom, nodes["LF"].Top);
            }
        }

        /// <summary>
        /// Given a list of currently held keys, determine which region nodes are accessible.
        /// </summary>
        private static IEnumerable<string> GetAccessibleNodes(HashSet<string> keys)
        {
            if (Scug == "Watcher")
            {
                if (!RandoOptions.DaemonKeys) // Warp to Daemon from anywhere
                    keys.Add($"Warp-{string.Join("-", new[] { ActualStartRegion, "WRSA" }.OrderBy(x => x))}");
                if (Plugin.RandoManager.CanDynamicWarp()) // Warp to Outer Rim from anywhere
                    keys.Add($"Warp-{string.Join("-", new[] { ActualStartRegion, "WORA" }.OrderBy(x => x))}");
            }

            if (Scug == "Saint" && Plugin.RandoManager.CurrentMaxKarma >= 9)
            {
                keys.Add("GATE_SB_HR");
            }

            List<string> ret = [GetNodeName(ActualStartRegion), "<FQ>", "<P>"];
            Dictionary<string, bool[]> keyDict = keys.ToDictionary(x => x, CanUseGate);
            bool updated = true;
            while (updated)
            {
                updated = false;
                foreach (KeyValuePair<string, bool[]> pair in keyDict)
                {
                    List<string> names = [.. pair.Key.Replace("_", "-").Split('-').Skip(1).Select(GetNodeName)];
                    bool[] usable = pair.Value;

                    for (int i = 0; i < 2; i++)
                    {
                        string here = names[i];
                        string there = names[1 - i];
                        if (usable[i] && ((ret.Contains(here) && !ret.Contains(there)) ||
                                          (ret.Contains($"{here}*") && !ret.Contains($"{there}*"))))
                        {
                            ret.Add(there);
                            ret.Add($"{there}*");
                            updated = true;
                        }
                    }
                }
            }

            return ret;
        }

        /// <summary>
        /// Get the name of the node associated with a given region code.
        /// </summary>
        private static string GetNodeName(string code)
        {
            return code switch
            {
                "LM" => "SL",
                "RM" => "SS",
                "UG" => "DS",
                "DM" => "MS",
                "CL" => "SH",
                _ => code,
            };
        }

        /// <summary>Get the code of the region actually represented by a given node.  null if the region does not exist in the current gamestate.</summary>
        private static string GetActualRegion(string node)
        {
            string scug = Scug;
            return node switch
            {
                "SL" => scug is "Artificer" or "Spear" ? "LM" : "SL",
                "SS" => scug is "Rivulet" ? "RM" : (scug is "Saint" ? null : "SS"),
                "DS" => scug is "Saint" ? "UG" : "DS",
                "MS" => scug is "Spear" ? "DM" : "MS",
                "SH" => scug is "Saint" ? "CL" : "SH",
                "UW" => scug is "Saint" ? null : "UW",
                _ => node,
            };
        }

        private void SetHighlightedRegion(string regionShort)
        {
            SetHighlightedRegion(nodes.TryGetValue(GetNodeName(regionShort), out Node node) ? node : null);
        }

        private void SetHighlightedRegion(Node node)
        {
            // Do nothing if this is already the highlighted node
            if (node == highlightedNode) return;

            // Reset current status of highlighted if it exists
            if (highlightedNode is not null)
            {
                highlightedNode.current = false;
                highlightedNode.lockedCurrent = false;
            }

            // If new node is null, just reset status
            if (node is null)
            {
                highlightedNode = null;
                regionLabel.text = "";
                return;
            }

            highlightedNode = node;
            highlightedNode.current = true;
            highlightedNode.lockedCurrent = highlightLocked;
            regionLabel.text = node.ReadableName;
            UpdateTrackerForRegion(GetActualRegion(node.realRegionShort));
        }

        private void UpdateTrackerForRegion(string region)
        {
            if (Scug is "Watcher" && region.EndsWith("*")) region = region.Substring(0, 4);

            checkIconContainer.ClearIcons();
            foreach (LocationInfo info in locationInfos.Where(x => x.region == region))
            {
                checkIconContainer.AddIcon(info);
            }
        }

        private class Node : ButtonTemplate
        {
            private static readonly Vector2 SIZE = new(30f, 20f);

            // Elements
            private MenuLabel label;
            private RoundedRect inner;
            private RoundedRect outer;

            // Vars
            public Color colorAccessible = COLOR_ACCESSIBLE;
            public Color colorInaccessible = COLOR_INACCESSIBLE;
            public string realRegionShort;
            public float completion;
            public bool current;
            public bool lockedCurrent;

            public Node(RWMenu menu, MenuObject owner, Vector2 pos, string text, float completion = 0f)
                : this(menu, owner, pos, text, text, completion)
            {
            }

            public Node(RWMenu menu, MenuObject owner, Vector2 pos, string id, string text, float completion = 0f)
                : base(menu, owner, pos, SIZE)
            {
                realRegionShort = id;
                inner = new RoundedRect(menu, owner, pos, SIZE, true)
                {
                    fillAlpha = 1f
                };
                subObjects.Add(inner);

                label = new MenuLabel(menu, owner, text, pos + (SIZE / 2) + new Vector2(0.01f, 0.01f), default, false);
                label.label.alignment = FLabelAlignment.Center;
                subObjects.Add(label);

                outer = new RoundedRect(menu, owner, pos - new Vector2(4f, 4f), size + new Vector2(8f, 8f), false);
                subObjects.Add(outer);

                this.completion = completion;

                label.label.color = COLOR_INACCESSIBLE;
                Vector3 c = Custom.RGB2HSL(COLOR_INACCESSIBLE);
                inner.borderColor = new HSLColor(c.x, c.y, c.z);
            }

            public Vector2 Bottom => pos + new Vector2(size.x / 2, 1f) + ((GateMapDisplay)owner).pos;
            public Vector2 Top => pos + new Vector2(size.x / 2, size.y + 1f) + ((GateMapDisplay)owner).pos;
            public Vector2 Left => pos + new Vector2(1f, size.y / 2) + ((GateMapDisplay)owner).pos;
            public Vector2 Right => pos + new Vector2(size.x, size.y / 2) + ((GateMapDisplay)owner).pos;
            public Vector2 BottomLeft => pos + new Vector2(4f, 4f) + ((GateMapDisplay)owner).pos;
            public Vector2 BottomRight => pos + new Vector2(size.x - 4f, 4f) + ((GateMapDisplay)owner).pos;
            public Vector2 TopRight => pos + new Vector2(size.x - 4f, size.y - 4f) + ((GateMapDisplay)owner).pos;
            public Vector2 TopLeft => pos + new Vector2(4f, size.y - 4f) + ((GateMapDisplay)owner).pos;

            public Vector2 FetchDirection(int dir) => dir switch
            {
                0 => Right,
                1 => TopRight,
                2 => Top,
                3 => TopLeft,
                4 => Left,
                5 => BottomLeft,
                6 => Bottom,
                7 => BottomRight,
                _ => throw new ArgumentOutOfRangeException()
            };

            public bool Accessible
            {
                set { label.label.color = value ? colorAccessible : colorInaccessible; }
            }

            public string ReadableName
            {
                get
                {
                    string text = label.label.text;
                    if (Scug is "Watcher") text = $"W{text}";
                    if (Plugin.RegionNamesMap.TryGetValue(text, out string s)) return s;
                    return label.label.text switch
                    {
                        "FQ" => "Food Quest",
                        "P" => "Passages",
                        _ => "Unknown region",
                    };
                }
            }

            public Color BackgroundColor
            {
                set
                {
                    inner.sprites[inner.MainFillSprite].color = value;
                    for (int i = 0; i < 4; i++)
                    {
                        inner.sprites[inner.FillSideSprite(i)].color = value;
                        inner.sprites[inner.FillCornerSprite(i)].color = value;
                    }
                }
            }

            public override void Update()
            {
                base.Update();
                outer.addSize = new Vector2(5f, 3f)
                                * (buttonBehav.sizeBump + 0.5f * Mathf.Sin(buttonBehav.extraSizeBump * Mathf.PI))
                                * (buttonBehav.clicked ? 0.5f : 1f);
            }

            public override void GrafUpdate(float timeStacker)
            {
                base.GrafUpdate(timeStacker);
                for (int i = 0; i < 8; i++)
                {
                    if (completion > i / 7f || completion >= 1f)
                    {
                        inner.sprites[i % 2 == 0 ? inner.CornerSprite(i / 2) : inner.SideSprite(i / 2)].color =
                            Color.green;
                    }
                }

                foreach (FSprite sprite in outer.sprites)
                {
                    sprite.isVisible = current;
                    sprite.color = lockedCurrent
                        ? COLOR_ACCESSIBLE
                        : RWMenu.MenuColor(RWMenu.MenuColors.MediumGrey).rgb;
                }
            }

            public override void Clicked()
            {
                base.Clicked();
                Singal(this, "NODE_TOGGLE_HIGHLIGHT");
            }
        }

        public class Connector : FContainer
        {
            public Color colorAccessible = COLOR_ACCESSIBLE;
            public Color colorInaccessible = COLOR_INACCESSIBLE;

            /// <summary>
            /// Create a Connector from a list of vector vertices.
            /// </summary>
            public Connector(params Vector2[] vertices)
            {
                for (int i = 1; i < vertices.Length; i++)
                {
                    AddChild(new Segment(vertices[i - 1], vertices[i]));
                }
            }

            /// <summary>
            /// Create an connector from a start point and a list of vector offsets, optionally with gaps.
            /// </summary>
            /// <param name="start">The point to start at.</param>
            /// <param name="offsets">The list of vectors used to define the remaining points, each acting as an offset from the last point.
            /// If <see cref="Vector2.zero"/> is given, the next step is not actually drawn, resulting in a gap.</param>
            /// <returns>The constructed <see cref="Connector"/>.</returns>
            public static Connector Broken(Vector2 start, params Vector2[] offsets)
            {
                Vector2 point = start;
                bool discardNext = false;
                List<Segment> segments = [];
                foreach (Vector2 offset in offsets)
                {
                    if (offset == Vector2.zero)
                    {
                        discardNext = true;
                        continue;
                    }

                    Vector2 nextPoint = point + offset;
                    if (!discardNext) segments.Add(new Segment(point, nextPoint));
                    point = nextPoint;
                    discardNext = false;
                }

                return new Connector(segments);
            }

            /// <summary>
            /// Create an orthogonal angled connector from a start point and a list of steps, optionally with gaps.
            /// </summary>
            /// <param name="verticalFirst">Whether the first step is vertical instead of horizontal.</param>
            /// <param name="start">The start point.</param>
            /// <param name="offsets">The list of steps to take.  The orientation of each step is orthogonal to the last step.
            /// If <see cref="float.NaN"/> is given, the next step is not drawn, resulting in a gap (and the orientation does not change).
            /// If 0 (zero) is given, the orientation changes without drawing a new segment.</param>
            public Connector(bool verticalFirst, Vector2 start, params float[] offsets)
            {
                Vector2 point = start;
                bool verticalNext = verticalFirst;
                bool discardNext = false;
                foreach (float offset in offsets)
                {
                    if (float.IsNaN(offset))
                    {
                        discardNext = true;
                        continue;
                    }

                    if (offset == 0)
                    {
                        verticalNext = !verticalNext;
                        continue;
                    }

                    Vector2 nextPoint = point + (verticalNext ? new Vector2(0f, offset) : new Vector2(offset, 0f));
                    if (!discardNext) AddChild(new Segment(point, nextPoint));
                    point = nextPoint;
                    verticalNext = !verticalNext;
                    discardNext = false;
                }
            }

            public Connector(List<Segment> segments)
            {
                foreach (Segment segment in segments) AddChild(segment);
            }

            public static Connector Wrapping(Vector2 startA, Vector2 offsetA, Vector2 startB, Vector2 offsetB,
                float dashLength = 7f, float dashSpace = 5f)
            {
                List<Segment> segments = [];
                for (int i = 0; i < 3; i++)
                {
                    segments.Add(new Segment(
                        startA + offsetA.normalized * (dashLength + dashSpace) * i,
                        startA + offsetA.normalized * ((dashLength + dashSpace) * i + dashLength)
                    ));
                    segments.Add(new Segment(
                        startB + offsetB.normalized * (dashLength + dashSpace) * i,
                        startB + offsetB.normalized * ((dashLength + dashSpace) * i + dashLength)
                    ));
                }

                return new Connector(segments);
            }

            /// <summary>
            /// Create a one-way Connector from a list of vector vertices. The first given vertex will be considered the "start" of the connection.
            /// </summary>
            public static Connector OneWay(params Vector2[] vertices)
            {
                Connector c = new Connector(vertices);
                Vector2 dotPos = Vector2.MoveTowards(vertices[0], vertices[1], 4);
                c.AddChild(new Dot(dotPos));
                return c;
            }

            /// <summary>
            /// Set whether this connector should use the accessible or inaccessible color.
            /// </summary>
            public void SetAccessible(bool val)
            {
                Color = val ? colorAccessible : colorInaccessible;
            }

            public Color Color
            {
                get { return _childNodes.OfType<Segment>().FirstOrDefault()?.color ?? colorInaccessible; }
                private set
                {
                    foreach (Segment segment in _childNodes.OfType<Segment>()) segment.color = value;
                    foreach (Dot dot in _childNodes.OfType<Dot>()) dot.color = value;
                }
            }

            public sealed class Segment : FSprite
            {
                public Segment(Vector2 start, Vector2 end) : base("pixel")
                {
                    Vector2 midpoint = (start + end) / 2;
                    SetPosition(midpoint + Vector2.one * 0.01f);
                    var displacement = end - start;
                    color = COLOR_INACCESSIBLE;
                    if (displacement.x == 0)
                    {
                        width = 2f;
                        height = displacement.y;
                    }
                    else if (displacement.y == 0)
                    {
                        width = displacement.x;
                        height = 2f;
                    }
                    else
                    {
                        rotation = Custom.AimFromOneVectorToAnother(start, end);
                        width = 2f;
                        height = displacement.magnitude;
                    }
                }
            }

            private sealed class Dot : FSprite
            {
                public Dot(Vector2 pos) : base("Circle20")
                {
                    SetPosition(pos);
                    color = COLOR_INACCESSIBLE;
                    width = 7f;
                    height = 7f;
                }
            }
        }

        private class CheckIconContainer : RoundedRect
        {
            private readonly Vector2 startPos;
            private readonly Vector2 spriteSpacing = new Vector2(35f, 35f);

            // Elements
            private MenuLabel hintLabel;
            private List<LocationInfo> checkInfos = [];
            private List<BorderlessSymbolButton> checkIcons = [];

            public CheckIconContainer(RWMenu menu, MenuObject owner, Vector2 pos, Vector2 size)
                : base(menu, owner, pos, size, true)
            {
                fillAlpha = 1f;
                startPos = new Vector2(15f, size.y - 39f);

                hintLabel = new MenuLabel(menu, this, "", new Vector2(size.x / 2f + 0.01f, 10.01f), default, false)
                {
                    label = { alignment = FLabelAlignment.Center, anchorY = 0f }
                };
                subObjects.Add(hintLabel);
            }

            public void AddIcon(LocationInfo info)
            {
                FSprite sprite = info.ToFSprite();

                // Icon wrap positioning
                Vector2 iconPos;
                if (checkIcons.Count == 0) iconPos = startPos;
                else
                {
                    Vector2 lastIconPos = checkIcons.Last().pos;
                    iconPos = lastIconPos.x > size.x - spriteSpacing.x * 2
                        ? new Vector2(startPos.x, lastIconPos.y - spriteSpacing.y)
                        : new Vector2(lastIconPos.x + spriteSpacing.x, lastIconPos.y);
                }

                // Use darker version of base color when not collected
                Color color = info.Collected ? sprite.color : Color.Lerp(sprite.color, Color.black, 0.8f);
                BorderlessSymbolButton icon = new(menu, this, sprite, "", iconPos)
                {
                    baseColor = color,
                    greyColor = color,
                };
                checkIcons.Add(icon);
                subObjects.Add(icon);
                checkInfos.Add(info);
            }

            public void ClearIcons()
            {
                foreach (BorderlessSymbolButton icon in checkIcons)
                {
                    icon.RemoveSprites();
                    RemoveSubObject(icon);
                }

                checkIcons.Clear();
                checkInfos.Clear();
            }

            public override void Update()
            {
                base.Update();
                string newText = "";
                for (int i = 0; i < checkIcons.Count; i++)
                {
                    if (checkIcons[i].MouseOver)
                    {
                        newText = checkInfos[i].displayName;
                        break;
                    }
                }

                hintLabel.label.text = newText;
                MenuLabel.WordWrapLabel(hintLabel.label, size.x);
            }
        }
    }
}