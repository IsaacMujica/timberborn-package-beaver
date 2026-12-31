using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using BeaverKit;
using Newtonsoft.Json.Linq;
using Timberborn.AssetSystem;
using Timberborn.BlueprintSystem;
using Timberborn.GameFactionSystem;
using Timberborn.NeedSpecs;
using Timberborn.SerializationSystem;

// Usage: Tests <game Managed folder> <build output> <the game's Blueprints.zip>
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(args[0], name.Name + ".dll");
    if (name.Name == "Timberborn.LocalizationSerialization" && !File.Exists(path))
    {
        // Not in every copy of the game's files. A need only has to be able to hold its text.
        using var made = Mono.Cecil.AssemblyDefinition.CreateAssembly(new Mono.Cecil.AssemblyNameDefinition(name.Name, new Version(0, 0, 0, 0)), name.Name, Mono.Cecil.ModuleKind.Dll);
        var types = made.MainModule.TypeSystem;
        var text = new Mono.Cecil.TypeDefinition(name.Name, "LocalizedText", Mono.Cecil.TypeAttributes.Public | Mono.Cecil.TypeAttributes.Class, types.Object);
        var maker = new Mono.Cecil.MethodDefinition(".ctor", Mono.Cecil.MethodAttributes.Public | Mono.Cecil.MethodAttributes.HideBySig | Mono.Cecil.MethodAttributes.SpecialName | Mono.Cecil.MethodAttributes.RTSpecialName, types.Void);
        maker.Parameters.Add(new Mono.Cecil.ParameterDefinition(types.String));
        maker.Body.GetILProcessor().Emit(Mono.Cecil.Cil.OpCodes.Ret);
        text.Methods.Add(maker);
        made.MainModule.Types.Add(text);
        var stream = new MemoryStream();
        made.Write(stream);
        stream.Position = 0;
        return context.LoadFromStream(stream);
    }

    var unity = Path.Combine(typeof(Checks).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(one => one.Key == "Unity").Value, name.Name + ".dll");
    if (name.Name.StartsWith("UnityEngine") && File.Exists(unity))
    {
        // The package gives engine methods a body, which .NET refuses. Reading and writing it with Cecil leaves the bodies out.
        var others = new Mono.Cecil.DefaultAssemblyResolver();
        others.AddSearchDirectory(Path.GetDirectoryName(unity));
        using var module = Mono.Cecil.AssemblyDefinition.ReadAssembly(unity, new Mono.Cecil.ReaderParameters { AssemblyResolver = others });
        // The other methods only throw. Colours are plain numbers, so their constructor gets its real body back.
        if (module.MainModule.GetType("UnityEngine.Color") is { } color)
        {
            var make = color.Methods.Single(one => one.IsConstructor && one.Parameters.Count == 4);
            make.Body = new Mono.Cecil.Cil.MethodBody(make);
            var lines = make.Body.GetILProcessor();
            foreach (var part in make.Parameters)
            {
                lines.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0);
                lines.Emit(Mono.Cecil.Cil.OpCodes.Ldarg, part);
                lines.Emit(Mono.Cecil.Cil.OpCodes.Stfld, color.Fields.Single(field => field.Name == part.Name));
            }

            lines.Emit(Mono.Cecil.Cil.OpCodes.Ret);
        }

        // Unity's log needs Unity, so here it says nothing.
        foreach (var log in module.MainModule.GetType("UnityEngine.Debug")?.Methods.Where(one => one.Name.StartsWith("Log") && one.ReturnType.FullName == "System.Void") ?? Array.Empty<Mono.Cecil.MethodDefinition>())
        {
            log.Body = new Mono.Cecil.Cil.MethodBody(log);
            log.Body.GetILProcessor().Emit(Mono.Cecil.Cil.OpCodes.Ret);
        }

        var clean = new MemoryStream();
        module.Write(clean);
        clean.Position = 0;
        return context.LoadFromStream(clean);
    }

    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
return new Checks(args[1], args[2]).Run();

internal sealed class Checks
{
    private readonly string _built, _stock;
    private int _failed;

    internal Checks(string built, string stock) { _built = built; _stock = stock; }

    private void Check(string what, Func<bool> test)
    {
        bool ok;
        try { ok = test(); } catch (Exception error) { ok = false; Console.WriteLine(error); }
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
        if (!ok) _failed++;
    }

    internal int Run()
    {
        Rules();
        Rolls();
        Saving();
        Files();
        RuleFiles();
        Families();
        Order();
        Numbers();
        Game();
        Hooks();
        foreach (var (name, good) in GlbChecks.All().Concat(CopyChecks.All()).Concat(WorkshopChecks.All()).Concat(BotChecks.All())) Check(name, good);
        Console.WriteLine(_failed == 0 ? "All passed" : _failed + " failed");
        return _failed;
    }

    private static readonly Func<Timberborn.BaseComponentSystem.BaseComponent, UnityEngine.Texture> Any = _ => null;
    private static Look Rule(string id, Action<Look> more) { var look = new Look { Id = id, Chance = 1 }; more(look); return look; }
    private static Look Code(string id, Action<Look> more) { var look = new Look { Id = id }; more(look); return look; }
    private static Given Got(string id, bool picked = false) => new Given { Id = id, Picked = picked };
    private static Outcome Decide(Look[] looks, Given[] given = null, bool kit = false, string name = "Clover", string job = null, params string[] off) =>
        LookRules.Decide(looks, given ?? Array.Empty<Given>(), new Who("seed", name, job, kit), part => !off.Contains(part));
    private static string Ids(IEnumerable<Look> looks) => string.Join(",", looks.Select(look => look.Id));

    private void Rules()
    {
        var low = Rule("A.low", look => look.Fur = Any);
        var high = Rule("B.high", look => { look.Fur = Any; look.Priority = 5; });
        Check("fur: the higher priority wins, and the other is reported", () => { var got = Decide(new[] { low, high }); return got.Fur == high && got.GaveWay.Single() == (Looks.Fur, high, low); });
        Check("fur: the player's pick wins over priority", () => Decide(new[] { low, high }, new[] { Got("A.low", true) }).Fur == low);
        Check("fur: given without a pick does not win over priority", () => Decide(new[] { low, high }, new[] { Got("A.low") }).Fur == high);
        Check("fur for adults only is not on a kit", () => Decide(new[] { high }, kit: true).Fur == null);
        var marks = new[] { Rule("M.top", look => { look.Mark = Any; look.MarkOrder = 9; }), Rule("M.b", look => look.Mark = Any), Rule("M.a", look => look.Mark = Any) };
        Check("marks: all, in order", () => Ids(Decide(marks).Marks) == "M.a,M.b,M.top");
        Check("marks: off by the player", () => Decide(marks, off: Looks.Marks).Marks.Count == 0);
        var dyes = new[] { Code("D.old", look => look.Dye = default(UnityEngine.Color)), Code("D.new", look => look.Dye = default(UnityEngine.Color)), Rule("D.rule", look => { look.Dye = default(UnityEngine.Color); look.Priority = 99; }) };
        Check("dye: the newest shows", () => Decide(dyes, new[] { Got("D.old"), Got("D.new") }).Dye.Id == "D.new");
        Check("dye: the older one comes back", () => Decide(dyes, new[] { Got("D.old") }).Dye.Id == "D.old");
        Check("dye: a rule shows when nothing was given", () => Decide(dyes).Dye.Id == "D.rule");
        Check("Bobingabout's scripts are known by themselves, whatever the mod is called", () => LookBook.HasScripts(new[] { typeof(LookBook).Assembly, typeof(Checks).Assembly }) && !LookBook.HasScripts(new[] { typeof(LookBook).Assembly }));
        Check("no dye", () => Decide(marks).Dye == null);
        var hat = Rule("H", look => look.Hat = new Worn { Attachment = "x" });
        var free = Rule("F", look => { look.Hat = new Worn { Model = "x" }; look.NoJob = true; });
        Check("a hat for those without a job", () => Decide(new[] { free }).Hat == free && Decide(new[] { free }, job: "Inventor.Folktails").Hat == null && Decide(new[] { free }, kit: true).Hat == null);
        var body = Rule("Y", look => look.Body = "x");
        Check("body: by age, and off by the player", () => Decide(new[] { body }).Body == body && Decide(new[] { body }, kit: true).Body == null && Decide(new[] { body }, off: Looks.Bodies).Body == null);
        Check("hats: adults only", () => Decide(new[] { hat }).Hat == hat && Decide(new[] { hat }, kit: true).Hat == null);
        var group = new[] { Rule("G.a", look => { look.Mark = Any; look.Group = "G"; }), Rule("G.b", look => { look.Mark = Any; look.Group = "G"; look.Priority = 1; }), Code("G.c", look => { look.Mark = Any; look.Group = "G"; }) };
        Check("group: one rule", () => Ids(Decide(group).Marks) == "G.b");
        Check("group: given comes before a rule", () => Ids(Decide(group, new[] { Got("G.c") }).Marks) == "G.c");
        Check("a given look whose mod is missing is skipped", () => Decide(group, new[] { Got("Gone") }).Active.Count == 1);
        Check("a broken look is skipped", () => { var broken = Rule("X", look => { look.Fur = Any; look.Priority = 100; look.Broken = true; }); return Decide(new[] { broken, low }).Fur == low; });
        var cape = Rule("K", look => look.Back = new Worn { Model = "x" });
        Check("a hat and a thing on the back at once, adults only, and off with the hats", () => { var got = Decide(new[] { hat, cape }); return got.Hat == hat && got.Back == cape && got.GaveWay.Count == 0 && Decide(new[] { cape }, kit: true).Back == null && Decide(new[] { cape }, off: Looks.Hats).Back == null; });
        Check("two on the back: one gives way, under its own name", () => { var other = Rule("L", look => { look.Back = new Worn { Model = "y" }; look.Priority = 1; }); var got = Decide(new[] { cape, other }); return got.Back == other && got.GaveWay.Single() == (Looks.Back, other, cape); });
        Check("bots wear only what is for bots, and beavers don't wear that", () =>
        {
            var metal = Rule("R", look => { look.Dye = default(UnityEngine.Color); look.Bots = true; look.Adults = look.Kits = false; });
            Outcome As(bool bot) => LookRules.Decide(new[] { hat, metal }, new Given[0], new Who("s", "n", null, false, bot), _ => true);
            return As(true).Active.Single() == metal && As(false).Active.Single() == hat;
        });
        Check("a hidden look counts as not there: another of its group takes its place, and what was given waits", () =>
        {
            var given = Code("G.d", look => { look.Mark = Any; look.Group = "G"; look.Hidden = true; });
            return Ids(Decide(group.Append(given).ToArray(), new[] { Got("G.d") }).Marks) == "G.b";
        });
        Check("hiding by the start of the id, before a town is open, and twice", () =>
        {
            Looks.SetShown("Dapper.Job.", false);
            Looks.SetShown("Dapper.Job.Hat", false);
            var both = Looks.IsHidden("Dapper.Job.Hat1") && Looks.IsHidden("Dapper.Job.x") && !Looks.IsHidden("Dapper.Free.x") && !Looks.IsHidden("dapper.job.x");
            Looks.Clear();
            both &= Looks.IsHidden("Dapper.Job.x");
            Looks.SetShown("Dapper.Job.", true);
            var one = Looks.IsHidden("Dapper.Job.Hat1") && !Looks.IsHidden("Dapper.Job.x");
            Looks.SetShown("Dapper.Job.Hat", true);
            Looks.SetShown("Never", true);
            return both && one && !Looks.IsHidden("Dapper.Job.Hat1");
        });
        Check("the page for players: only different mods, counted by beavers, the most first", () =>
        {
            Look Of(string id, string source) => new Look { Id = id, Source = source };
            var (a, b, c) = (Of("A.one", "Mod A"), Of("A.two", "Mod A"), Of("C.x", ""));
            var list = Sharing.Clashes(new[] { new[] { ("Hats", a, b), ("Hats", a, c) }, new[] { ("Hats", a, c), ("Hats", a, c) }, new[] { ("Back", c, b) } }.Select(one => (IReadOnlyList<(string, Look, Look)>)one));
            return string.Join(";", list.Select(one => $"{one.Part},{one.Winner},{one.Other},{one.Beavers}")) == "Hats,Mod A,C,2;Back,C,Mod A,1" && Sharing.Lines((key, _) => key).Single() == "Closed";
        });
        Check("code-only looks come to nobody by themselves", () => Decide(new[] { Code("C", look => look.Mark = Any) }).Active.Count == 0);
        var named = Rule("N", look => { look.Mark = Any; look.Names = new HashSet<string>(new[] { "Maple" }, StringComparer.OrdinalIgnoreCase); });
        Check("by name", () => Decide(new[] { named }, name: " maple ").Active.Count == 1 && Decide(new[] { named }).Active.Count == 0 && Decide(new[] { named }, name: null).Active.Count == 0);
        var job = Rule("J", look => { look.Mark = Any; look.Workplaces = new HashSet<string> { "Inventor.Folktails" }; });
        Check("by job", () => Decide(new[] { job }, job: "Inventor.Folktails").Active.Count == 1 && Decide(new[] { job }).Active.Count == 0);
        Check("a look that is given and also by rule counts once", () => Decide(new[] { low }, new[] { Got("A.low") }).Active.Count == 1);
    }

