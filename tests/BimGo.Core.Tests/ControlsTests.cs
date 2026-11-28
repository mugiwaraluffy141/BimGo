using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BimGo.Scene;
using Microsoft.VisualStudio.TestTools.UnitTesting;

// The class belongs to the Tests namespace
namespace BimGo.Tests
{
    /// <summary>
    /// Input round B2: the action catalogue, default clashes, the modifier rule, rebinding with swap, storage, keymap
    /// files and the generated controls tables (docs/controls.md).
    /// </summary>
    [TestClass]
    public sealed class ControlsTests
    {
        #region Fake key state

        /// <summary>Keys held and pressed this frame, for the evaluation tests.</summary>
        private sealed class FakeKeys : IKeyState
        {
            private readonly HashSet<ushort> _down = new(), _pressed = new(), _repeated = new();
            public FakeKeys Hold(params ushort[] codes)
            {
                foreach (ushort code in codes) { _down.Add(code); }
                return this;
            }

            public FakeKeys Press(ushort code)
            {
                _down.Add(code);
                _pressed.Add(code);
                return this;
            }

            public FakeKeys Repeat(ushort code)
            {
                _down.Add(code);
                _repeated.Add(code);
                return this;
            }

            public bool IsKeyDown(ushort code) => _down.Contains(code);
            public bool IsKeyPressed(ushort code) => _pressed.Contains(code);
            public bool IsKeyRepeated(ushort code) => _repeated.Contains(code);
            public float KeyAnalog(ushort code) => _down.Contains(code) ? 1f : 0f;
        }

        #endregion

        #region Catalogue

        [TestMethod]
        public void Catalogue_DefinesEveryActionOnce()
        {
            var seen = new HashSet<InputAction>();
            foreach (ActionDef def in InputCatalog.All)
            {
                Assert.IsTrue(seen.Add(def.Action), $"{def.Action} is defined twice");
                Assert.AreSame(def, InputCatalog.Get(def.Action));
                Assert.IsFalse(string.IsNullOrWhiteSpace(def.Label), $"{def.Action} has no label");
                Assert.IsTrue(def.Defaults.Count <= KeyMap.MAX_SLOTS, $"{def.Action} has too many defaults");
                Assert.AreEqual(def.Action, InputCatalog.FromId(def.Id));
            }
            foreach (InputAction action in Enum.GetValues<InputAction>())
            {
                if (action == InputAction.None) { continue; }
                Assert.IsTrue(seen.Contains(action), $"{action} is in the enum but not in the catalogue");
            }
            Assert.AreEqual(InputAction.None, InputCatalog.FromId("NoSuchAction"));
            Assert.AreEqual(InputAction.SaveAs, InputCatalog.FromId(" saveas "));
        }

        [TestMethod]
        public void Catalogue_EveryActionCanFireSomewhere()
        {
            foreach (ActionDef def in InputCatalog.All)
            {
                Assert.IsTrue(InputCatalog.Situations.Any(s => s.Contains(def.Action)), $"{def.Action} is in no situation");
            }
            foreach (InputContext context in Enum.GetValues<InputContext>())
            {
                Assert.IsTrue(InputCatalog.CONTEXT_ORDER.Contains(context), $"{context} is missing from the display order");
            }
        }

        [TestMethod]
        public void Defaults_AreValidAndRebindable()
        {
            foreach (ActionDef def in InputCatalog.All)
            {
                for (int s = 0; s < def.Defaults.Count; s++)
                {
                    KeyChord chord = def.Defaults[s];
                    Assert.IsFalse(chord.IsEmpty, $"{def.Action} has an empty default");
                    if (!def.IsFixed) { Assert.IsNull(KeyMap.Refusal(def.Action, chord, s), $"{def.Action}: default {chord} would be refused"); }
                }
                if (!def.IsFixed && def.Action is not (InputAction.LookUp or InputAction.LookDown or InputAction.LookLeft or InputAction.LookRight))
                { Assert.IsTrue(def.Defaults.Count > 0, $"{def.Action} has no default key"); }
            }
        }

        [TestMethod]
        public void Defaults_HaveNoClashInAnySituation()
        {
            // Independent of KeyMap: per situation, no chord is used by two live actions
            foreach (InputSituation situation in InputCatalog.Situations)
            {
                var used = new Dictionary<KeyChord, InputAction>();
                foreach (ActionDef def in InputCatalog.All)
                {
                    if (!situation.Contains(def.Action)) { continue; }
                    foreach (KeyChord chord in def.Defaults.Where(c => !c.IsEmpty))
                    {
                        if (used.TryGetValue(chord, out InputAction other) && other != def.Action)
                        {
                            Assert.Fail($"{situation.Name}: {chord} is both {other} and {def.Action}");
                        }
                        used[chord] = def.Action;
                    }
                }
            }

            // And the map agrees
            var map = new KeyMap();
            Assert.AreEqual(0, map.AllClashes().Count);
            Assert.IsTrue(map.AllDefault());
        }

        [TestMethod]
        public void Situations_SeparateContextsThatNeverMeet()
        {
            // The same letter is fine in groups that are never live together
            Assert.IsFalse(InputCatalog.LiveTogether(InputAction.Gun1, InputAction.MarkupColour1));
            Assert.IsFalse(InputCatalog.LiveTogether(InputAction.ScanHide, InputAction.CommentEdit)); // two guns
            Assert.IsTrue(InputCatalog.LiveTogether(InputAction.Back, InputAction.MarkupSave)); // Esc everywhere
        }

