using SynapseFree.Core.Config;
using SynapseFree.Core.Lighting;

namespace SynapseFree.Core.Tests;

public class ConfigTests
{
    [Fact]
    public void RoundTrip_PreservesPolymorphicActions()
    {
        var macro = new Macro { Name = "Greeting", Steps = [MacroStep.Type("hi"), MacroStep.Wait(50), MacroStep.Down(0x0D), MacroStep.Up(0x0D)] };
        var config = new AppConfig
        {
            HypershiftKey = 0x14,
            Macros = [macro],
            Profiles =
            [
                new Profile
                {
                    Name = "Game",
                    LinkedApps = ["game.exe"],
                    DpiStages = [400, 800],
                    PollingRate = 500,
                    Bindings =
                    [
                        new Binding { Trigger = new Trigger { Source = TriggerSource.NagaButton, Key = 3 }, Action = new MacroAction { MacroId = macro.Id, Playback = MacroPlayback.Toggle } },
                        new Binding { Trigger = new Trigger { Key = 0x70, Modifiers = ModifierKeys.Ctrl }, Action = new KeyComboAction { Vk = 0xB3 }, Layer = BindingLayer.Hypershift },
                        new Binding { Trigger = new Trigger { Source = TriggerSource.NagaButton, Key = 12 }, Action = new DpiAction { Operation = DpiOperation.Sniper, Value = 400 } },
                        new Binding { Trigger = new Trigger { Source = TriggerSource.NagaButton, Key = 11 }, Action = new LaunchAction { Path = @"C:\Windows\notepad.exe" } },
                    ],
                },
            ],
            ActiveProfile = "Game",
            Naga = new NagaHardwareState { Claimed = true, OriginalFunctions = { ["40"] = "0202001E000000" } },
        };

        string json = ConfigStore.Serialize(config);
        var loaded = ConfigStore.Deserialize(json);
        loaded.Normalize();

        Assert.Contains("\"type\": \"macro\"", json);
        var profile = Assert.Single(loaded.Profiles);
        Assert.Equal("Game", loaded.ActiveProfile);
        Assert.Equal(500, profile.PollingRate);
        var macroAction = Assert.IsType<MacroAction>(profile.Bindings[0].Action);
        Assert.Equal(macro.Id, macroAction.MacroId);
        Assert.Equal(MacroPlayback.Toggle, macroAction.Playback);
        Assert.IsType<KeyComboAction>(profile.Bindings[1].Action);
        Assert.Equal(BindingLayer.Hypershift, profile.Bindings[1].Layer);
        Assert.Equal(400, Assert.IsType<DpiAction>(profile.Bindings[2].Action).Value);
        Assert.IsType<LaunchAction>(profile.Bindings[3].Action);
        Assert.Equal(4, loaded.Macros[0].Steps.Count);
        Assert.Equal("0202001E000000", loaded.Naga.OriginalFunctions["40"]);
    }

    [Fact]
    public void Normalize_RepairsEmptyAndInvalidValues()
    {
        var config = new AppConfig { Profiles = [], ActiveProfile = "missing" };
        config.Normalize();
        Assert.Single(config.Profiles);
        Assert.Equal(config.Profiles[0].Name, config.ActiveProfile);

        config.Profiles[0].DpiStages = [50];
        config.Profiles[0].ActiveDpiStage = 9;
        config.Normalize();
        Assert.Equal([800, 1600, 3200], config.Profiles[0].DpiStages);
        Assert.InRange(config.Profiles[0].ActiveDpiStage, 0, 2);
    }

    [Fact]
    public void Store_SavesAndLoads()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SynapseFreeTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ConfigStore(Path.Combine(dir, "config.json"));
            var config = store.Load();
            config.Profiles.Add(new Profile { Name = "Work" });
            store.Save(config);
            store.Save(config); // second save exercises File.Replace

            var loaded = store.Load();
            Assert.Equal(["Default", "Work"], loaded.Profiles.Select(p => p.Name));
            Assert.True(File.Exists(store.FilePath + ".bak"));
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Store_CorruptFile_IsMovedAside_AndDefaultsAreUsed()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SynapseFreeTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var store = new ConfigStore(Path.Combine(dir, "config.json"));
            File.WriteAllText(store.FilePath, "{ \"profiles\": [ not json");

            var config = store.Load(out var warning);

