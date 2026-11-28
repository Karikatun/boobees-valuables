using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Boobees.TestIsolation;
using Mono.Cecil;
using Mono.Cecil.Cil;
using CMethod = Mono.Cecil.MethodAttributes;
using CType = Mono.Cecil.TypeAttributes;

internal static class IsolationTests
{
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "invalid-initialize") { Patcher.Initialize(); return 99; }
        if (args.Length > 0 && args[0] == "invalid-patch")
        {
            using var unused = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("Wrong", new Version(1, 0)), "Wrong", ModuleKind.Dll);
            Patcher.Patch(unused); return 99;
        }
        string work = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(work);
        bool baselineDetected = Exercise(work, false);
        Require(baselineDetected, "Regression fixture did not reproduce the old leak.");
        Require(!Exercise(work, true), "Plugin save escaped the redirected Unity API.");
        string engine = Path.Combine(args[1], "REPO_Data", "Managed", "UnityEngine.CoreModule.dll");
        using (var actual = AssemblyDefinition.ReadAssembly(engine))
        {
            Require(Patcher.RewriteCore(actual, Path.Combine(work, "actual-core-userdata")) == 13,
                "Actual installed Unity does not match the expected API.");
            var getter = actual.MainModule.GetType("UnityEngine.Application").Methods.Single(m => m.Name == "get_persistentDataPath");
            Require(getter.Body.Instructions.Count == 2 && getter.Body.Instructions[0].OpCode == OpCodes.Ldstr,
                "Native Unity path wrapper remains reachable.");
            foreach (var method in actual.MainModule.GetType("UnityEngine.PlayerPrefs").Methods.Where(m => m.IsPublic && m.IsStatic))
                Require(!method.IsInternalCall && method.Body.Instructions.Any(i =>
                    i.Operand is MethodReference call && call.DeclaringType.FullName == typeof(PrivatePrefs).FullName),
                    "A public preferences API still reaches native storage.");
        }
        using (var changed = AssemblyDefinition.ReadAssembly(engine))
        {
            var prefs = changed.MainModule.GetType("UnityEngine.PlayerPrefs");
            prefs.Methods.Add(new MethodDefinition("NewUnsupportedPreferenceAPI", CMethod.Public | CMethod.Static, changed.MainModule.TypeSystem.Void));
            bool rejected = false;
            try { Patcher.RewriteCore(changed, Path.Combine(work, "unknown-userdata")); }
            catch (MissingMethodException) { rejected = true; }
            Require(rejected, "Unknown preferences API was silently accepted.");
        }
        CheckAbort("invalid-initialize");
        CheckAbort("invalid-patch");
        var report = new {
            success = true, baselineLeakReproduced = true, gameAndPluginPathsIsolated = true,
            pluginSaveWroteOnlyPrivateFixture = true, all13PlayerPrefsMethodsExecuted = true,
            actualUnityCoreRewriteVerified = true, unknownPrefsApiRejected = true,
            missingRootAbortedWith73 = true, uninitializedPatcherAbortedWith73 = true,
            scope = "Synthetic executable regression fixtures plus actual Unity DLL metadata; no game launch or real save access"
        };
        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(work, "results.json"), json);
        Console.WriteLine(json);
        return 0;
    }

    private static bool Exercise(string work, bool candidate)
    {
        string root = Path.Combine(work, candidate ? "candidate" : "baseline");
        string owner = Path.Combine(root, "fake-owner");
        string data = Path.Combine(root, "userdata");
        Directory.CreateDirectory(owner); Directory.CreateDirectory(data);
        string ownerSave = Path.Combine(owner, "MetaSave.es3");
        File.WriteAllText(ownerSave, "173-unlocks-sentinel");
        using var core = MakeCore(owner);
        var getter = core.MainModule.GetType("UnityEngine.Application").Methods.Single(m => m.Name == "get_persistentDataPath");
        using var game = MakeCaller("GameFixture", getter);
        using var plugin = MakeCaller("REPOLibFixture", getter);
        if (candidate) Patcher.RewriteCore(core, data);
        else
        {
            // Previous isolation rewrote Managed callers while omitting plugin assemblies.
            foreach (var method in game.MainModule.Types.SelectMany(t => t.Methods).Where(m => m.HasBody))
                foreach (var instruction in method.Body.Instructions)
                    if (instruction.Operand is MethodReference call && call.FullName == getter.FullName)
                    { instruction.OpCode = OpCodes.Ldstr; instruction.Operand = data; }
        }
        core.Write(Path.Combine(root, "UnityEngine.CoreModule.dll"));
        game.Write(Path.Combine(root, "GameFixture.dll"));
        plugin.Write(Path.Combine(root, "REPOLibFixture.dll"));
        var context = new FixtureContext(root);
        try
        {
            var gameClass = context.LoadFromAssemblyPath(Path.Combine(root, "GameFixture.dll")).GetType("FixtureCaller")!;
            var pluginClass = context.LoadFromAssemblyPath(Path.Combine(root, "REPOLibFixture.dll")).GetType("FixtureCaller")!;
            Require((string)gameClass.GetMethod("Root")!.Invoke(null, null)! == data, "Game caller was not isolated.");
            gameClass.GetMethod("Save")!.Invoke(null, new object[] { "game-save" });
            pluginClass.GetMethod("Save")!.Invoke(null, new object[] { "plugin-empty-save" });
            bool leaked = File.ReadAllText(ownerSave) != "173-unlocks-sentinel";
            if (candidate)
            {
                Require((string)pluginClass.GetMethod("Root")!.Invoke(null, null)! == data, "Plugin caller retained owner path.");
                Require(File.ReadAllText(Path.Combine(data, "MetaSave.es3")) == "plugin-empty-save", "Plugin did not actually save.");
                var prefs = context.LoadFromAssemblyPath(Path.Combine(root, "UnityEngine.CoreModule.dll")).GetType("UnityEngine.PlayerPrefs")!;
                object? Call(string method, params object[] values) => prefs.GetMethod(method, values.Select(v => v.GetType()).ToArray())!.Invoke(null, values);
                Call("DeleteAll");
                Require((int)Call("GetInt", "missing")! == 0 && (int)Call("GetInt", "missing", 7)! == 7, "Int defaults failed.");
                Call("SetInt", "i", 173); Require((int)Call("GetInt", "i")! == 173, "Int write escaped.");
                Require((float)Call("GetFloat", "missing")! == 0 && (float)Call("GetFloat", "missing", 1.5f)! == 1.5f, "Float defaults failed.");
                Call("SetFloat", "f", 2.5f); Require((float)Call("GetFloat", "f")! == 2.5f, "Float write escaped.");
                Require((string)Call("GetString", "missing")! == "" && (string)Call("GetString", "missing", "default")! == "default", "String defaults failed.");
                Call("SetString", "s", "private"); Require((string)Call("GetString", "s")! == "private", "String write escaped.");
                Require((bool)Call("HasKey", "i")!, "HasKey failed.");
                Call("DeleteKey", "i"); Require(!(bool)Call("HasKey", "i")!, "DeleteKey failed.");
                Call("Save"); Call("DeleteAll"); Require(!(bool)Call("HasKey", "s")!, "DeleteAll failed.");
            }
            return leaked;
        }
        finally { context.Unload(); }
    }

    private static AssemblyDefinition MakeCore(string owner)
    {
        var core = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("UnityEngine.CoreModule", new Version(1, 0)), "UnityEngine.CoreModule", ModuleKind.Dll);
        var module = core.MainModule;
        var app = new TypeDefinition("UnityEngine", "Application", CType.Public | CType.Abstract | CType.Sealed, module.TypeSystem.Object);
        module.Types.Add(app);
        var getter = new MethodDefinition("get_persistentDataPath", CMethod.Public | CMethod.Static | CMethod.SpecialName, module.TypeSystem.String);
        app.Methods.Add(getter);
        getter.Body.Instructions.Add(Instruction.Create(OpCodes.Ldstr, owner));
        getter.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
        var prefs = new TypeDefinition("UnityEngine", "PlayerPrefs", CType.Public | CType.Abstract | CType.Sealed, module.TypeSystem.Object);
        module.Types.Add(prefs);
        foreach (var bridge in typeof(PrivatePrefs).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            var method = new MethodDefinition(bridge.Name, CMethod.Public | CMethod.Static, module.ImportReference(bridge.ReturnType));
            foreach (var parameter in bridge.GetParameters()) method.Parameters.Add(new ParameterDefinition(module.ImportReference(parameter.ParameterType)));
            prefs.Methods.Add(method);
            if (bridge.Name == "Save" || bridge.Name == "DeleteAll") method.ImplAttributes = Mono.Cecil.MethodImplAttributes.InternalCall;
            else
            {
                method.Body.Instructions.Add(Instruction.Create(OpCodes.Newobj, module.ImportReference(typeof(InvalidOperationException).GetConstructor(Type.EmptyTypes)!)));
                method.Body.Instructions.Add(Instruction.Create(OpCodes.Throw));
            }
        }
        return core;
    }

    private static AssemblyDefinition MakeCaller(string name, MethodDefinition getter)
    {
        var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, new Version(1, 0)), name, ModuleKind.Dll);
        var module = assembly.MainModule;
        var type = new TypeDefinition("", "FixtureCaller", CType.Public | CType.Abstract | CType.Sealed, module.TypeSystem.Object);
        module.Types.Add(type);
        var root = new MethodDefinition("Root", CMethod.Public | CMethod.Static, module.TypeSystem.String);
        root.Body.Instructions.Add(Instruction.Create(OpCodes.Call, module.ImportReference(getter)));
        root.Body.Instructions.Add(Instruction.Create(OpCodes.Ret)); type.Methods.Add(root);
        var save = new MethodDefinition("Save", CMethod.Public | CMethod.Static, module.TypeSystem.Void);
        save.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        save.Body.Instructions.Add(Instruction.Create(OpCodes.Call, module.ImportReference(getter)));
        save.Body.Instructions.Add(Instruction.Create(OpCodes.Ldstr, "MetaSave.es3"));
        save.Body.Instructions.Add(Instruction.Create(OpCodes.Call, module.ImportReference(typeof(Path).GetMethod("Combine", new[] { typeof(string), typeof(string) })!)));
        save.Body.Instructions.Add(Instruction.Create(OpCodes.Ldarg_0));
        save.Body.Instructions.Add(Instruction.Create(OpCodes.Call, module.ImportReference(typeof(File).GetMethod("WriteAllText", new[] { typeof(string), typeof(string) })!)));
        save.Body.Instructions.Add(Instruction.Create(OpCodes.Ret)); type.Methods.Add(save);
        return assembly;
    }

    private static void CheckAbort(string mode)
    {
        var info = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location); info.ArgumentList.Add(mode);
        using var process = Process.Start(info)!;
        string error = process.StandardError.ReadToEnd();
        Require(process.WaitForExit(10000) && process.ExitCode == 73 && error.Contains("BOOBEES ISOLATION FAILED"),
            "Preloader failure continued startup: " + mode);
    }

    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class FixtureContext : AssemblyLoadContext
    {
        private readonly string root;
        internal FixtureContext(string root) : base(isCollectible: true) { this.root = root; }
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == typeof(Patcher).Assembly.GetName().Name) return typeof(Patcher).Assembly;
            string path = Path.Combine(root, name.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }
}