    private void Rolls()
    {
        double Share(string id, float chance) => Enumerable.Range(0, 20000).Count(one => LookRules.Roll(new Guid(one, 7, 9, 1, 2, 3, 4, 5, 6, 7, 8).ToString("N"), id) < chance) / 20000.0;
        Check("a chance of 40% gives 38 to 42%", () => Share("BeaverKitSample.Freckles", .4f) is > .38 and < .42);
        Check("a chance of 2% gives 1.5 to 2.5%", () => Share("Mod.Rare", .02f) is > .015 and < .025);
        Check("the same beaver always rolls the same", () => LookRules.Roll("a", "b") == LookRules.Roll("a", "b"));
        Check("two looks don't go together by accident", () =>
        {
            var both = Enumerable.Range(0, 20000).Select(one => new Guid(one, 7, 9, 1, 2, 3, 4, 5, 6, 7, 8).ToString("N")).Count(seed => LookRules.Roll(seed, "Mod.A1") < .5 && LookRules.Roll(seed, "Mod.A2") < .5);
            return both is > 4700 and < 5300;
        });
    }

    private void Saving()
    {
        string Round(string text) => Given.Read(text)?.ToText();
        Check("given looks survive saving", () => Round("A.b|0|1") == "A.b|0|1" && Round("A.b|812.3333333333334|0") == "A.b|812.3333333333334|0");
        Check("a longer text from a newer version is read", () => Round("A.b|0|1|new") == "A.b|0|1");
        Check("broken ones are left out", () => new[] { "", "A", "|0|1", "A|x|0", "A|NaN|0" }.All(text => Given.Read(text) == null));
        Check("ids with the sign between are refused", () => Look.ProblemWithId("a|b") != null && Look.ProblemWithId(" ") != null && Look.ProblemWithId("a.b") == null);
        Check("colours", () => Look.TryColor("#FF8000", .5f, out var color) && color.r == 1 && Math.Abs(color.g - 128 / 255f) < .001 && color.b == 0 && color.a == .5f
                               && new[] { "red", "#12", "#GGGGGG", "1234567" }.All(text => !Look.TryColor(text, 1, out _)));
    }

    /// <summary>The sample's files, read by the game's own code.</summary>
    private void Files()
    {
        var read = new SerializedObjectReaderWriter(new JsonMerger());
        var basic = new BasicDeserializer(null);
        var sample = Path.Combine(_built, "BeaverKitSample");
        BeaverLookSpec Spec(string json) => (BeaverLookSpec)Deserialize(basic, read.ReadJson(json).Get<SerializedObject>("BeaverLookSpec"));
        // Without a place: the Unity package that the tests use has no real Vector3.
        Check("a hat model from a file knows its size", () =>
        {
            var hat = Look.From(Spec("{\"BeaverLookSpec\":{\"Id\":\"a\",\"HatModel\":\"b\",\"HatScale\":0.5}}"), "Folktails", null, null, out var problem);
            var both = Look.From(Spec("{\"BeaverLookSpec\":{\"Id\":\"a\",\"HatModel\":\"b\",\"Hat\":\"c\"}}"), "Folktails", null, null, out var twoHats);
            return problem == null && hat.Hat.Scale == .5f && hat.Hat.Model == "b" && hat.Hat.Attachment == null && both == null && twoHats != null;
        });
        foreach (var file in Directory.GetFiles(Path.Combine(sample, "BeaverLooks")))
        {
            var spec = Spec(File.ReadAllText(file));
            var paths = new List<string>();
            var fits = new List<string>();
            Check("sample file " + spec.Id, () =>
            {
                foreach (var faction in new[] { "Folktails", "IronTeeth" })
                {
                    var look = Look.From(spec, faction, path => { paths.Add(path); return null; }, path => { paths.Add(path); return null; }, out var problem);
                    if (problem != null) throw new Exception(problem);
                    if (look == null) continue;
                    fits.Add(faction);
                    look.Mark?.Invoke(null);
                    look.KitMark?.Invoke(null);
                    look.Portrait?.Invoke();
                    look.KitPortrait?.Invoke();
                }

                Console.WriteLine($"      {string.Join(" and ", fits)}: chance {spec.Chance}, names {spec.Names.Length}, pictures {string.Join(", ", paths.Distinct())}");
                var body = new[] { spec.Body, spec.HatModel }.All(path => path == null || File.Exists(Path.Combine(sample, path + ".json")));
                return fits.Count > 0 && body && paths.All(path => File.Exists(Path.Combine(sample, path + ".png")));
            });
        }

        Look From(string json, out string problem) => Look.From(Spec("{\"BeaverLookSpec\":" + json + "}"), "Folktails", _ => null, _ => null, out problem);
        Check("everything left out but Id and Mark: only for code", () => From("{\"Id\":\"a\",\"Mark\":\"m\"}", out var problem) is { Chance: 0, Adults: true, Kits: true } && problem == null);
        Check("on the back and for bots, from a file", () => From("{\"Id\":\"a\",\"Back\":\"b\"}", out var problem) is { Back: { Attachment: "b", Scale: 1f }, Hat: null, Adults: true, Bots: false } && problem == null
            && From("{\"Id\":\"a\",\"BackModel\":\"b\",\"BackScale\":0.5,\"Age\":\"Bot\"}", out _) is { Back: { Model: "b", Scale: .5f }, Adults: false, Kits: false, Bots: true }
            && From("{\"Id\":\"a\",\"Back\":\"b\",\"BackModel\":\"c\"}", out var two) == null && two != null && From("{\"Id\":\"a\",\"Back\":\"b\",\"BackScale\":0}", out var flat) == null && flat != null);
        Check("a name without a chance is always", () => From("{\"Id\":\"a\",\"Mark\":\"m\",\"Names\":[\"Maple\"]}", out _).Chance == 1);
        Check("shade, size and picture size are read, and each is enough alone but the last", () => From("{\"Id\":\"a\",\"Shade\":\"#FF8000\"}", out _) is { Shade: { r: 1f, b: 0f, a: 1f }, Size: null, PictureSize: 1024 }
            && From("{\"Id\":\"a\",\"Size\":0.9}", out _) is { Size: .9f, Shade: null } && From("{\"Id\":\"a\",\"Mark\":\"m\",\"PictureSize\":512}", out _).PictureSize == 512 && From("{\"Id\":\"a\",\"PictureSize\":512}", out _) == null);
        Check("one shade and one size: priority, then the newest, and the player's switches", () =>
        {
            var looks = new[] { "{\"Id\":\"a\",\"Shade\":\"#808080\",\"Size\":0.9,\"Chance\":1}", "{\"Id\":\"b\",\"Shade\":\"#FFFFFF\",\"Chance\":1,\"Priority\":1}", "{\"Id\":\"c\",\"Size\":1.1}" }.Select(json => From(json, out _)).ToList();
            var given = new List<Given> { new Given { Id = "c" } };
            var kit = LookRules.Decide(looks, given, new Who("s", "n", null, true), _ => true);
            var off = LookRules.Decide(looks, given, new Who("s", "n", null, false), part => part != Looks.Dye && part != Looks.Bodies);
            return kit.Shade.Id == "b" && kit.Size.Id == "c" && LookRules.Decide(looks, new Given[0], new Who("s", "n", null, false), _ => true).Size.Id == "a" && off.Shade == null && off.Size == null;
        });
        Check("mistakes are named", () => new[] { "{\"Id\":\"a\",\"Shade\":\"brown\"}", "{\"Id\":\"a\",\"Size\":1.5}", "{\"Id\":\"a\",\"Mark\":\"m\",\"PictureSize\":2048}", "{\"Mark\":\"m\"}", "{\"Id\":\"a\"}", "{\"Id\":\"a\",\"Dye\":\"red\"}", "{\"Id\":\"a\",\"Mark\":\"m\",\"Age\":\"Old\"}" }
            .All(json => { var look = From(json, out var problem); Console.WriteLine("      " + problem); return look == null && problem != null; }));

        Check("far hats: shadow goes at half the distance, the hat at the whole, and none flickers on the line", () =>
        {
            int Next(int state, float tiles, float limit = 90) => FarHats.Next(state, tiles * tiles, limit);
            return Next(0, 40) == 0 && Next(0, 46) == 0 && Next(0, 48) == 1 && Next(1, 46) == 1 && Next(1, 44) == 0 && Next(1, 92) == 1 && Next(0, 95) == 2 && Next(2, 92) == 2 && Next(2, 89) == 1 && Next(2, 10) == 0
                && Next(2, 500, 0) == 0;
        });
        Check("cost of deciding looks: 80 looks, 500 beavers", () =>
        {
            var many = Enumerable.Range(0, 80).Select(one => From("{\"Id\":\"MyMod.Look" + one + "\",\"Mark\":\"m\",\"Chance\":0.2,\"Group\":\"g" + one % 5 + "\"}", out _)).ToList();
            void All() { for (var i = 0; i < 500; i++) LookRules.Decide(many, new Given[0], new Who("0123456789abcdef0123456789abcde" + i, "n", null, false), _ => true); }
            All();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            All();
            Console.WriteLine($"      {clock.Elapsed.TotalMilliseconds:0.0} ms");
            return true;
        });

        Check("cost of a switch: 44 looks, 1000 beavers", () =>
        {
            var many = Enumerable.Range(0, 44).Select(one => From("{\"Id\":\"MyMod.Look" + one + "\",\"Mark\":\"m\",\"Chance\":0.2,\"Group\":\"g" + one % 5 + "\"}", out _)).ToList();
            void All() { for (var i = 0; i < 1000; i++) LookRules.Decide(many, new Given[0], new Who("0123456789abcdef0123456789abcde" + i, "n", null, false), _ => true); }
            All();
            var before = GC.GetAllocatedBytesForCurrentThread();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            All();
            Console.WriteLine($"      {clock.Elapsed.TotalMilliseconds:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - before) / 1048576f:0.0} MB");
            return true;
        });

        // Hats: the sample's file must join the game's own beaver file, or no hat is ever found (this happened in the first test mod).
        Check("the sample's hats join the game's beaver file", () =>
        {
            var file = Path.Combine(sample, "Characters", "Beaver", "BeaverAdult.blueprint.json");
            if (AssetPathHelper.NormalizeAssetPath(file, sample) != "characters/beaver/beaveradult.blueprint") return false;
            using var zip = System.IO.Compression.ZipFile.OpenRead(_stock);
            using var reader = new StreamReader(zip.GetEntry("Characters/Beaver/BeaverAdult.blueprint.json").Open());
            var stock = (JArray)JObject.Parse(reader.ReadToEnd())["TemplateAttachmentsSpec"]["Attachments"];
            var ours = (JArray)JObject.Parse(File.ReadAllText(file))["TemplateAttachmentsSpec"]["Attachments#append"];
            var prefabs = stock.Select(one => (string)one["Prefab"]).ToHashSet();
            var hats = Directory.GetFiles(Path.Combine(sample, "BeaverLooks")).Select(path => (string)JObject.Parse(File.ReadAllText(path))["BeaverLookSpec"]["Hat"]).Where(hat => hat != null);
            return ours.All(one => prefabs.Contains((string)one["Prefab"]) && stock.All(other => (string)other["AttachmentId"] != (string)one["AttachmentId"]))
                   && hats.All(hat => ours.Count(one => (string)one["AttachmentId"] == hat) == 1);
        });
    }