        [TestMethod]
        public void SetupCommands_HaveContextualDefaultsHelpAndRebinding()
        {
            var map = new KeyMap();
            InputSituation setup = InputCatalog.Situation(InputCatalog.SIT_CLASH_SETUP);
            var expected = new Dictionary<InputAction, string>
            {
                [InputAction.SetupRename] = "F2", [InputAction.SetupCopy] = "Ctrl+C",
                [InputAction.SetupPaste] = "Ctrl+V", [InputAction.SetupDelete] = "Delete",
                [InputAction.SetupContextMenu] = "Shift+F10"
            };
            foreach ((InputAction action, string chord) in expected)
            {
                Assert.AreEqual(KeyChord.Parse(chord), map.Primary(action));
                Assert.IsTrue(setup.Contains(action));
                Assert.IsTrue(setup.Help.Any(row => row.Actions.Contains(action)));
                Assert.IsFalse(InputCatalog.Situation(InputCatalog.SIT_PAUSE).Contains(action));
                Assert.IsFalse(InputCatalog.Situation(InputCatalog.SIT_CLASHES).Contains(action));
                Assert.IsFalse(InputCatalog.Situation(InputCatalog.SIT_MARKUP).Contains(action));
            }
            Assert.AreEqual(InputAction.SetupRename, setup.Help[0].Actions[0]);
            Assert.IsTrue(map.Assign(InputAction.SetupRename, 0, KeyChord.Parse("F3"), swap: false).Done);
            Assert.IsFalse(map.Pressed(InputAction.SetupRename, new FakeKeys().Press(KeyCodes.F1 + 1)));
            Assert.IsTrue(map.Pressed(InputAction.SetupRename, new FakeKeys().Press(KeyCodes.F1 + 2)));
            Assert.AreEqual("F3", map.Label(InputAction.SetupRename));
            Assert.IsTrue(map.Pressed(InputAction.SetupContextMenu, new FakeKeys().Press(0x5D)));
            Assert.IsTrue(map.Pressed(InputAction.SetupContextMenu, new FakeKeys().Hold(KeyCodes.SHIFT).Press(KeyCodes.F1 + 9)));
        }

        [TestMethod]
        public void SetupDefaultsMigration_PreservesExistingGlobalOverridesAndBlocksDestructiveConflict()
        {
            var settings = new LaunchSettings { ControlsDefaultsVersion = 9,
                KeyBindings = new() { ["Screenshot"] = new() { "Delete" }, ["Help"] = new() { "F2" } } };
            settings.Sanitise();
            var map = new KeyMap();
            Assert.AreEqual(2, map.ApplyOverrides(settings.KeyBindings));
            Assert.AreEqual(KeyChord.Parse("Delete"), map.Primary(InputAction.Screenshot));
            Assert.AreEqual(KeyChord.Parse("F2"), map.Primary(InputAction.Help));
            Assert.AreEqual(13, InputCatalog.ChangesSince(settings.ControlsDefaultsVersion).Count);
            Assert.AreEqual(5, InputCatalog.ChangesSince(9).Count(c => c.Added && c.Version == 10));
            Assert.IsTrue(map.FindClashes(InputAction.SetupDelete, KeyChord.Parse("Delete")).Any(c => c.Action == InputAction.Screenshot));
            var delete = new FakeKeys().Press(KeyCodes.DELETE);
            Assert.AreEqual(InputAction.Screenshot, InputCatalog.SetupCommandConflict(map, InputAction.SetupDelete, delete));
            Assert.IsTrue(map.Pressed(InputAction.Screenshot, delete), "suppression must leave the existing action available");
            Assert.AreEqual(InputAction.Help, InputCatalog.SetupCommandConflict(map, InputAction.SetupRename, new FakeKeys().Press(KeyCodes.F1 + 1)));
            Assert.IsTrue(map.HasClash(InputAction.SetupDelete), "CONTROLS exposes the conflict for resolution");
            map.Clear(InputAction.Screenshot, 0);
            Assert.AreEqual(InputAction.None, InputCatalog.SetupCommandConflict(map, InputAction.SetupDelete, delete));
        }

        [TestMethod]
        public void SetupConflicts_UseOnlyPressedSlotAndActiveSituation()
        {
            var map = new KeyMap();
            map.ApplyOverrides(new Dictionary<string, List<string>>
            {
                ["SetupDelete"] = new() { "Delete", "Ctrl+C" },
                ["Screenshot"] = new() { "Delete" },
                ["SetupRename"] = new() { "R" }
            });
            Assert.AreEqual(InputAction.None, InputCatalog.SetupCommandConflict(map, InputAction.SetupDelete, new FakeKeys()));
            Assert.AreEqual(InputAction.SetupCopy, InputCatalog.SetupCommandConflict(map, InputAction.SetupDelete,
                new FakeKeys().Hold(KeyCodes.CTRL).Press(KeyCodes.Letter('C'))));
            Assert.AreEqual(InputAction.None, InputCatalog.SetupCommandConflict(map, InputAction.SetupRename,
                new FakeKeys().Press(KeyCodes.Letter('R'))), "Scan/Revit actions are not live in the setup panel");
        }

        [TestMethod]
        public void ClashReviewCommands_DefaultsHelpAndContextAreRegistered()
        {
            var map = new KeyMap();
            InputSituation review = InputCatalog.Situation(InputCatalog.SIT_CLASHES);
            foreach ((InputAction action, string key) in new[]
            {
                (InputAction.ClashCopyInfo, "Ctrl+C"), (InputAction.ClashGroupRename, "F2"),
                (InputAction.ClashRowContextMenu, "Shift+F10")
            })
            {
                Assert.AreEqual(KeyChord.Parse(key), map.Primary(action));
                Assert.IsTrue(review.Help.Any(h => h.Actions.Contains(action)));
                Assert.IsTrue(review.Contains(action));
                Assert.IsFalse(InputCatalog.Situation(InputCatalog.SIT_CLASH_SETUP).Contains(action));
                Assert.IsFalse(InputCatalog.Situation(InputCatalog.SIT_MARKUP).Contains(action));
                Assert.IsFalse(InputCatalog.Situation(InputCatalog.SIT_PAUSE).Contains(action));
            }
            Assert.AreEqual(3, InputCatalog.ChangesSince(10).Count(c => c.Added && c.Version == 11));
            Assert.IsTrue(map.Pressed(InputAction.ClashRowContextMenu, new FakeKeys().Press(0x5D)));
            Assert.IsTrue(map.Assign(InputAction.ClashCopyInfo, 0, KeyChord.Parse("Ctrl+F3"), false).Done);
            Assert.AreEqual("Ctrl+F3", map.Label(InputAction.ClashCopyInfo));
            Assert.IsFalse(map.Pressed(InputAction.ClashCopyInfo, new FakeKeys().Hold(KeyCodes.CTRL).Press(KeyCodes.Letter('C'))));
        }