            Assert.NotNull(warning);
            Assert.Single(config.Profiles);
            Assert.False(File.Exists(store.FilePath));
            Assert.Single(Directory.GetFiles(dir, "config.json.unreadable-*"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Store_CopiesSettingsFromTheOldAppName_Once()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SynapseFreeTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            string legacy = Path.Combine(dir, "RazerArm", "config.json");
            string current = Path.Combine(dir, "SynapseFree", "config.json");
            Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
            var old = new AppConfig();
            old.Profiles.Add(new Profile { Name = "Game" });
            File.WriteAllText(legacy, ConfigStore.Serialize(old));

            var store = new ConfigStore(current, legacy);
            Assert.Equal(["Default", "Game"], store.Load().Profiles.Select(p => p.Name));
            Assert.True(File.Exists(legacy)); // left in place

            // Later edits win: the old file is never copied over an existing one.
            var edited = store.Load();
            edited.Profiles.RemoveAt(1);
            store.Save(edited);
            Assert.Single(new ConfigStore(current, legacy).Load().Profiles);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void DescribeForImport_ListsProgramsThatBindingsStart()
    {
        var config = new AppConfig();
        config.Profiles[0].Bindings.Add(new Binding
        {
            Trigger = new Trigger { Source = TriggerSource.NagaButton, Key = 3 },
            Action = new LaunchAction { Path = @"C:\Tools\thing.exe", Arguments = "--quiet" },
        });
        config.Profiles[0].Bindings.Add(new Binding { Action = new TextAction { Text = "cmd\nrm -rf \u202Egnp.exe" } });
        config.Macros.Add(new Macro { Name = "Greet", Steps = [MacroStep.Type("hello\n")] });

        string summary = ConfigStore.DescribeForImport(config);

        Assert.Contains("Bindings: 2", summary);
        Assert.Contains(@"C:\Tools\thing.exe --quiet", summary);
        Assert.Contains("Naga side 3", summary);
        Assert.Contains("\"cmd⏎rm -rf ·gnp.exe\"", summary);   // full text, line break and bidi override made visible
        Assert.Contains("Greet: type \"hello⏎\"", summary);
        Assert.Contains("START PROGRAMS (check you recognise every one): none", ConfigStore.DescribeForImport(new AppConfig()));
    }

    [Theory]
    [InlineData("a\rb", "a⏎b")]
    [InlineData("a\r\nb", "a⏎b")]
    [InlineData("a\nb\tc", "a⏎b→c")]
    [InlineData("x\u0003y\u202Ez", "x·y·z")]
    public void Visible_ShowsEveryLineBreakAndHiddenCharacter(string input, string expected) =>
        Assert.Equal(expected, ConfigStore.Visible(input));

    [Fact]
    public void ProfileClone_IsDeepAndUnlinked()
    {
        var profile = new Profile { Name = "A", LinkedApps = ["x"], Bindings = [new Binding { Action = new TextAction { Text = "t" } }] };
        var copy = profile.Clone("B");
        Assert.Equal("B", copy.Name);
        Assert.Empty(copy.LinkedApps);
        Assert.NotSame(profile.Bindings[0], copy.Bindings[0]);
        Assert.Equal("t", Assert.IsType<TextAction>(copy.Bindings[0].Action).Text);
    }

    [Fact]
    public void Lighting_RoundTrips()
    {
        var config = new AppConfig();
        config.Lighting["026C"] = new LightingSetting { Effect = LightingEffect.Wave, Direction = 2, Brightness = 40, Color1 = "#FF0000" };

        string json = ConfigStore.Serialize(config);
        var loaded = ConfigStore.Deserialize(json);

        Assert.Contains("\"lighting\"", json);
        Assert.Contains("\"effect\": \"wave\"", json);
        var setting = loaded.Lighting["026C"];
        Assert.Equal((LightingEffect.Wave, 2, 40, "#FF0000"), (setting.Effect, setting.Direction, setting.Brightness, setting.Color1));
    }

    [Fact]
    public void OldConfig_HasNoLighting_AndTouchesNothing()
    {
        var loaded = ConfigStore.Deserialize("{}");
        loaded.Normalize();

        Assert.NotNull(loaded.Lighting);
        Assert.Empty(loaded.Lighting);
    }

    [Fact]
    public void Normalize_ClampsLightingValues()
    {
        var config = new AppConfig();
        config.Lighting["026C"] = new LightingSetting { Brightness = 250, Speed = 9, Direction = 0, Color1 = "bad", Color2 = "#00ff00" };
        config.Lighting["0067"] = new LightingSetting { Effect = LightingEffect.Starlight };
        config.Lighting["BEEF"] = new LightingSetting { Brightness = 999 };

        config.Normalize();

        var keyboard = config.Lighting["026C"];
        Assert.Equal((100, 4, 1, "#44D62C", "#00FF00"), (keyboard.Brightness, keyboard.Speed, keyboard.Direction, keyboard.Color1, keyboard.Color2));
        Assert.Equal(LightingEffect.Static, config.Lighting["0067"].Effect);
        Assert.Equal(999, config.Lighting["BEEF"].Brightness); // unknown devices are kept as they are
    }

    [Fact]
    public void Normalize_ClampsLightingColourMode()
    {
        var config = ConfigStore.Deserialize("""{ "lighting": { "026C": { "effect": "breathing", "colors": 7 } } }""");

        config.Normalize();

        Assert.Equal(LightingColorMode.One, config.Lighting["026C"].Colors);
    }

    [Fact]
    public void Normalize_DropsEmptyLightingEntries()
    {
        var config = ConfigStore.Deserialize("""{ "lighting": { "026C": null, "0F20": { "effect": "wave" } } }""");

        config.Normalize();

        Assert.False(config.Lighting.ContainsKey("026C"));
        Assert.Equal(LightingEffect.Wave, config.Lighting["0F20"].Effect);
    }
}