    private static object Deserialize(BasicDeserializer basic, SerializedObject data, Type type = null)
    {
        // The game asks its AssetRef reader first; without one, and without AssetRef lines in our spec, this stands in for it.
        typeof(BasicDeserializer).GetField("_assetRefDeserializer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(basic, new AssetRefDeserializer(null));
        return basic.Deserialize(data, type ?? typeof(BeaverLookSpec));
    }

    private void Game()
    {
        Check("the portrait method is found", () => Portraits.Target() is { } method && method.ReturnType.Name == "Sprite");
        Check("the sample with code uses Package Beaver itself and brings no copy", () =>
        {
            var folder = Path.Combine(_built, "BeaverKitSampleCode");
            return Assembly.LoadFrom(Path.Combine(folder, "BeaverKitSampleCode.dll")).GetReferencedAssemblies().Any(one => one.Name == "BeaverKit") && !File.Exists(Path.Combine(folder, "BeaverKit.dll"));
        });
        Check("calls without a town do nothing", () => !Looks.IsReady && !Looks.Give(null, "x") && !Looks.Has(null, "x") && Looks.InGroup(null, "g") == null && Looks.All(null).Count == 0 && Looks.DaysLeft(null, "x") == 0);
        Check("the other calls without a town do nothing", () => !Memory.Set(null, "a", "b") && Memory.Get(null, "a") == null && Memory.With("a").Count == 0 && Family.Of(null) == null && Family.Everybody.Count == 0
            && !Bonuses.Set(null, "a", "WorkingSpeed", 1) && Bonuses.Total(null, "WorkingSpeed") == 1 && !Work.Refuse(null, "a") && !Work.SetHours(null, "a", false) && !Needs.Fill(null, "Hunger", 1) && Needs.Of(null).Count == 0
            && Life.DaysLeft(null) == 0 && Life.AwayWith(null) == null && !Moves.Place(null, "a", null) && !Moves.Free(null, "a") && !Habits.IsWorking("a") && Needs.Source("Hunger") == null);
        Check("adding without a town says why", () => { try { Looks.AddMark("x", Any); return false; } catch (InvalidOperationException) { return true; } });
    }

    private void RuleFiles()
    {
        var read = new SerializedObjectReaderWriter(new JsonMerger());
        var basic = new BasicDeserializer(null);
        BeaverRuleSpec Spec(string json) => (BeaverRuleSpec)Deserialize(basic, read.ReadJson(json).Get<SerializedObject>("BeaverRuleSpec"), typeof(BeaverRuleSpec));
        using var zip = System.IO.Compression.ZipFile.OpenRead(_stock);
        JObject Stock(string path) { using var reader = new StreamReader(zip.GetEntry(path).Open()); return JObject.Parse(reader.ReadToEnd()); }
        string Clips(string path) => Stock(path).Descendants().OfType<JProperty>().First(one => one.Name == "BoolParameters").Value.ToString();
        var bonuses = zip.Entries.Where(one => one.FullName.Contains("BonusType") && one.Name.EndsWith(".json")).Select(one => (string)Stock(one.FullName)["BonusTypeSpec"]?["Id"]).ToHashSet();
        foreach (var file in Directory.GetFiles(Path.Combine(_built, "BeaverKitSample", "BeaverRules")))
        {
            var spec = Spec(File.ReadAllText(file));
            Check("sample rule " + spec.Id, () =>
            {
                var made = new[] { "Folktails", "IronTeeth" }.Select(faction => { var rule = BeaverKit.Rule.From(spec, faction, out var problem); if (problem != null) throw new Exception(problem); return rule; }).ToList();
                return made.Count(rule => rule != null) == 1 && spec.Bonuses.All(one => bonuses.Contains(one.Id) && one.MultiplierDelta != 0)
                       && new[] { "Adult", "Child" }.All(age => Clips($"Characters/Beaver/Beaver{age}.blueprint.json").Contains($"\"{spec.Habit.Animation}\""));
            });
        }

        Rule From(string json, out string problem) => BeaverKit.Rule.From(Spec("{\"BeaverRuleSpec\":" + json + "}"), "Folktails", out problem);
        Check("a rule without a line about who is for everybody", () => From("{\"Id\":\"a\",\"NeedsOff\":[\"Fun\"]}", out var problem) is { Chance: 1, Adults: true, Kits: true } && problem == null);
        Check("a rule for bots", () => { var rule = From("{\"Id\":\"a\",\"NeedsOff\":[\"Fun\"],\"Age\":\"Bot\"}", out _); return rule.Takes(new Who("s", "n", null, false, true)) && !rule.Takes(new Who("s", "n", null, false)); });
        Check("rules without an age leave bots alone", () => !From("{\"Id\":\"a\",\"NeedsOff\":[\"Fun\"]}", out _).Takes(new Who("s", "n", null, false, true)));
        Check("a rule by job", () => { var rule = From("{\"Id\":\"a\",\"NeedsOff\":[\"Fun\"],\"Workplaces\":[\"Inventor.Folktails\"]}", out _); return rule.Takes(new Who("s", "n", "Inventor.Folktails", false)) && !rule.Takes(new Who("s", "n", null, false)); });
        Check("a rule for those without a job", () => { var rule = From("{\"Id\":\"a\",\"NeedsOff\":[\"Fun\"],\"NoJob\":true}", out _); return rule.Takes(new Who("s", "n", null, false)) && !rule.Takes(new Who("s", "n", "Inventor.Folktails", false)) && !rule.Takes(new Who("s", "n", null, true)); });
        Check("a rule may only set hours, injuries or a title", () => new[] { "\"WorkShare\":0.8", "\"InjuryFactor\":0", "\"TitleLocKey\":\"x\"" }.All(line => From("{\"Id\":\"a\"," + line + "}", out var problem) != null && problem == null));
        Check("mistakes in rules are named", () => new[]
            {
                "{\"Id\":\"a\",\"WorkShare\":1.2}", "{\"Id\":\"a\",\"InjuryFactor\":-1}", "{\"Id\":\"a\",\"InjuryFactor\":2,\"NoJob\":true,\"Age\":\"Kit\"}", "{\"Id\":\"a\",\"InjuryFactor\":2,\"NoJob\":true,\"Workplaces\":[\"b\"]}",
                "{\"NeedsOff\":[\"Fun\"]}", "{\"Id\":\"a\"}", "{\"Id\":\"a\",\"Habit\":{\"Place\":\"Never\",\"Animation\":\"x\",\"Hours\":1,\"EveryHours\":2}}",
                "{\"Id\":\"a\",\"Habit\":{\"Place\":\"FreeTime\",\"Hours\":1,\"EveryHours\":2}}", "{\"Id\":\"a\",\"Habit\":{\"Place\":\"FreeTime\",\"Animation\":\"x\",\"EveryHours\":2}}",
                "{\"Id\":\"a\",\"Habit\":{\"Place\":\"FreeTime\",\"Animation\":\"x\",\"Hours\":3,\"EveryHours\":2}}"
            }
            .All(json => { var rule = From(json, out var problem); Console.WriteLine("      " + problem); return rule == null && problem != null; }));
        Check("the sample's animations for looking around exist", () => Clips("Characters/Beaver/BeaverAdult.blueprint.json").Contains("BeaverAdult_idle_watching") && Clips("Characters/Beaver/BeaverChild.blueprint.json").Contains("BeaverChild_idle_watching"));
    }