        [TestMethod]
        public void ClashReviewMigration_PreservesGlobalOverridesAndDetectsConflictingPressedSlot()
        {
            var map = new KeyMap();
            map.ApplyOverrides(new Dictionary<string, List<string>>
            {
                ["Screenshot"] = new() { "Ctrl+C" }, ["Help"] = new() { "F2" },
                ["ClashCopyInfo"] = new() { "Ctrl+C", "Ctrl+F3" }
            });
            var copy = new FakeKeys().Hold(KeyCodes.CTRL).Press(KeyCodes.Letter('C'));
            Assert.AreEqual(InputAction.Screenshot, InputCatalog.PressedCommandConflict(map, InputAction.ClashCopyInfo, copy, InputCatalog.SIT_CLASHES));
            Assert.IsTrue(map.Pressed(InputAction.Screenshot, copy));
            Assert.AreEqual(KeyChord.Parse("Ctrl+C"), map.Primary(InputAction.Screenshot));
            Assert.IsTrue(map.HasClash(InputAction.ClashCopyInfo));
            Assert.AreEqual(InputAction.Help, InputCatalog.PressedCommandConflict(map, InputAction.ClashGroupRename,
                new FakeKeys().Press(KeyCodes.F1 + 1), InputCatalog.SIT_CLASHES));
            Assert.AreEqual(InputAction.None, InputCatalog.PressedCommandConflict(map, InputAction.ClashCopyInfo,
                new FakeKeys().Hold(KeyCodes.CTRL).Press(KeyCodes.F1 + 2), InputCatalog.SIT_CLASHES));
            Assert.AreEqual(InputAction.None, InputCatalog.PressedCommandConflict(map, InputAction.ClashCopyInfo, copy, InputCatalog.SIT_PAUSE));
        }

        [TestMethod]
        public void IssuesCommands_DefaultsContextHelpAndRebindingAreRegistered()
        {
            var map = new KeyMap();
            InputSituation issues = InputCatalog.Situation(InputCatalog.SIT_ISSUES);
            foreach ((InputAction action, string key) in new[]
            {
                (InputAction.IssuesCopy, "Ctrl+C"), (InputAction.IssuesDelete, "Delete"), (InputAction.IssuesContextMenu, "Shift+F10")
            })
            {
                Assert.AreEqual(InputContext.Issues, InputCatalog.Get(action).Context);
                Assert.AreEqual(KeyChord.Parse(key), map.Primary(action));
                Assert.IsTrue(issues.Contains(action));
                Assert.IsTrue(issues.Help.Any(h => h.Actions.Contains(action)));
                foreach (string inactive in new[] { InputCatalog.SIT_PAUSE, InputCatalog.SIT_CLASHES, InputCatalog.SIT_CLASH_SETUP, InputCatalog.SIT_MARKUP })
                { Assert.IsFalse(InputCatalog.Situation(inactive).Contains(action)); }
            }
            Assert.AreEqual(InputAction.IssuesCopy, issues.Help[0].Actions[0]);
            Assert.IsTrue(map.Pressed(InputAction.IssuesContextMenu, new FakeKeys().Press(0x5D)));
            Assert.IsTrue(map.Assign(InputAction.IssuesCopy, 0, KeyChord.Parse("Ctrl+F3"), false).Done);
            Assert.AreEqual("Ctrl+F3", map.Label(InputAction.IssuesCopy));
            Assert.IsFalse(map.Pressed(InputAction.IssuesCopy, new FakeKeys().Hold(KeyCodes.CTRL).Press(KeyCodes.Letter('C'))));
            Assert.AreEqual(5, InputCatalog.ChangesSince(11).Count);
            Assert.IsTrue(InputCatalog.ChangesSince(11).Where(c => c.Version == 12).All(c => c.Added));
            Assert.AreEqual(2, InputCatalog.ChangesSince(12).Count);
            Assert.IsTrue(InputCatalog.ChangesSince(12).All(c => c.Added && c.Version == 13));
            Assert.IsFalse(issues.Contains(InputAction.SetupRename), "Issue content editing is not F2 Rename");
        }

        [TestMethod]
        public void IssuesMigration_PreservesGlobalsAndSuppressesOnlyActivePressedConflicts()
        {
            var map = new KeyMap();
            map.ApplyOverrides(new Dictionary<string, List<string>>
            {
                ["Screenshot"] = new() { "Delete" }, ["Save"] = new() { "Ctrl+C" },
                ["IssuesDelete"] = new() { "Delete", "Ctrl+F3" }
            });
            var delete = new FakeKeys().Press(KeyCodes.DELETE);
            Assert.AreEqual(InputAction.Screenshot, InputCatalog.PressedCommandConflict(map, InputAction.IssuesDelete, delete, InputCatalog.SIT_ISSUES));
            Assert.IsTrue(map.Pressed(InputAction.Screenshot, delete));
            Assert.AreEqual(KeyChord.Parse("Delete"), map.Primary(InputAction.Screenshot));
            Assert.IsTrue(map.HasClash(InputAction.IssuesDelete));
            Assert.AreEqual(InputAction.Save, InputCatalog.PressedCommandConflict(map, InputAction.IssuesCopy,
                new FakeKeys().Hold(KeyCodes.CTRL).Press(KeyCodes.Letter('C')), InputCatalog.SIT_ISSUES));
            Assert.AreEqual(InputAction.None, InputCatalog.PressedCommandConflict(map, InputAction.IssuesDelete,
                new FakeKeys().Hold(KeyCodes.CTRL).Press(KeyCodes.F1 + 2), InputCatalog.SIT_ISSUES));
            Assert.AreEqual(InputAction.None, InputCatalog.PressedCommandConflict(map, InputAction.IssuesDelete, delete, InputCatalog.SIT_PAUSE));
        }

        [TestMethod]
        public void InspectCopyCommands_AreLimitedToScanAndMeasureSituations()
        {
            var map = new KeyMap();
            map.ApplyOverrides(new Dictionary<string, List<string>> { ["Save"] = new() { "Ctrl+C" } });
            foreach ((InputAction action, string situationName) in new[]
            {
                (InputAction.ScanCopyInfo, InputCatalog.SIT_SCAN),
                (InputAction.MeasureCopyInfo, InputCatalog.SIT_MEASURE)
            })
            {
                InputSituation situation = InputCatalog.Situation(situationName);
                Assert.AreEqual(KeyChord.Parse("Ctrl+C"), map.Primary(action));
                Assert.IsTrue(situation.Contains(action));
                Assert.IsTrue(situation.Help.Any(h => h.Actions.Contains(action)));
                Assert.IsFalse(InputCatalog.Situation(InputCatalog.SIT_WALKING).Contains(action));
                Assert.AreEqual(InputAction.Save, InputCatalog.PressedCommandConflict(map, action,
                    new FakeKeys().Hold(KeyCodes.CTRL).Press(KeyCodes.Letter('C')), situationName));
            }
            Assert.AreEqual(2, InputCatalog.ChangesSince(12).Count);
            Assert.IsTrue(InputCatalog.ChangesSince(12).All(c => c.Added && c.Version == 13));
        }

        #endregion

        #region Chords

        [TestMethod]
        public void Chords_ParseAndFormat()
        {
            Assert.AreEqual("Ctrl+Shift+S", KeyChord.Parse("shift+ctrl+s").ToString());
            Assert.AreEqual("Shift", KeyChord.Parse("Shift").ToString());
            Assert.AreEqual("Ctrl", KeyChord.Parse("Ctrl+Ctrl").ToString());
            Assert.AreEqual("Ctrl+-", KeyChord.Parse("Ctrl+-").ToString());
            Assert.AreEqual("Mouse4", KeyChord.Parse("XButton1").ToString());
            Assert.AreEqual("PageUp", KeyChord.Parse("PgUp").ToString());
            Assert.AreEqual("Alt+F4", KeyChord.Parse("alt+f4").ToString());
            Assert.AreEqual("Shift+[", KeyChord.Parse("Shift+[").ToString());
            Assert.AreEqual(new KeyChord(0xE5), KeyChord.Parse("Key0xE5"));

            Assert.IsTrue(KeyChord.TryParse("", out KeyChord empty));
            Assert.IsTrue(empty.IsEmpty);
            Assert.IsFalse(KeyChord.TryParse("Ctrl+Nope", out _));
            Assert.IsFalse(KeyChord.TryParse("S+Ctrl", out _)); // modifiers come first
            Assert.IsFalse(KeyChord.TryParse("Key0x200", out _)); // removed controller codes are not valid key codes
            Assert.ThrowsExactly<FormatException>(() => KeyChord.Parse("Hyper+Q"));

            // Every keyboard and mouse code round-trips.
            for (ushort code = 1; code < 0x102; code++)
            {
                string text = new KeyChord(code, KeyModifiers.Ctrl).ToString();
                Assert.IsTrue(KeyChord.TryParse(text, out KeyChord back), text);
                Assert.AreEqual(new KeyChord(code, KeyModifiers.Ctrl), back, text);
            }
        }

        [TestMethod]
        public void Chords_DisplayNames()
        {
            Assert.AreEqual("Shift+[", KeyChord.Parse("Shift+[").ToDisplayString());
            Assert.AreEqual("PgUp", KeyChord.Parse("PageUp").ToDisplayString());
            Assert.AreEqual("↑", KeyChord.Parse("Up").ToDisplayString());
            Assert.AreEqual("Wheel up", KeyChord.Parse("WheelUp").ToDisplayString());
            Assert.AreEqual("Ctrl+Mouse 5", KeyChord.Parse("Ctrl+Mouse5").ToDisplayString());
            Assert.AreEqual("Ü", KeyChord.Parse("[").ToDisplayString(code => code == KeyCodes.OEM_4 ? "Ü" : null));
        }

        #endregion

        #region Evaluation