    private void Families()
    {
        var book = new FamilyBook(null);
        _ = new Town(book, null, null, null, null, null, null, null, null, null, null, null, null, null);
        Person Add(string id, int born, string[] parents = null, string[] carers = null, int died = 0)
        {
            var person = new Person { Id = id, Name = "Name of " + id, Origin = parents == null ? Family.Founder : Family.Home, BornDay = born, DiedDay = died, Parents = parents ?? new string[0], Carers = carers ?? new string[0] };
            book.Add(person);
            return person;
        }

        // Two founders have two children; each has a child with a newcomer.
        var (gran, gramps) = (Add("gran", 1, died: 40), Add("gramps", 1));
        var (mum, uncle) = (Add("mum", 10, new[] { "gran", "gramps" }), Add("uncle", 12, new[] { "gran", "gramps" }));
        var (dad, aunt) = (Add("dad", 9), Add("aunt", 9));
        var (me, cousin) = (Add("me", 25, new[] { "mum", "dad" }), Add("cousin", 26, new[] { "uncle", "aunt" }));
        var pod = Add("pod", 30, new string[0], new[] { "me" });
        string Ids(IEnumerable<Person> people) => string.Join(",", people.Select(person => person.Id));
        Check("relations", () => string.Join(",", new[] { mum, gran, uncle, cousin, me, dad, aunt, pod }.Select(other => Family.Relation(me, other) ?? "-")) == "Parent,Grandparent,AuntOrUncle,Cousin,-,Parent,-,-"
            && string.Join(",", new[] { (mum, me), (gran, me), (uncle, me), (mum, uncle), (mum, dad) }.Select(pair => Family.Relation(pair.Item1, pair.Item2))) == "Child,Grandchild,NieceOrNephew,Sibling,Partner");
        Check("parents, children, brothers and sisters", () => Ids(Family.Parents(me)) == "mum,dad" && Ids(Family.Children(gran)) == "mum,uncle" && Ids(Family.Siblings(mum)) == "uncle" && Family.Siblings(me).Count == 0);
        Check("ancestors and descendants", () => Ids(Family.Ancestors(me)) == "mum,dad,gran,gramps" && Ids(Family.Ancestors(me, 1)) == "mum,dad" && Ids(Family.Descendants(gran)) == "mum,uncle,me,cousin");
        Check("generations", () => Family.Generation(gran) == 1 && Family.Generation(mum) == 2 && Family.Generation(me) == 3 && Family.Generation(pod) == 1);
        Check("pods: who fed it", () => Ids(Family.Carers(pod)) == "me" && Ids(Family.Raised(me)) == "pod" && Family.Parents(pod).Count == 0);
        Check("a circle in a damaged book ends", () => { Add("x", 1, new[] { "y" }); Add("y", 1, new[] { "x" }); return Family.Generation(book.Find("x")) > 1 && Family.Ancestors(book.Find("x"), 99).Count == 1; });
        Check("a person survives saving", () =>
        {
            me.Name = "Tab\tand \\ and\nline";
            me.Kept["Mod.Key"] = "a\tb\\n";
            me.DiedAway = true;
            var back = Person.Read(me.ToText());
            return back.Name == me.Name && back.Kept["Mod.Key"] == me.Kept["Mod.Key"] && back.DiedAway && back.BornDay == 25 && Enumerable.SequenceEqual(back.Parents, me.Parents) && back.ToText() == me.ToText() && !me.ToText().Contains('\n');
        });
        Check("life story: one line a day of each kind, moves count, and nothing twice", () =>
        {
            var life = new LifeStory();
            var noted = new[] { life.Note("Home", "", "", 1), life.Note("Home", "Lodge", "a", 1), life.Note("Home", "Lodge", "a", 5), life.Note("Home", "", "", 7), life.Note("Home", "Lodge", "a", 7), life.Note("Job", "Farm", "f", 7), life.Note("Home", "", "", 9), life.Note("Home", "Lodge", "b", 9), life.Note("Job", "", "", 12) };
            return string.Join(",", noted.Select(one => one ? 1 : 0)) == "0,1,0,1,0,1,1,1,1" && string.Join(";", life.Events.Select(one => one.Day + one.Kind + one.Text + one.Place)) == "1HomeLodgea;7JobFarmf;9HomeLodgeb;12Job";
        });
        Check("life story: a beaver renamed on its first day keeps its first name, and typing mistakes of that day go", () =>
        {
            var life = new LifeStory();
            foreach (var name in new[] { "Alder", "Wilow", "Willow" }) life.Note(LifeEvent.Name, name, "", 3);
            return string.Join(",", life.Events.Select(one => one.Text)) == "Alder,Willow";
        });
        Check("life story: at most 24 lines, and names stay", () =>
        {
            var life = new LifeStory();
            life.Note(LifeEvent.Name, "First", "", 1);
            for (var day = 2; day < 90; day++) life.Note("Job", "Farm" + day, "f", day);
            return life.Events.Count == LifeStory.Most && life.Events[0].Text == "First" && life.Events.Last().Day == 89;
        });
        Check("story, pod and cause of death survive saving, and are no memories", () =>
        {
            var one = new Person { Id = "p", Pod = "1234abcd", DiedOf = "Hunger", DiedDay = 9 };
            one.Life.Note(LifeEvent.Name, "Tab\tand \\n back", "", 3);
            one.Life.Note(LifeEvent.Home, "Lodge.Folktails", "cafe0001", 0);
            one.Kept["Mod.Key"] = "x";
            var back = Person.Read(one.ToText());
            return back.Pod == one.Pod && back.DiedOf == "Hunger" && back.Story.Count == 2 && back.Story[0].Text == one.Story[0].Text && back.Story[1].Place == "cafe0001" && back.Kept.Single().Key == "Mod.Key" && back.ToText() == one.ToText();
        });
        Check("a line from 0.8 is read, and one without news is written as in 0.8", () =>
        {
            const string old = "id\tClover\tHome\tLodge.Folktails\t5\t11\t0\t0\ta,b\t\tMod.Key\tx";
            var back = Person.Read(old);
            return back.Story.Count == 0 && back.DiedOf == "" && back.Pod == "" && back.Parents.Count == 2 && back.ToText() == old;
        });
        Check("beavers from the same pod", () =>
        {
            foreach (var (id, from, day) in new[] { ("pod2", "aaaa", 5), ("pod1", "aaaa", 3), ("pod3", "bbbb", 3) }) book.Add(new Person { Id = id, Pod = from, BornDay = day, Origin = Family.Pod });
            var first = Family.Find("pod1");
            return Ids(Family.PodMates(first)) == "pod2" && Family.Relation(first, Family.Find("pod2")) == "PodMate" && Family.Relation(first, Family.Find("pod3")) == null && Family.PodMates(me).Count == 0 && Family.Siblings(first).Count == 0;
        });
        Check("broken lines are left out", () => new[] { "", "a", "\t\t\t\t\t\t\t\t\t" }.All(text => Person.Read(text) == null));
        Check("the book is shortened by the oldest dead", () =>
        {
            for (var i = 0; i < 20; i++) Add("d" + i, 1, new[] { "gran" }, died: 50 + i);
            book.Shorten(5, 2);
            return book.Find("gran") == null && book.Find("d14") == null && book.Find("d15") != null && book.Find("me") != null && Ids(book.ChildrenOf("gran")) == "mum,uncle,d15,d16,d17,d18,d19";
        });
        Check("those who died long ago lose their story, not their family", () =>
        {
            foreach (var one in new[] { "d18", "d19", "me" }) book.Find(one).Life.Note("Job", "Farm", "f", 3);
            book.Find("d17").Life.Note("Job", "Farm", "f", 3);
            book.Shorten(5, 2);
            return book.Find("d17").Story.Count == 0 && book.Find("d17").Parents.Count == 1 && book.Find("d18").Story.Count == 1 && book.Find("me").Story.Count == 1;
        });
        Check("a big book is quick", () =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 6000; i++) Add("n" + i, i, i < 100 ? null : new[] { "n" + (i - 100), "n" + (i - 99) });
            var added = clock.Elapsed.TotalMilliseconds;
            var size = book.People.Sum(person => person.ToText().Length) / 1024;
            clock.Restart();
            var generation = Family.Generation(book.Find("n5999"));
            Console.WriteLine($"      6000 people: added in {added:0} ms, {size} KB of text, generation {generation} found in {clock.Elapsed.TotalMilliseconds:0.0} ms");
            return generation == 61 && clock.ElapsedMilliseconds < 200;
        });
        Check("size of a long game: 1000 alive with full stories, 5000 dead", () =>
        {
            var big = new FamilyBook(null);
            for (var i = 0; i < 6000; i++)
            {
                var one = new Person { Id = new Guid(i, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10).ToString("N"), Name = "Clover", Origin = "Home", BirthPlace = "Lodge.Folktails", BornDay = i / 10, DiedDay = i < 5000 ? i / 10 + 60 : 0, Parents = new[] { new string('a', 32), new string('b', 32) } };
                for (var line = 0; line < 30; line++) one.Life.Note(line % 2 == 0 ? "Job" : "Home", line % 2 == 0 ? "GathererFlag.Folktails" + line : "MiniLodge.Folktails", (i * 100 + line).ToString("x8"), line);
                big.Add(one);
            }

            big.Shorten(FamilyBook.MostDead, FamilyBook.MostStories);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var all = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", big.People.Select(person => person.ToText())));
            var took = clock.Elapsed.TotalMilliseconds;
            using var packed = new MemoryStream();
            using (var zip = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionLevel.Optimal, true)) zip.Write(all);
            Console.WriteLine($"      {all.Length / 1048576f:0.0} MB of text written in {took:0} ms, {packed.Length / 1048576f:0.0} MB packed, longest line {big.People.Max(person => person.ToText().Length)}");
            return all.Length < 4 << 20 && took < 500;
        });
        Check("a town that closes takes everything along", () => { Memory.Keep("k"); Life.Appeared += _ => { }; Town.Current.Unload(); return Town.Current == null && !Memory.KeptKeys.Any() && typeof(Life).GetField("Appeared", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) == null; });
    }

    private void Order()
    {
        var (work, needs, wander, die) = (typeof(Timberborn.WorkSystem.WorkerRootBehavior), typeof(Timberborn.NeedBehaviorSystem.NeederRootBehavior), typeof(Timberborn.Wandering.WanderRootBehavior), typeof(Timberborn.DeathSystem.DieRootBehavior));
        string Put(params Type[] stock)
        {
            var turns = stock.ToList();
            // Whichever is added first.
            foreach (var (place, type) in new[] { (Habits.AfterWork, typeof(BeaverKitAfterWork)), (Habits.FreeTime, typeof(BeaverKitFreeTime)), (Habits.BeforeWork, typeof(BeaverKitBeforeWork)) }) turns.Insert(HabitOrder.PlaceFor(place, turns), type);
            return string.Join(",", turns.Select(turn => turn.Name.Replace("RootBehavior", "").Replace("BeaverKit", "")));
        }

        Check("habits of adults", () => Put(die, work, needs, wander) == "Die,BeforeWork,Worker,AfterWork,Needer,FreeTime,Wander");
        Check("habits of kits", () => Put(die, needs, wander) == "Die,BeforeWork,AfterWork,Needer,FreeTime,Wander");
        Check("habits of bots", () => Put(die, needs, work, wander) == "Die,Needer,BeforeWork,Worker,AfterWork,FreeTime,Wander");
        Check("one that fails goes off alone", () =>
        {
            var bad = new Habit("bad", Habits.FreeTime, null, _ => throw new Exception("on purpose"), 0, 0, false);
            var good = new Habit("good", Habits.FreeTime, null, _ => Timberborn.BehaviorSystem.Decision.ReleaseNextTick(), 0, 0, false);
            return bad.Act(null).ShouldReleaseNow && bad.Broken && !good.Act(null).ShouldReleaseNow && !good.Broken;
        });
    }

    private void Numbers()
    {
        bool Near(float one, float other) => Math.Abs(one - other) < 1e-5f;
        Check("bonuses add up, and a scale counts for all", () => Near(BonusMath.Ours(1.6f, .2f, 1f), .2f) && Near(1.6f + BonusMath.Ours(1.6f, 0f, 1.25f), 2f) && Near(1.5f + BonusMath.Ours(1.5f, .5f, .5f), 1f));
        Check("half of a shift that ends at 16", () => Near(Town.PartOfShift(8, 16, 16), .5f) && Town.PartOfShift(20, 16, 16) > 1 && Town.PartOfShift(3, 0, 0) == 1);
        Check("own hours: free time wins, the smallest share counts", () =>
        {
            Work.OwnTime Own(bool[] working, params float[] shares) => new Work.OwnTime(working, shares);
            var none = Array.Empty<bool>();
            return Own(none, .8f).Works(true, () => .79f) && !Own(none, .8f).Works(true, () => .8f) && !Own(none, .9f, .5f).Works(true, () => .6f) && !Own(none, .8f).Works(false, () => .1f)
                && !Own(new[] { true, false }).Works(true, () => 0) && Own(new[] { true }).Works(false, () => 2) && !Own(new[] { true }, .8f).Works(false, () => 2);
        });
        using (var zip = System.IO.Compression.ZipFile.OpenRead(_stock))
        {
            string[] Clips(string file)
            {
                using var reader = new StreamReader(zip.GetEntry("Characters/" + file + ".blueprint.json").Open());
                return JObject.Parse(reader.ReadToEnd())["TimbermeshAnimatorControllerSpec"]["AnimatorStates"].Select(one => (string)one["AnimationName"]).Distinct().ToArray();
            }

            foreach (var (file, wanted) in new[]
            {
                ("Beaver/BeaverChild", "walk_log=walk cut_flipped=idle sleeping=sleeping swimming_box=swimming death=death run_up=run_up idle_tapping_tail=idle"),
                ("Bot/Bot.IronTeeth", "walk_log=walk cut_flipped=cut sleeping=sitting swimming=swim floating=swim_idle dying=death working=work dancing=idle Zipline_dead=idle walk_infected=walk")
            })
            {
                var have = Clips(file);
                Check("clips for " + file, () => wanted.Split(' ').Select(one => one.Split('=')).All(one =>
                {
                    var got = ClipNames.Best("BeaverAdult_" + one[0], have);
                    if (got.EndsWith("_" + one[1]) && got.Substring(got.IndexOf('_') + 1) == one[1]) return true;
                    Console.WriteLine($"      {one[0]} gives {got}");
                    return false;
                }));
            }
        }

        Check("a model with other names, and one with a single clip", () => ClipNames.Best("BeaverAdult_walk", new[] { "Mouse_Walk" }) == "Mouse_Walk" && ClipNames.Best("CharacterControlAnimation", new[] { "spin" }) == "spin");
        Check("the game's hidden bonus value is found", () =>
        {
            var hidden = typeof(KitBeaver).GetNestedType("RawBonus", BindingFlags.NonPublic);
            var bonus = typeof(Timberborn.BonusSystem.BonusManager).GetNestedType("Bonus", BindingFlags.NonPublic);
            var manager = new Timberborn.BonusSystem.BonusManager(null);
            var all = (System.Collections.IDictionary)typeof(Timberborn.BonusSystem.BonusManager).GetField("_bonuses", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            all["WorkingSpeed"] = Activator.CreateInstance(bonus, 7f, 0f, 2f);
            return (float)hidden.GetMethod("Of", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { manager, "WorkingSpeed" }) == 7f;
        });
    }

    /// <summary>Everything of the game's own that is not public: found, and really changed by Harmony.</summary>
    private void Hooks()
    {
        foreach (var name in new[] { "KitBeaver", "HabitList", "Moves", "Births", "Work", "BodyShop+Clips" })
        {
            Check("hidden parts for " + name, () => { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Looks).Assembly.GetType("BeaverKit." + name, true).TypeHandle); return true; });
        }

        Check("photos: the game's panel asks for a beaver's and a bot's picture where we expect it", () =>
        {
            var badges = typeof(KitBeaver).Assembly.GetType("BeaverKit.Photos", true).GetNestedType("Badges", BindingFlags.NonPublic);
            return badges.GetNestedTypes(BindingFlags.NonPublic).Where(one => one.GetMethod("TargetMethod", BindingFlags.Static | BindingFlags.NonPublic) != null).Count(one => one.GetMethod("TargetMethod", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null) != null) == 2;
        });
        Check("photos: both drawings are in the DLL, whole and as large as the photo is drawn", () => new[] { "PhotoBack", "PhotoEdge" }.All(name =>
        {
            using var file = typeof(KitBeaver).Assembly.GetManifestResourceStream(name + ".png");
            var bytes = new byte[file.Length];
            var read = file.Read(bytes, 0, bytes.Length);
            return read == bytes.Length && bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G' && bytes[18] * 256 + bytes[19] == 256 && bytes[22] * 256 + bytes[23] == 256 && bytes[^8] == 'I' && bytes[^7] == 'E';
        }));
        Check("folding needs: the game's panel has all parts, and the choice is kept", () =>
        {
            var folds = typeof(KitBeaver).Assembly.GetType("BeaverKit.NeedFolds", true);
            var views = folds.GetNestedType("Views", BindingFlags.NonPublic);
            var found = views.GetNestedTypes(BindingFlags.NonPublic).Select(one => one.GetMethod("TargetMethod", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null)).ToList();
            var kept = folds.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { "BasicNeeds||*|Nutrition" });
            return found.Count == 3 && found.All(one => one != null) && (string)folds.GetMethod("Write", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new[] { kept }) == "*|BasicNeeds|Nutrition";
        });
        Check("the clips of a body are listed from the game's own kind of list", () =>
        {
            var hidden = typeof(KitBeaver).Assembly.GetType("BeaverKit.MadeClip", true).GetNestedType("Hidden", BindingFlags.NonPublic);
            var list = Type.GetType("Timberborn.TimbermeshAnimations.VertexAnimationUpdater, Timberborn.TimbermeshAnimations", true).GetField("_animationsMap", BindingFlags.Instance | BindingFlags.NonPublic).FieldType;
            var clips = (System.Collections.IDictionary)Activator.CreateInstance(list);
            clips["one"] = null;
            clips["two"] = null;
            var names = ((System.Collections.IEnumerable)hidden.GetMethod("Entered", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { clips })).Cast<(string Name, object Clip)>().Select(one => one.Name);
            return names.SequenceEqual(new[] { "one", "two" });
        });
        Check("bots: the game's workshop for them is found", () => Type.GetType("Timberborn.BotUpkeep.BotManufactory, Timberborn.BotsUpkeep", true).GetMethod("OnProductionFinished", BindingFlags.Instance | BindingFlags.NonPublic) != null);
        Check("needs from mods: food that the difficulty has changed is still the game's", () =>
        {
            var sources = new BlueprintSourceService();
            NeedSpec Need(string id, string source)
            {
                var need = new NeedSpec { Id = id, CharacterType = "Beaver" };
                sources.Add(need.Blueprint, (BlueprintFileBundle)Activator.CreateInstance(typeof(BlueprintFileBundle), BindingFlags.NonPublic | BindingFlags.Instance, null,
                    new object[] { id, id, ImmutableArray.Create("{}"), ImmutableArray.Create(source) }, null));
                return need;
            }

            var files = new[] { Need("Hunger", null), Need("Social", null), Need("ModFood", "Some mod"), Need("ModFun", "Some mod") };
            // The game does this for hunger, thirst and all food.
            var inPlay = new List<NeedSpec> { files[0] with { DailyDelta = -1f }, files[1], files[2] with { DailyDelta = -1f }, files[3] };
            var town = (Town)RuntimeHelpers.GetUninitializedObject(typeof(Town));
            var needs = RuntimeHelpers.GetUninitializedObject(typeof(FactionNeedService));
            void Set(object of, string field, object value) => of.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(of, value);
            Set(needs, "_needs", inPlay);
            Set(town, "FactionNeeds", needs);
            Set(town, "Sources", sources);
            Set(town, "_specs", SpecsOf.Make(files));
            Set(town, "_gameSource", "");
            var current = typeof(Town).GetProperty("Current", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            var before = current.GetValue(null);
            current.SetValue(null, town);
            try
            {
                return string.Join(",", Needs.FromMods().Select(need => need.Key + "=" + need.Value).OrderBy(text => text, StringComparer.Ordinal)) == "ModFood=Some mod,ModFun=Some mod" && Needs.Source("Hunger") == "" && Needs.Source("ModFood") == "Some mod";
            }
            finally
            {
                current.SetValue(null, before);
            }
        });
        Check("cause of death: the need's sentence is where it is looked for", () => typeof(Timberborn.MortalSystem.LethalNeedSpec).GetProperties().Any(one => one.Name == "DeathMessage"));
        Check("the stock rucksack hangs on the back of adults and bots, and all have a head and a back", () =>
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(_stock);
            return new[] { "Beaver/BeaverAdult", "Bot/Bot.Folktails", "Bot/Bot.IronTeeth" }.All(file =>
            {
                using var reader = new StreamReader(zip.GetEntry("Characters/" + file + ".blueprint.json").Open());
                var all = JObject.Parse(reader.ReadToEnd())["TemplateAttachmentsSpec"]["Attachments"].ToList();
                return all.Any(one => (string)one["AttachmentId"] == "GathererBackpack" && (string)one["Parent"] == "#Backpack") && all.Any(one => (string)one["Parent"] == "#Head");
            });
        });
        Check("texts: English and Spanish have the same, and every shared part has a word", () =>
        {
            HashSet<string> Keys(string language) => File.ReadAllLines(Path.Combine(_built, "BeaverKit", "Localizations", language + ".csv")).Skip(1).Where(line => line != "").Select(line => line.Split(',')[0]).ToHashSet();
            var (english, spanish) = (Keys("enUS"), Keys("esES"));
            return english.SetEquals(spanish) && new[] { Looks.Fur, Looks.Dye, Looks.Bodies, Looks.Hats, Looks.Back, Looks.Portraits, "Title", "Closed", "None", "Clash", "Needs" }.All(part => english.Contains("BeaverKit.Sharing." + part));
        });
        // The pose itself is looked at in the game; the body is the game's, so it is not part of these tests.
        Check("pulling: the hidden parts are found, and the walk of adults gets one more state that comes first", () =>
        {
            var hidden = new PullClip.Hidden();
            var type = Type.GetType("Timberborn.TimbermeshAnimations.TimbermeshAnimatorControllerSpec, Timberborn.TimbermeshAnimations", true);
            using var zip = System.IO.Compression.ZipFile.OpenRead(_stock);
            using var reader = new StreamReader(zip.GetEntry("Characters/Beaver/BeaverAdult.blueprint.json").Open());
            var json = new SerializedObjectReaderWriter(new JsonMerger()).ReadJson(reader.ReadToEnd());
            var spec = Deserialize(new BasicDeserializer(null), json.Get<SerializedObject>("TimbermeshAnimatorControllerSpec"), type);
            dynamic Of(object from, string name) => HarmonyLib.AccessTools.Property(from.GetType(), name).GetValue(from);
            object[] States(object from) => ((System.Collections.IEnumerable)Of(from, "AnimatorStates")).Cast<object>().ToArray();
            string Text(object state) => Of(state, "AnimationName") + ": " + string.Join(", ", ((System.Collections.IEnumerable)Of(state, "Conditions")).Cast<object>().Select(one => (Of(one, "MustBeTrue") ? "" : "not ") + Of(one, "ParameterName")));
            var longer = hidden.WithState(spec, "BeaverAdult_walk", PullClip.ClipName, PullClip.Parameter, false, null, (PullClip.Parameter, true), ("Walking", true), ("Swimming", false));
            var (before, after) = (States(spec), States(longer));
            Console.WriteLine("      " + Text(after[^1]) + ", speed " + Of(after[^1], "SpeedModifier") + ", " + before.Length + " states before");
            return after.Length == before.Length + 1 && before.SequenceEqual(after.Take(before.Length)) && Text(after[^1]) == "BeaverAdult_pull_cart: PullingCart, Walking, not Swimming"
                && ((IEnumerable<string>)Of(longer, "BoolParameters")).Contains("PullingCart") && !((IEnumerable<string>)Of(spec, "BoolParameters")).Contains("PullingCart");
        });
        Check("pulling: another body than the game's is refused and stays as it is", () =>
        {
            var rest = Enumerable.Range(0, 300).Select(one => new System.Numerics.Vector3(one % 7 * .05f - .15f, one % 11 * .05f, 0)).ToArray();
            var moved = new System.Numerics.Vector3[600];
            var turned = Enumerable.Repeat(System.Numerics.Quaternion.Identity, 600).ToArray();
            return !PullPose.Bend(rest, turned.Take(300).ToArray(), moved, turned) && moved.All(one => one == default) && !PullPose.Bend(rest, turned, moved, turned);
        });
        Check("actions: every one is made from a clip of the game that its adults and kits have, and its state comes first", () =>
        {
            var hidden = new MadeClip.Hidden();
            var type = Type.GetType("Timberborn.TimbermeshAnimations.TimbermeshAnimatorControllerSpec, Timberborn.TimbermeshAnimations", true);
            using var zip = System.IO.Compression.ZipFile.OpenRead(_stock);
            foreach (var body in new[] { "BeaverAdult", "BeaverChild" })
            {
                using var reader = new StreamReader(zip.GetEntry($"Characters/Beaver/{body}.blueprint.json").Open());
                var json = new SerializedObjectReaderWriter(new JsonMerger()).ReadJson(reader.ReadToEnd());
                var spec = Deserialize(new BasicDeserializer(null), json.Get<SerializedObject>("TimbermeshAnimatorControllerSpec"), type);
                var count = 0;
                foreach (var pose in ActionPose.All)
                {
                    // One after the other on the same beaver, as when it goes from the bath to the sauna.
                    spec = hidden.WithState(spec, body + "_" + pose.Stock, body + "_new", "Ours" + pose.Name, false, null, ("Ours" + pose.Name, true));
                    count++;
                    dynamic Of(object from, string name) => HarmonyLib.AccessTools.Property(from.GetType(), name).GetValue(from);
                    var last = ((System.Collections.IEnumerable)Of(spec, "AnimatorStates")).Cast<object>().Last();
                    var when = ((System.Collections.IEnumerable)Of(last, "Conditions")).Cast<object>().Single();
                    if (Of(last, "AnimationName") != body + "_new" || Of(when, "ParameterName") != "Ours" + pose.Name || !Of(when, "MustBeTrue") || !Of(last, "Looped") || Of(last, "Speed") != 1f) return false;
                    if (!((IEnumerable<string>)Of(spec, "BoolParameters")).Contains(pose.StockSwitch)) return false;
                }

                if (count != 5) return false;
            }

            return true;
        });
        Check("actions: another body than the game's is refused", () =>
        {
            var rest = Enumerable.Range(0, 300).Select(one => new System.Numerics.Vector3(one % 7 * .05f - .15f, one % 11 * .05f, 0)).ToArray();
            var turned = Enumerable.Repeat(System.Numerics.Quaternion.Identity, 600).ToArray();
            return ActionPose.All.All(pose => pose.Make(rest, turned.Take(300).ToArray(), new System.Numerics.Vector3[600], turned) == null);
        });
        Check("actions: the game's clip runs a whole number of times", () => ActionPose.All.All(pose => new[] { 35, 60, 149 }.All(stock =>
            pose.Between(0, stock, 1f) == (0, 1, 0f) && Enumerable.Range(0, pose.Frames).All(frame => pose.Between(frame, stock, 1f) is var (one, two, part) && one < stock && two == (one + 1) % stock && part >= 0f && part < 1f)
            && pose.Between(pose.Frames - 1, stock, 1f).First >= stock - 1 - (int)Math.Ceiling(2f * stock / pose.Frames) - 1)));
        Check("actions: files", () =>
        {
ActionRule From(string json, out string problem) => ActionRule.From(Parse<BeaverActionSpec>(json), Find, out problem);
            var both = From("{\"Id\":\"a\",\"Buildings\":[\"Gym\"],\"Slot\":\"Scratch\",\"Action\":\"Claw\"}", out var none);
            var one = From("{\"Id\":\"a\",\"Buildings\":[\"Gym.Folktails\"],\"Action\":\"Eat\"}", out _);
            From("{\"Id\":\"a\",\"Buildings\":[\"Gym\"],\"Action\":\"Fly\"}", out var unknown);
            From("{\"Id\":\"a\",\"Action\":\"Eat\"}", out var nowhere);
            From("{\"Buildings\":[\"Gym\"],\"Action\":\"Eat\"}", out var noId);
            var stays = From("{\"Id\":\"a\",\"Buildings\":[\"Stall\"],\"Action\":\"Eat\",\"Stay\":0.2}", out _);
            From("{\"Id\":\"a\",\"Buildings\":[\"Stall\"],\"Action\":\"Eat\",\"Stay\":3}", out var tooLong);
            if (stays.Stay != .2f || both.Stay != 0f || tooLong == null) return false;
            return none == null && both.IsFor("Gym.Folktails") && both.IsFor("Gym.IronTeeth") && both.IsFor("Gym") && !both.IsFor("GymLarge.Folktails") && both.IsForSlot("#Slot#Scratch_2") && !both.IsForSlot("#Slot#Seat_0")
                && one.IsFor("Gym.Folktails") && !one.IsFor("Gym.IronTeeth") && one.IsForSlot("#Slot#Seat_0") && unknown.Contains("Claw, Bathe, Wallow, Sweat, Eat") && both.Takes(false, false, .99f) && !both.Takes(false, true, 0f) && nowhere != null && noId != null;
        });
        Check("poses: a file with every line is read by the game's own reader", () =>
        {
            var pose = FilePose.From(Parse<BeaverPoseSpec>(FullPose), out var problem);
            var spec = Parse<BeaverPoseSpec>(FullPose);
            return problem == null && pose.Id == "M.Full" && pose.Adults && !pose.Kits && !pose.Bots && pose.Repeats && !pose.Walking && pose.Seconds == 2f && pose.Things.Length == 1 && pose.Things[0].Model == "A/B" && pose.Things[0].Scale == .5f
                && spec.Keys[1].RightHand.On == "Mouth" && spec.Keys[1].RightHand.ShakeY == .02f && spec.Keys[1].LeftFoot.Swing == .5f && spec.Keys[1].RightFoot.Swing == null && spec.Keys[1].Head.Nod == 5f && spec.Keys[1].Body.Roll == 3f && spec.Keys[1].Tail.Up == 9f && spec.Keys[1].Move.Y == .1f && spec.Keys[0].Head == null;
        });
        Check("poses: what can't be is refused with a reason", () =>
        {
            foreach (var (was, now, word) in new[]
            {
                ("\"M.Full\"", "\"\"", "Id"), ("\"M.Full\"", "\"Eat\"", "own poses"), ("\"Adult\"", "\"Old\"", "Age"), ("\"Sitting\"", "\"Flying\"", "From"), ("\"Seconds\":2", "\"Seconds\":20", "Seconds"), ("\"Shakes\":8", "\"Shakes\":80", "Shakes"),
                ("\"Shakes\":8", "\"Shakes\":0", "Shake"), ("\"At\":0.5", "\"At\":1.5", "At"), ("\"At\":0.5", "\"At\":0", "At"), ("\"Mouth\"", "\"Ear\"", "On"), ("\"X\":0.1", "\"X\":7", "X, Y and Z"), ("\"Nod\":5", "\"Nod\":500", "turn"), ("\"Swing\":0.5", "\"Swing\":5", "Swing"),
                ("\"A/B\"", "\"\"", "Model"), ("\"RightHand\",\"Scale\"", "\"Knee\",\"Scale\"", "thing"), ("\"Scale\":0.5", "\"Scale\":-1", "Scale")
            })
            {
                if (!FullPose.Contains(was)) throw new Exception(was);
                if (FilePose.From(Parse<BeaverPoseSpec>(FullPose.Replace(was, now)), out var problem) != null || !problem.Contains(word)) throw new Exception(now + ": " + problem);
            }

            return true;
        });
        Check("poses: every kind of body has the clips they start from, and walking keeps the pace of the feet", () =>
        {
            var hidden = new MadeClip.Hidden();
            var type = Type.GetType("Timberborn.TimbermeshAnimations.TimbermeshAnimatorControllerSpec, Timberborn.TimbermeshAnimations", true);
            using var zip = System.IO.Compression.ZipFile.OpenRead(_stock);
            dynamic Of(object from, string name) => HarmonyLib.AccessTools.Property(from.GetType(), name).GetValue(from);
            foreach (var (file, body) in new[] { ("Beaver/BeaverAdult", "BeaverAdult"), ("Beaver/BeaverChild", "BeaverChild"), ("Bot/Bot.Folktails", "Bot"), ("Bot/Bot.IronTeeth", "Bot") })
            {
                using var reader = new StreamReader(zip.GetEntry($"Characters/{file}.blueprint.json").Open());
                var spec = Deserialize(new BasicDeserializer(null), new SerializedObjectReaderWriter(new JsonMerger()).ReadJson(reader.ReadToEnd()).Get<SerializedObject>("TimbermeshAnimatorControllerSpec"), type);
                foreach (var from in new[] { "idle", "sitting", "floating", "run", "walk" })
                {
                    var walking = from is "run" or "walk";
                    var clip = new ActionClip(body, from, new ActionPose("P" + from, from, "", 48, null, true), null);
                    var stock = body + "_" + (body == "Bot" && from == "floating" ? "swim_idle" : from);
                    var speed = hidden.SpeedOf(spec, stock);
                    spec = hidden.WithState(spec, stock, clip.Name, clip.Switch, walking, (2f, walking), (clip.Switch, true));
                    var last = ((System.Collections.IEnumerable)Of(spec, "AnimatorStates")).Cast<object>().Last();
                    var when = string.Join(", ", ((System.Collections.IEnumerable)Of(last, "Conditions")).Cast<object>().Select(one => (Of(one, "MustBeTrue") ? "" : "not ") + Of(one, "ParameterName")));
                    if (walking) Console.WriteLine($"      {file} {from} {speed}: {when}");
                    if (Of(last, "Speed") != 2f || Of(last, "Looped") != walking || !when.Contains(clip.Switch) || walking && !when.Contains("Walking")) return false;
                }
            }

            // Two seconds of a run of 12 frames at half its speed are two steps; ours then takes as long as those.
            var pose = new ActionPose("a", "run", "", 48, null, true);
            return pose.Rounds(12, .5f) == 2 && Math.Abs(pose.StepSpeed(12, .5f) - 1f) < .0001f && pose.Rounds(24, 1.2f) == 2 && Math.Abs(pose.StepSpeed(24, 1.2f) - 1.2f) < .0001f;
        });
        Check("moments: a file is read, and who it is for", () =>
        {
            MomentRule From(string json, out string problem) => MomentRule.From(Parse<BeaverMomentSpec>(json), "Folktails", Find, out problem);
            var wave = From("{\"Id\":\"m\",\"Pose\":\"M.Walk\",\"When\":\"MeetsSomebody\",\"Chance\":0.3,\"EveryHours\":6,\"Age\":\"Adult\"}", out var none);
            var thirsty = From("{\"Id\":\"m\",\"Pose\":\"M.Walk\",\"When\":\"NeedIsLow\",\"Need\":\"Thirst\"}", out _);
            var claps = From("{\"Id\":\"m\",\"Animation\":\"Clapping\",\"Seconds\":2,\"When\":\"NearBuilding\",\"Buildings\":[\"DanceHall\"],\"Within\":4,\"Age\":\"Kit\"}", out _);
            var other = From("{\"Id\":\"m\",\"Pose\":\"M.Walk\",\"When\":\"Walks\",\"Factions\":[\"IronTeeth\"]}", out var notHere);
            var adult = new Who("1", "Ana", "Forester.Folktails", false);
            return none == null && wave.EveryHours == 6f && wave.IsLucky(.29f) && !wave.IsLucky(.31f) && wave.IsForNow(adult) && !wave.IsForNow(new Who("1", "Ana", null, true)) && !wave.IsState && !wave.AlsoInNeed
                && thirsty.IsState && thirsty.AlsoInNeed && thirsty.Need == "Thirst" && claps.Within == 4f && claps.IsForBuilding("DanceHall.Folktails") && !claps.IsForBuilding("DanceHallBig.Folktails") && claps.Motion.Seconds == 2f && other == null && notHere == null;
        });
        Check("moments: what can't be is refused with a reason", () =>
        {
            foreach (var (json, word) in new[]
            {
                ("\"Pose\":\"M.Walk\",\"When\":\"Walks\"", "Id"), ("\"Id\":\"m\",\"Pose\":\"M.Walk\",\"When\":\"Sometimes\"", "When"), ("\"Id\":\"m\",\"Pose\":\"M.None\",\"When\":\"Walks\"", "no pose"), ("\"Id\":\"m\",\"When\":\"Walks\"", "no pose"),
                ("\"Id\":\"m\",\"Pose\":\"M.Stand\",\"When\":\"MeetsSomebody\"", "Walking"), ("\"Id\":\"m\",\"Pose\":\"M.Long\",\"When\":\"WakesUp\"", "seconds"), ("\"Id\":\"m\",\"Pose\":\"M.Walk\",\"When\":\"WakesUp\"", "can't"),
                ("\"Id\":\"m\",\"Pose\":\"M.Walk\",\"When\":\"NeedIsLow\"", "Need"), ("\"Id\":\"m\",\"Pose\":\"M.Walk\",\"When\":\"Walks\",\"Need\":\"Thirst\"", "Need"), ("\"Id\":\"m\",\"Pose\":\"M.Stand\",\"When\":\"NearBuilding\"", "Buildings"),
                ("\"Id\":\"m\",\"Pose\":\"M.Stand\",\"When\":\"WonderStarts\",\"Buildings\":[\"A\"]", "Buildings"), ("\"Id\":\"m\",\"Pose\":\"M.Stand\",\"When\":\"Firework\",\"Within\":0", "Within"), ("\"Id\":\"m\",\"Pose\":\"M.Stand\",\"When\":\"Firework\",\"Chance\":2", "Chance"),
                ("\"Id\":\"m\",\"Pose\":\"M.Stand\",\"When\":\"Firework\",\"EveryHours\":-1", "EveryHours"), ("\"Id\":\"m\",\"Animation\":\"Clapping\",\"When\":\"Firework\"", "Seconds"), ("\"Id\":\"m\",\"Pose\":\"M.Stand\",\"Animation\":\"Clapping\",\"Seconds\":1,\"When\":\"Firework\"", "both"), ("\"Id\":\"m\",\"Pose\":\"M.Stand\",\"When\":\"Firework\",\"Age\":\"Old\"", "Age")
            })
            {
                if (MomentRule.From(Parse<BeaverMomentSpec>("{" + json + "}"), "Folktails", Find, out var problem) != null || problem?.Contains(word) != true) throw new Exception(json + ": " + problem);
            }

            return true;
        });
        Check("poses and moments: the sample files are good, and so are those in the guide", () =>
        {
            var guide = File.ReadAllText(Path.Combine(_built, "BeaverKit", "docs", "POSES.md"));
            var made = guide.Split("```json").Skip(1).Select(part => part.Split("```")[0]).Where(part => part.TrimStart().StartsWith("{")).ToList();
            var files = new[] { "BeaverPoses", "BeaverMoments" }.SelectMany(folder => Directory.GetFiles(Path.Combine(_built, "BeaverKitSample", folder))).Select(File.ReadAllText).Concat(made).Select(JObject.Parse).ToList();
            var poses = files.Where(file => file["BeaverPoseSpec"] != null).Select(file => FilePose.From(Parse<BeaverPoseSpec>(file["BeaverPoseSpec"].ToString()), out var problem) ?? throw new Exception(problem)).ToDictionary(pose => pose.Id);
            var moments = files.Where(file => file["BeaverMomentSpec"] != null).Select(file => MomentRule.From(Parse<BeaverMomentSpec>(file["BeaverMomentSpec"].ToString()), "Folktails", id => new PoseMotion(poses[id]), out var problem) ?? throw new Exception(problem)).ToList();
            return poses.Count == 2 && moments.Count == 2 && MomentRule.Whens.All(when => guide.Contains("`" + when + "`"));
        });
        Check("moments: hidden by a mod's own setting, and shown again", () =>
        {
            var rule = MomentRule.From(Parse<BeaverMomentSpec>("{\"Id\":\"My.m\",\"Pose\":\"M.Walk\",\"When\":\"Walks\"}"), "Folktails", Find, out _);
            var who = new Who("1", "Ana", null, false);
            Poses.SetShown("My.", false);
            var before = rule.IsForNow(who);
            rule.SeeIfHidden();
            var late = MomentRule.From(Parse<BeaverMomentSpec>("{\"Id\":\"My.n\",\"Pose\":\"M.Walk\",\"When\":\"Walks\"}"), "Folktails", Find, out _);
            var hidden = !rule.IsForNow(who) && !late.IsForNow(who);
            Poses.SetShown("My.", true);
            rule.SeeIfHidden();
            return before && hidden && rule.IsForNow(who);
        });
        Check("meetings: nobody is missed who is near now, and few others are looked at", () =>
        {
            var luck = new Random(7);
            var (near, asked, all) = (0, 0, 0);
            for (var round = 0; round < 200; round++)
            {
                var places = new Crossings();
                var age = (float)luck.NextDouble() * .35f;
                var now = new List<(float X, float Y, float Z)>();
                for (var i = 0; i < 300; i++)
                {
                    var (x, y, z) = ((float)luck.NextDouble() * 60f, (float)luck.NextDouble() * 4f, (float)luck.NextDouble() * 60f);
                    var (turn, far) = (luck.NextDouble() * 2 * Math.PI, age * Crossings.Fastest * (float)luck.NextDouble());
                    now.Add((x, y, z));
                    places.Add(x + far * (float)Math.Cos(turn), y, z + far * (float)Math.Sin(turn));
                }

                var me = now[luck.Next(now.Count)];
                var found = new HashSet<int>();
                for (var at = -1; (at = places.Next(at + 1, me.X, me.Y, me.Z, 1.6f, age)) >= 0;) found.Add(at);
                for (var i = 0; i < now.Count; i++)
                {
                    var (a, b, c) = (now[i].X - me.X, now[i].Y - me.Y, now[i].Z - me.Z);
                    if (a * a + b * b + c * c > 1.6f * 1.6f) continue;
                    near++;
                    if (!found.Contains(i)) return false;
                }

                asked += found.Count;
                all += now.Count;
            }

            var empty = new Crossings();
            empty.Add(1f, 1f, 1f);
            empty.Clear();
            return near > 200 && asked * 20 < all && empty.Next(0, 1f, 1f, 1f, 5f, 1f) == -1;
        });
        Check("sight: things a little outside of the picture still count, from any distance", () => Sight.IsAround(0, 0, 200, 1f, 1.7f, 3f) && Sight.IsAround(14, 0, 10, 1f, 1.7f, 3f) && !Sight.IsAround(15, 0, 10, 1f, 1.7f, 3f) && Sight.IsAround(0, 0, -2, 1f, 1.7f, 3f)
            && !Sight.IsAround(0, 0, -4, 1f, 1.7f, 3f) && !Sight.IsAround(0, 30, 10, 1f, 1.7f, 3f));
        Check("costs: nothing is counted until somebody measures, and then it begins at 0", () =>
        {
            Costs.End(Costs.Poses, Costs.Begin());
            var before = Costs.Begin() == 0 && Costs.Seconds(Costs.Poses) == 0;
            Costs.Measure(true);
            var since = Costs.Begin();
            System.Threading.Thread.Sleep(5);
            Costs.End(Costs.Poses, since);
            var after = Costs.Seconds(Costs.Poses) >= .004 && Costs.Seconds(Costs.Moments) == 0;
            Costs.Measure(false);
            return before && after && Costs.Seconds(Costs.Poses) == 0 && Costs.Names.Length == Costs.Hats + 1;
        });
        Check("sight: only what is on the screen and near enough", () => Sight.IsIn(0, 0, 10, 1f, 1.7f) && Sight.IsIn(9, 5, 10, 1f, 1.7f) && !Sight.IsIn(11, 0, 10, 1f, 1.7f) && !Sight.IsIn(0, 6.5f, 10, 1f, 1.7f) && !Sight.IsIn(0, 0, -10, 1f, 1.7f) && !Sight.IsIn(0, 0, 90, 1f, 1.7f));
        Check("fast game: what plays once rests above x3, what repeats goes on, and the player's switch counts", () =>
        {
            var calm = !Poser.IsTooFast(false, 1f) && !Poser.IsTooFast(false, 3f) && Poser.IsTooFast(false, 7f) && !Poser.IsTooFast(true, 7f) && !Poser.IsTooFast(false, 0f);
            KitSettings.CalmWhenFast = false;
            var all = !Poser.IsTooFast(false, 7f);
            KitSettings.CalmWhenFast = true;
            return calm && all;
        });
        Check("poses without a town do nothing", () => !Poses.Has("Eat") && !Poses.Play(null, "a", "Eat") && !Poses.Stop(null, "a") && Poses.Playing(null) == null && Poses.PlayNear(default, 5f, "a", "Eat") == 0 && !Moves.Push(null, "a", null));
        // The patch itself only runs in the game: the method calls Unity. There every part is loaded from the start.
        Assembly.Load("Timberborn.FireworkSystem");
        Check("moments: the game says each of them, by the names used here", () => HarmonyLib.AccessTools.Method("Timberborn.FireworkSystem.FireworkSpawner:SpawnFirework")?.GetParameters().Single().Name == "fireworkLauncher"
            && typeof(Moments).GetMethods().Count(one => one.GetCustomAttributes().Any(mark => mark.GetType().Name == "OnEventAttribute")) == 5);
        Check("pushing: the pose is a good one for beavers and bots", () => Pulling.PushOf(null) is { Walking: true, Repeats: true } push && push.IsFor(false, false) && push.IsFor(true, false) && !push.IsFor(false, true) && Pulling.PushOf("Bot").IsFor(false, true));
        Check("actions: the sample files name places that the game's buildings have", () =>
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(_stock);
            var buildings = zip.Entries.Where(entry => entry.FullName.Contains("Buildings/") && entry.Name.EndsWith(".json")).Select(entry => { using var reader = new StreamReader(entry.Open()); return JObject.Parse(reader.ReadToEnd()); })
                .Where(file => file["TransformSlotInitializerSpec"] != null).Select(file => ((string)file["TemplateSpec"]?["TemplateName"], file["TransformSlotInitializerSpec"]["Slots"].Select(slot => (string)slot["SlotKeyword"]).ToArray())).Where(one => one.Item1 != null).ToArray();
            var files = Directory.GetFiles(Path.Combine(_built, "BeaverKitSample", "BeaverActions")).Select(path => JObject.Parse(File.ReadAllText(path))["BeaverActionSpec"]).ToArray();
            return files.Length == 7 && files.All(file => file["Buildings"].All(name => buildings.Any(building => (building.Item1 == (string)name || building.Item1.StartsWith(name + ".")) && (file["Slot"] == null || building.Item2.Contains((string)file["Slot"])))));
        });
        Check("actions: the list of places in a building is found", () => HarmonyLib.AccessTools.Field(typeof(Timberborn.SlotSystem.SlotManager), "_slots") != null);
        // Its class needs Unity's drawing package, which isn't among the files here, so the patch itself only runs in the game.
        Check("glowing hats: the game's method and field are there", () => HarmonyLib.AccessTools.Method(typeof(Timberborn.SelectionSystem.HighlightableObject), "UpdateColorAndHighlight") != null
            && HarmonyLib.AccessTools.Field(typeof(Timberborn.SelectionSystem.HighlightableObject), "_isHighlighted")?.FieldType == typeof(bool));
        Check("pulling without a town does nothing", () => !Moves.Pull(null, "a", null) && !Moves.StopPulling(null, "a") && Moves.PullsFor(null) == null);

        Check("new bodies: the blank model is one that the game can read", () =>
        {
            // The numbers of the fields are those of the game's TimbermeshDTO. Its own reader needs a part of Unity that isn't here.
            using var file = File.OpenRead(Path.Combine(_built, "BeaverKit", "BeaverKit", "Blank.Model.timbermesh"));
            if (file.ReadByte() != 120 || file.ReadByte() != 156) return false;
            using var plain = new System.IO.Compression.DeflateStream(file, System.IO.Compression.CompressionMode.Decompress);
            using var all = new MemoryStream();
            plain.CopyTo(all);
            var nodes = Fields(all.ToArray()).Where(one => one.Field == 3).Select(one => Fields(one.Data).ToLookup(field => field.Field, field => field)).ToArray();
            var (root, body) = (nodes[0], nodes[1]);
            var mesh = Fields(body[8].Single().Data).ToDictionary(one => one.Field, one => one.Data);
            var clip = Fields(body[9].Single().Data).ToLookup(one => one.Field, one => one);
            return nodes.Length == 2 && (int)root[1].Single().Number == -1 && body[1].Single().Number == 0 && body[6].Single().Number == 3 && Encoding.UTF8.GetString(mesh[2]) == "BeaverAdult" && mesh[1].SequenceEqual(new byte[] { 0, 1, 2 })
                && body[7].Select(one => Fields(one.Data).ToDictionary(field => field.Field)).All(one => one[2].Number == 4 && one[4].Data.Length == 12 * one[3].Number) && body[7].Count() == 6
                && Encoding.UTF8.GetString(clip[1].Single().Data) == "Blank_idle" && clip[3].Single().Number == 3 && clip[4].Count() == 2 && clip[4].All(frame => Fields(frame.Data).Count == 2);

            static List<(int Field, long Number, byte[] Data)> Fields(byte[] bytes)
            {
                var (found, at) = (new List<(int, long, byte[])>(), 0);
                while (at < bytes.Length)
                {
                    var key = Next();
                    switch (key & 7)
                    {
                        case 0: found.Add(((int)(key >> 3), Next(), null)); break;
                        case 2: var length = (int)Next(); found.Add(((int)(key >> 3), 0, bytes[at..(at + length)])); at += length; break;
                        case 5: found.Add(((int)(key >> 3), 0, bytes[at..(at + 4)])); at += 4; break;
                        default: throw new InvalidDataException("a kind of field that the game doesn't use");
                    }
                }

                return found;

                long Next()
                {
                    var (number, shift) = (0L, 0);
                    for (;; shift += 7)
                    {
                        var part = bytes[at++];
                        number |= (long)(part & 127) << shift;
                        if (part < 128) return number;
                    }
                }
            }
        });
        Check("new bodies: the game's hidden parts are there", () => MadeClip.Hidden.Get().NewEntry("a", 2f) != null && MadeClip.Hidden.Get().NewBodyClip("a", 1, 3, null, null) != null);
        Check("animations of other mods: the game's save can be changed", () =>
        {
            var harmony = new HarmonyLib.Harmony("tests");
            return typeof(AddedMoves).GetNestedTypes(BindingFlags.NonPublic).Where(one => !one.Name.Contains('<')).Sum(one => harmony.CreateClassProcessor(one).Patch()?.Count ?? 0) == 1;
        });
        foreach (var name in new[] { "Births", "Newborns", "Work+Refusal", "Work+OwnHours", "Work+Injury", "Meals", "Life+LastWalk", "Panel+Titles", "OtherFurs" })
        {
            Check("changes for " + name, () =>
            {
                var part = typeof(Looks).Assembly.GetType("BeaverKit." + name, true);
                var harmony = new HarmonyLib.Harmony("tests");
                var changed = part.GetNestedTypes(BindingFlags.NonPublic).Where(one => !one.Name.Contains('<')).Sum(one => harmony.CreateClassProcessor(one).Patch()?.Count ?? 0);
                Console.WriteLine($"      {changed} methods");
                return changed == part.GetNestedTypes(BindingFlags.NonPublic).Count(one => !one.Name.Contains((char)60)) + (name == "Panel+Titles" ? 1 : 0);
            });
        }
    }

    private const string FullPose = "{\"Id\":\"M.Full\",\"Age\":\"Adult\",\"From\":\"Sitting\",\"Seconds\":2,\"Repeats\":true,\"Shakes\":8,\"Keys\":[{\"At\":0},{\"At\":0.5,\"RightHand\":{\"On\":\"Mouth\",\"X\":0.1,\"ShakeY\":0.02},"
        + "\"LeftFoot\":{\"Swing\":0.5},\"RightFoot\":{\"Toes\":10},\"Head\":{\"Nod\":5},\"Body\":{\"Roll\":3},\"Tail\":{\"Up\":9},\"Move\":{\"Y\":0.1}}],\"Things\":[{\"Model\":\"A/B\",\"On\":\"RightHand\",\"Scale\":0.5}]}";

    /// <summary>As the game reads it.</summary>
    private static T Parse<T>(string json) => (T)Deserialize(new BasicDeserializer(null), new SerializedObjectReaderWriter(new JsonMerger()).ReadJson("{\"" + typeof(T).Name + "\":" + json + "}").Get<SerializedObject>(typeof(T).Name), typeof(T));

    /// <summary>Stands in for the poses of a town.</summary>
    private static PoseMotion Find(string id)
    {
        if (ActionPose.All.FirstOrDefault(one => one.Name == id) is { } own) return new PoseMotion(own);
        var (from, seconds) = id switch { "M.Walk" => ("Walking", 2f), "M.Stand" => ("Standing", 2f), "M.Long" => ("Standing", 5f), _ => (null, 0f) };
        return from == null ? null : new PoseMotion(FilePose.From(new BeaverPoseSpec { Id = id, From = from, Seconds = seconds, Keys = ImmutableArray.Create(new BeaverPoseKey { Head = new BeaverPoseHead { Nod = 5f } }) }, out _));
    }
}

/// <summary>Stands in for the game's list of files: only GetSpecs is asked.</summary>
public class SpecsOf : DispatchProxy
{
    private object _files;

    public static ISpecService Make(NeedSpec[] files)
    {
        var made = Create<ISpecService, SpecsOf>();
        ((SpecsOf)(object)made)._files = files;
        return made;
    }

    protected override object Invoke(MethodInfo method, object[] arguments) => method.Name == "GetSpecs" ? _files : throw new NotSupportedException(method.Name);
}

namespace Bobingabout.CharacterCustomizer
{
    /// <summary>Only the name matters.</summary>
    internal sealed class CharacterTextureSetter { }
}