        [TestMethod]
        public void Evaluation_ModifierRule()
        {
            var map = new KeyMap();
            ushort h = KeyCodes.Letter('H'), one = KeyCodes.Digit(1), z = KeyCodes.Letter('Z');

            // H goes home; Shift+H sets home instead
            Assert.IsTrue(map.Pressed(InputAction.GoHome, new FakeKeys().Press(h)));
            Assert.IsFalse(map.Pressed(InputAction.SetHome, new FakeKeys().Press(h)));
            FakeKeys shiftH = new FakeKeys().Hold(KeyCodes.SHIFT).Press(h);
            Assert.IsTrue(map.Pressed(InputAction.SetHome, shiftH));
            Assert.IsFalse(map.Pressed(InputAction.GoHome, shiftH));

            // Shift+1 is a bookmark, not gun 1; Ctrl+1 is still gun 1 (extra modifiers don't stop a binding)
            FakeKeys shift1 = new FakeKeys().Hold(KeyCodes.SHIFT).Press(one);
            Assert.IsTrue(map.Pressed(InputAction.Bookmark1, shift1));
            Assert.IsFalse(map.Pressed(InputAction.Gun1, shift1));
            Assert.IsTrue(map.Pressed(InputAction.Gun1, new FakeKeys().Hold(KeyCodes.CTRL).Press(one)));

            // Running jump
            Assert.IsTrue(map.Pressed(InputAction.Jump, new FakeKeys().Hold(KeyCodes.SHIFT).Press(KeyCodes.SPACE)));
            Assert.IsTrue(map.Down(InputAction.Run, new FakeKeys().Hold(KeyCodes.SHIFT)));

            // Sun time: [ steps 5 min, Shift+[ 1 min, both on auto-repeat
            FakeKeys repeat = new FakeKeys().Repeat(KeyCodes.OEM_4);
            Assert.IsFalse(map.Pressed(InputAction.SunEarlier, repeat));
            Assert.IsTrue(map.PressedOrRepeated(InputAction.SunEarlier, repeat));
            FakeKeys shiftRepeat = new FakeKeys().Hold(KeyCodes.SHIFT).Repeat(KeyCodes.OEM_4);
            Assert.IsTrue(map.PressedOrRepeated(InputAction.SunEarlierFine, shiftRepeat));
            Assert.IsFalse(map.PressedOrRepeated(InputAction.SunEarlier, shiftRepeat));

            // Held movement ignores modifiers; mouse buttons are keys like any other
            Assert.IsTrue(map.Down(InputAction.MoveForward, new FakeKeys().Hold(KeyCodes.CTRL, KeyCodes.Letter('W'))));
            Assert.IsFalse(map.Pressed(InputAction.GunPrimary, new FakeKeys().Hold(KeyCodes.LEFT_MOUSE)));
        }

        #endregion

        #region Rebinding

        [TestMethod]
        public void Assign_RefusesReservedAndFixed()
        {
            var map = new KeyMap();
            Assert.IsFalse(map.Assign(InputAction.Help, 0, KeyChord.Parse("Esc"), swap: true).Done);
            Assert.IsFalse(map.Assign(InputAction.Help, 0, KeyChord.Parse("Alt+F4"), swap: true).Done);
            Assert.IsFalse(map.Assign(InputAction.Back, 0, KeyChord.Parse("F2"), swap: true).Done);
            Assert.IsFalse(map.Assign(InputAction.Run, 0, KeyChord.Parse("WheelUp"), swap: true).Done); // held
            Assert.IsTrue(map.AllDefault());
        }

        [TestMethod]
        public void Assign_ClashNeedsSwap()
        {
            var map = new KeyMap();
            KeyChord v = KeyChord.Parse("V");

            // Help → V clashes with Fly: refused without swap
            List<BindingClash> clashes = map.FindClashes(InputAction.Help, v);
            Assert.AreEqual(1, clashes.Count);
            Assert.AreEqual(InputAction.Fly, clashes[0].Action);
            BindResult refused = map.Assign(InputAction.Help, 0, v, swap: false);
            Assert.IsFalse(refused.Done);
            StringAssert.Contains(refused.Message, "Fly");
            Assert.AreEqual(KeyChord.Parse("F1"), map.Get(InputAction.Help, 0));

            // With swap Fly takes F1
            int version = map.Version;
            Assert.IsTrue(map.Assign(InputAction.Help, 0, v, swap: true).Done);
            Assert.AreEqual(v, map.Get(InputAction.Help, 0));
            Assert.AreEqual(KeyChord.Parse("F1"), map.Get(InputAction.Fly, 0));
            Assert.AreNotEqual(version, map.Version);
            Assert.AreEqual(0, map.AllClashes().Count);
            Assert.IsTrue(map.Pressed(InputAction.Help, new FakeKeys().Press(KeyCodes.Letter('V'))));

        }

        [TestMethod]
        public void Assign_SwapLeavesUnboundWhenTheOldKeyWouldClash()
        {
            var map = new KeyMap();

            // Comment gun E → F (Gizmo's drop isn't live with the Comment gun: no clash at all)
            Assert.AreEqual(0, map.FindClashes(InputAction.CommentEdit, KeyChord.Parse("F")).Count);

            // Fly (V) → B clashes with Bookmark this view; B would get V back: free for it
            Assert.IsTrue(map.Assign(InputAction.Fly, 0, KeyChord.Parse("B"), swap: true).Done);
            Assert.AreEqual(KeyChord.Parse("V"), map.Get(InputAction.AddBookmark, 0));

            // Empty slot taking a used key: the other action is left unbound
            Assert.IsTrue(map.Assign(InputAction.MoveForward, 2, KeyChord.Parse("K"), swap: true).Done);
            Assert.IsTrue(map.IsUnbound(InputAction.Lights));
            Assert.AreEqual(0, map.AllClashes().Count);

            // The same chord in another slot of the action moves
            Assert.IsTrue(map.Assign(InputAction.MoveForward, 1, KeyChord.Parse("W"), swap: false).Done);
            Assert.IsTrue(map.Get(InputAction.MoveForward, 0).IsEmpty);
            Assert.AreEqual(KeyChord.Parse("W"), map.Primary(InputAction.MoveForward));
        }

        [TestMethod]
        public void ResetAndClear()
        {
            var map = new KeyMap();
            Assert.IsTrue(map.Clear(InputAction.Jump, 0));
            Assert.IsTrue(map.IsUnbound(InputAction.Jump));
            Assert.AreEqual("unbound", map.Label(InputAction.Jump));
            Assert.IsFalse(map.Clear(InputAction.Back, 0));
            map.Reset(InputAction.Jump);
            Assert.AreEqual("Space", map.Label(InputAction.Jump));
            Assert.IsTrue(map.Assign(InputAction.Jump, 0, KeyChord.Parse("Mouse4"), swap: false).Done);
            map.ResetAll();
            Assert.IsTrue(map.AllDefault());
        }

        #endregion

        #region Storage and files

        [TestMethod]
        public void Overrides_StoreOnlyChanges()
        {
            var map = new KeyMap();
            Assert.AreEqual(0, map.ToOverrides().Count);

            Assert.IsTrue(map.Assign(InputAction.Help, 0, KeyChord.Parse("F3"), swap: false).Done);
            map.Clear(InputAction.MoveForward, 1);
            map.Clear(InputAction.Fly, 0);
            Dictionary<string, List<string>> overrides = map.ToOverrides();
            Assert.AreEqual(3, overrides.Count);
            CollectionAssert.AreEqual(new[] { "F3" }, overrides["Help"]);
            CollectionAssert.AreEqual(new[] { "W" }, overrides["MoveForward"]);
            CollectionAssert.AreEqual(new[] { "" }, overrides["Fly"]);

            // Through settings.json and back
            var settings = new LaunchSettings { KeyBindings = overrides };
            LaunchSettings copy = settings.Clone();
            var restored = new KeyMap();
            var problems = new List<string>();
            Assert.AreEqual(3, restored.ApplyOverrides(copy.KeyBindings, problems));
            Assert.AreEqual(0, problems.Count);
            Assert.AreEqual(KeyChord.Parse("F3"), restored.Primary(InputAction.Help));
            Assert.IsTrue(restored.Get(InputAction.MoveForward, 1).IsEmpty);
            Assert.IsTrue(restored.IsUnbound(InputAction.Fly));
            Assert.IsTrue(restored.IsDefault(InputAction.Jump));
        }

        [TestMethod]
        public void Overrides_SkipWhatCantBeRead()
        {
            var map = new KeyMap();
            var problems = new List<string>();
            var overrides = new Dictionary<string, List<string>>
            {
                ["NoSuchAction"] = new() { "F2" },
                ["Back"] = new() { "F2" },
                ["Help"] = new() { "Ctrl+Nope" },
                ["Jump"] = new() { "Esc", "Mouse4" },
                ["Run"] = new() { "WheelUp" }
            };
            Assert.AreEqual(2, map.ApplyOverrides(overrides, problems));
            Assert.AreEqual(5, problems.Count);
            Assert.AreEqual(KeyChord.Parse("F1"), map.Primary(InputAction.Help));
            Assert.AreEqual(KeyChord.Parse("Mouse4"), map.Primary(InputAction.Jump));
            Assert.IsTrue(map.IsUnbound(InputAction.Run));
            Assert.AreEqual(KeyChord.Parse("Esc"), map.Primary(InputAction.Back));
        }

        [TestMethod]
        public void Settings_CleanKeyBindings()
        {
            var settings = new LaunchSettings
            {
                KeyBindings = new Dictionary<string, List<string>>
                {
                    [" Help "] = new() { " F2 ", null, "F3", "F4" },
                    ["Help"] = new() { "F9" },
                    [""] = new() { "F5" },
                    ["Fly"] = null
                }
            };
            settings.Sanitise();
            Assert.AreEqual(1, settings.KeyBindings.Count);
            CollectionAssert.AreEqual(new[] { "F2", "", "F3" }, settings.KeyBindings["Help"]);

            settings.KeyBindings = null;
            settings.Sanitise();
            Assert.AreEqual(0, settings.KeyBindings.Count);
        }

        [TestMethod]
        public void KeymapFile_RoundTrips()
        {
            var map = new KeyMap();
            map.Assign(InputAction.Jump, 1, KeyChord.Parse("Mouse4"), swap: false);
            map.Assign(InputAction.SunEarlier, 0, KeyChord.Parse("Ctrl+["), swap: false);
            string json = map.Export("BimGo test");
            StringAssert.Contains(json, KeyMap.FILE_FORMAT);
            StringAssert.Contains(json, "\"Ctrl+[\"");
            Assert.IsFalse(json.Contains("\"pad\"", StringComparison.OrdinalIgnoreCase));

            var other = new KeyMap();
            Assert.IsTrue(other.Assign(InputAction.Help, 0, KeyChord.Parse("F3"), swap: false).Done); // the file names Help: back to F1
            KeymapImport result = other.Import(json);
            Assert.IsTrue(result.Valid);
            Assert.AreEqual(0, result.Problems.Count);
            Assert.AreEqual(0, result.Clashes);
            Assert.AreEqual(KeyChord.Parse("Mouse4"), other.Get(InputAction.Jump, 1));
            Assert.AreEqual(KeyChord.Parse("Ctrl+["), other.Primary(InputAction.SunEarlier));
            Assert.AreEqual(KeyChord.Parse("F1"), other.Primary(InputAction.Help));
            CollectionAssert.AreEquivalent(map.ToOverrides().Keys.ToList(), other.ToOverrides().Keys.ToList());

            var oldFormat = new KeyMap();
            KeymapImport oldImport = oldFormat.Import("{\"format\":\"bimgo-keymap\",\"version\":1,\"bindings\":{\"Fly\":[\"J\"]},\"pad\":{\"Fly\":\"PadY\"}}");
            Assert.IsTrue(oldImport.Valid);
            Assert.AreEqual(KeyChord.Parse("J"), oldFormat.Primary(InputAction.Fly));
            Assert.IsFalse(oldFormat.Export("test").Contains("\"pad\"", StringComparison.OrdinalIgnoreCase));
        }

        [TestMethod]
        public void KeymapFile_RefusesOtherFiles()
        {
            var map = new KeyMap();
            Assert.IsTrue(map.Assign(InputAction.Help, 0, KeyChord.Parse("F3"), swap: false).Done);
            Assert.IsFalse(map.Import("{ \"format\": \"something-else\" }").Valid);
            Assert.IsFalse(map.Import("not json").Valid);
            Assert.IsFalse(map.Import("{ \"format\": \"bimgo-keymap\", \"version\": 99, \"bindings\": {} }").Valid);
            Assert.AreEqual(KeyChord.Parse("F3"), map.Primary(InputAction.Help)); // nothing changed

            // A file with a clash imports, and reports it
            KeymapImport clash = map.Import("{ \"format\": \"bimgo-keymap\", \"version\": 1, \"bindings\": { \"Help\": [\"V\"] } }");
            Assert.IsTrue(clash.Valid);
            Assert.AreEqual(1, clash.Clashes);
            Assert.IsTrue(map.HasClash(InputAction.Fly));
        }

        #endregion

        #region Hotkey review (polish round P-B)

        [TestMethod]
        public void DefaultsChanges_ReferenceCurrentActionsAndVersions()
        {
            foreach (DefaultsChange change in InputCatalog.DefaultsChanges)
            {
                Assert.IsNotNull(InputCatalog.Get(change.Action), $"{change.Action} isn't in the catalogue");
                Assert.IsTrue(change.Version >= 1 && change.Version <= InputCatalog.DEFAULTS_VERSION, $"{change.Action}: version {change.Version}");
                Assert.IsTrue(change.Added || !string.IsNullOrEmpty(change.Was), $"{change.Action}: say what it was");
            }
            Assert.AreEqual(InputCatalog.DefaultsChanges.Length, InputCatalog.ChangesSince(0).Count);
            Assert.AreEqual(0, InputCatalog.ChangesSince(InputCatalog.DEFAULTS_VERSION).Count);
        }

        [TestMethod]
        public void Help_EverySituationHasLiveRows()
        {
            var map = new KeyMap();
            foreach (InputSituation situation in InputCatalog.Situations)
            {
                Assert.IsTrue(situation.Help.Count > 0, $"{situation.Name} has no F1 rows");
                Assert.IsTrue(situation.Help.Count <= 16, $"{situation.Name}: {situation.Help.Count} F1 rows (keep it short)");
                Assert.AreSame(situation, InputCatalog.Situation(situation.Name));
                foreach (HelpEntry entry in situation.Help)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Label), $"{situation.Name}: a row without a label");
                    Assert.IsTrue(entry.Actions.Count > 0 || !string.IsNullOrWhiteSpace(entry.KeyText), $"{situation.Name}: “{entry.Label}” shows no action or key");
                    foreach (InputAction action in entry.Actions)
                    {
                        Assert.IsTrue(situation.Contains(action), $"{situation.Name}: “{entry.Label}” shows {action}, which isn't live there");
                    }
                    Assert.IsTrue(map.HelpKeys(entry).Length > 0, $"{situation.Name}: “{entry.Label}” has no default key");
                }
            }
            foreach (string name in new[]
            {
                InputCatalog.SIT_WALKING, InputCatalog.SIT_SCAN, InputCatalog.SIT_MEASURE, InputCatalog.SIT_COMMENT,
                InputCatalog.SIT_MARKUP, InputCatalog.SIT_SECTION,
                InputCatalog.SIT_SUN_PANEL, InputCatalog.SIT_CLASHES, InputCatalog.SIT_GRIDS,
                InputCatalog.SIT_START, InputCatalog.SIT_PAUSE
            })
            {
                Assert.IsNotNull(InputCatalog.Situation(name), $"no situation called {name}");
            }
        }

        [TestMethod]
        public void Help_KeyText()
        {
            var map = new KeyMap();
            InputSituation walking = InputCatalog.Situation(InputCatalog.SIT_WALKING);
            HelpEntry move = walking.Help.First(e => e.Label == "Move");
            Assert.AreEqual("WASD", map.HelpKeys(move));
            HelpEntry guns = walking.Help.First(e => e.Actions.Contains(InputAction.Gun1));
            Assert.AreEqual("1 · 2 · 4", map.HelpKeys(guns));
            Assert.AreEqual("RMB · MMB · wheel", map.HelpKeys(walking.Help.First(e => e.Label == "Orbit · pan · zoom")));

            InputSituation clashes = InputCatalog.Situation(InputCatalog.SIT_CLASHES);
            HelpEntry status = clashes.Help.First(e => e.Actions.Contains(InputAction.ClashStatusNew));
            Assert.AreEqual("1–5", map.HelpKeys(status));
            HelpEntry step = clashes.Help.First(e => e.Actions.Contains(InputAction.ClashNext));
            Assert.IsTrue(map.HelpKeys(step).Length > 0);
            HelpEntry group = clashes.Help.First(e => e.Actions.Contains(InputAction.ClashGroup));
            Assert.AreEqual("CTRL+G · CTRL+SHIFT+G", map.HelpKeys(group));

            // It follows rebinds
            map.Assign(InputAction.ClashPickPoints, 0, KeyChord.Parse("F7"), swap: false);
            Assert.AreEqual("F7", map.HelpKeys(clashes.Help.First(e => e.Actions.Contains(InputAction.ClashPickPoints))));
        }

        [TestMethod]
        public void Review_PickPointsUsesKeyboardBinding()
        {
            var map = new KeyMap();
            ushort k = KeyCodes.Letter('K');

            // K: pick points in clash mode, artificial lights walking (never live together)
            Assert.AreEqual(KeyChord.Parse("K"), map.Primary(InputAction.ClashPickPoints));
            Assert.IsFalse(InputCatalog.LiveTogether(InputAction.ClashPickPoints, InputAction.Lights));
            Assert.IsTrue(map.Pressed(InputAction.ClashPickPoints, new FakeKeys().Press(k)));

        }

        [TestMethod]
        public void RetainedToolIds_KeepTheirKeyboardBindingsAndRetiredIdsAreUnknown()
        {
            var map = new KeyMap();
            Assert.AreEqual(KeyChord.Parse("1"), map.Primary(InputCatalog.GunAction(0)));
            Assert.AreEqual(KeyChord.Parse("2"), map.Primary(InputCatalog.GunAction(1)));
            Assert.AreEqual(KeyChord.Parse("4"), map.Primary(InputCatalog.GunAction(2)));
            Assert.AreEqual(InputAction.Gun1, InputCatalog.FromId("Gun1"));
            Assert.AreEqual(InputAction.Gun2, InputCatalog.FromId("Gun2"));
            Assert.AreEqual(InputAction.Gun4, InputCatalog.FromId("Gun4"));
            foreach (string removed in new[] { "Gun3", "Gun5", "PreviousGun", "NextGun", "GunModePrevious", "GunModeNext", "GunWheel" })
            {
                Assert.AreEqual(InputAction.None, InputCatalog.FromId(removed), $"{removed} must not remain a registered action");
            }

            var settings = new LaunchSettings
            {
                KeyBindings = new Dictionary<string, List<string>>
                {
                    ["Gun1"] = new() { "F6" }, ["Gun2"] = new() { "F7" }, ["Gun4"] = new() { "F8" },
                    ["Gun3"] = new() { "F9" }, ["Gun5"] = new() { "F10" }
                }
            };
            var restored = new KeyMap();
            Assert.AreEqual(3, restored.ApplyOverrides(settings.KeyBindings));
            Assert.AreEqual(KeyChord.Parse("F6"), restored.Primary(InputAction.Gun1));
            Assert.AreEqual(KeyChord.Parse("F7"), restored.Primary(InputAction.Gun2));
            Assert.AreEqual(KeyChord.Parse("F8"), restored.Primary(InputAction.Gun4));
        }

        [TestMethod]
        public void Settings_ControlsDefaultsVersion()
        {
            Assert.AreEqual(InputCatalog.DEFAULTS_VERSION, new LaunchSettings().ControlsDefaultsVersion, "a new install has seen the current defaults");
            var settings = new LaunchSettings { ControlsDefaultsVersion = -3 };
            settings.Sanitise();
            Assert.AreEqual(0, settings.ControlsDefaultsVersion);
            Assert.AreEqual(0, new LaunchSettings { ControlsDefaultsVersion = 0 }.Clone().ControlsDefaultsVersion);
        }

        #endregion

        #region Text

        [TestMethod]
        public void Describe_HelpText()
        {
            var map = new KeyMap();
            Assert.AreEqual("WASD", map.DescribeJoined(" ", true, InputAction.MoveForward, InputAction.MoveLeft, InputAction.MoveBack, InputAction.MoveRight));
            Assert.AreEqual("Ctrl+S", map.DescribeJoined(" · ", false, InputAction.Save));
            Assert.AreEqual("1–5", map.DescribeRange(InputAction.ClashStatusNew, 5));
            Assert.AreEqual("Shift+1–9", map.DescribeRange(InputAction.Bookmark1, 9));
            Assert.AreEqual("Shift", map.DescribeModifierVariant(InputAction.SunEarlier, InputAction.SunEarlierFine));
            Assert.AreEqual("W / ↑", map.AllLabels(InputAction.MoveForward));

            map.Assign(InputAction.ClashStatusResolved, 0, KeyChord.Parse("F7"), swap: false);
            Assert.AreEqual("1 2 3 4 F7", map.DescribeRange(InputAction.ClashStatusNew, 5));
            map.Assign(InputAction.MoveLeft, 0, KeyChord.Parse("Ctrl+J"), swap: false);
            Assert.AreEqual("W Ctrl+J S D", map.DescribeJoined(" ", true, InputAction.MoveForward, InputAction.MoveLeft, InputAction.MoveBack, InputAction.MoveRight));
        }

        /// <summary>
        /// The controls tables in docs/controls.md are generated from the defaults. When they are out of date this test rewrites
        /// the block between the markers and reports Inconclusive: review and commit the change.
        /// </summary>
        [TestMethod]
        public void Readme_ControlsTablesAreCurrent()
        {
            string readme = FindReadme();
            if (readme == null)
            {
                Assert.Inconclusive("docs/controls.md not found above the test folder.");
                return;
            }

            string text = File.ReadAllText(readme);
            int begin = text.IndexOf(KeyMap.README_BEGIN, StringComparison.Ordinal);
            int end = text.IndexOf(KeyMap.README_END, StringComparison.Ordinal);
            Assert.IsTrue(begin >= 0 && end > begin, "docs/controls.md lacks the controls markers");

            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            string generated = KeyMap.DefaultsMarkdown().Replace("\r\n", "\n").Replace("\n", newline) + newline;
            int start = begin + KeyMap.README_BEGIN.Length;
            string current = text.Substring(start, end - start);
            if (Normalise(current) == Normalise(generated)) { return; }

            File.WriteAllText(readme, text.Substring(0, start) + generated + text.Substring(end));
            Assert.Inconclusive("docs/controls.md was out of date and has been regenerated: review and commit it.");
        }

        private static string Normalise(string text) => text.Replace("\r\n", "\n").Trim();

        private static string FindReadme()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder != null)
            {
                string candidate = Path.Combine(folder.FullName, "docs", "controls.md"); // Round Z-E: moved out of the README
                if (File.Exists(candidate) && Directory.Exists(Path.Combine(folder.FullName, "src", "BimGo.Core"))) { return candidate; }
                folder = folder.Parent;
            }
            return null;
        }

        #endregion
    }
}
