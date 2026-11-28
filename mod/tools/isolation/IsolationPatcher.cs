using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Boobees.TestIsolation
{
    // Private test preloader only. The release project excludes tools/**/*.cs.
    public static class Patcher
    {
        private static string root = "";
        private static bool initialized;
        public static IEnumerable<string> TargetDLLs => new[] { "UnityEngine.CoreModule.dll" };

        public static void Initialize()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-boobees-test-root");
                if (index < 0 || index + 1 >= args.Length ||
                    args.Count(arg => arg == "-boobees-test-root") != 1)
                    throw new InvalidOperationException("Use mod/tools/run-smoke.ps1 with its private root flag.");
                root = Path.GetFullPath(args[index + 1]).TrimEnd(Path.DirectorySeparatorChar);
                string executable = Process.GetCurrentProcess().MainModule?.FileName ??
                    throw new InvalidOperationException("Cannot establish the running executable.");
                if (!string.Equals(Path.GetDirectoryName(executable), root, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetFullPath(Directory.GetCurrentDirectory()), root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Executable, working directory and test root must match.");
                string marker = Path.Combine(root, ".obruchnik-dev-owned.json");
                if (!File.Exists(marker) || !File.ReadAllText(marker).Contains("Boobees isolated full-game development"))
                    throw new InvalidOperationException("Boobees private clone ownership marker missing.");
                Directory.CreateDirectory(Path.Combine(root, "userdata"));
                File.WriteAllText(Path.Combine(root, "isolation-preloader.txt"), "pending\n");
                initialized = true;
            }
            catch (Exception error) { Abort(error); }
        }

        public static void Patch(AssemblyDefinition assembly)
        {
            try
            {
                if (!initialized) throw new InvalidOperationException("Preloader was not initialized.");
                int preferences = RewriteCore(assembly, Path.Combine(root, "userdata"));
                File.WriteAllLines(Path.Combine(root, "isolation-preloader.txt"), new[] {
                    "version=2", "pid=" + Process.GetCurrentProcess().Id,
                    "root=" + root, "persistentDataPath=" + Path.Combine(root, "userdata"),
                    "core=UnityEngine.CoreModule", "playerPrefs=" + preferences
                });
            }
            catch (Exception error) { Abort(error); }
        }

        internal static int RewriteCore(AssemblyDefinition assembly, string privateData)
        {
            if (assembly.Name.Name != "UnityEngine.CoreModule" || !Path.IsPathRooted(privateData))
                throw new InvalidOperationException("Expected Unity core and an absolute private data path.");
            ModuleDefinition module = assembly.MainModule;
            TypeDefinition application = module.GetType("UnityEngine.Application") ??
                throw new MissingMemberException("UnityEngine.Application");
            MethodDefinition getter = application.Methods.Single(method =>
                method.Name == "get_persistentDataPath" && method.IsPublic && method.IsStatic &&
                method.Parameters.Count == 0 && method.ReturnType.FullName == "System.String");
            TypeDefinition prefs = module.GetType("UnityEngine.PlayerPrefs") ??
                throw new MissingMemberException("UnityEngine.PlayerPrefs");
            var replacements = new List<(MethodDefinition Target, System.Reflection.MethodInfo Bridge)>();
            foreach (MethodDefinition method in prefs.Methods.Where(method => method.IsPublic && method.IsStatic))
            {
                Type[] parameters = method.Parameters.Select(parameter =>
                    Type.GetType(parameter.ParameterType.FullName, true)!).ToArray();
                System.Reflection.MethodInfo bridge = typeof(PrivatePrefs).GetMethod(method.Name, parameters) ??
                    throw new MissingMethodException("Private PlayerPrefs: " + method.FullName);
                if (bridge.ReturnType.FullName != method.ReturnType.FullName)
                    throw new InvalidOperationException("PlayerPrefs return type changed: " + method.FullName);
                replacements.Add((method, bridge));
            }
            if (replacements.Count != 13)
                throw new InvalidOperationException("Expected all 13 public PlayerPrefs methods.");
            ResetBody(getter);
            getter.Body.Instructions.Add(Instruction.Create(OpCodes.Ldstr, Path.GetFullPath(privateData)));
            getter.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
            foreach (var replacement in replacements)
            {
                ResetBody(replacement.Target);
                foreach (ParameterDefinition parameter in replacement.Target.Parameters)
                    replacement.Target.Body.Instructions.Add(Instruction.Create(OpCodes.Ldarg, parameter));
                replacement.Target.Body.Instructions.Add(Instruction.Create(OpCodes.Call,
                    module.ImportReference(replacement.Bridge)));
                replacement.Target.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
            }
            return replacements.Count;
        }

        private static void ResetBody(MethodDefinition method)
        {
            method.ImplAttributes = Mono.Cecil.MethodImplAttributes.IL | Mono.Cecil.MethodImplAttributes.Managed;
            method.IsPInvokeImpl = false;
            method.Body = new MethodBody(method);
        }

        private static void Abort(Exception error)
        {
            // BepInEx catches preloader exceptions and continues; throwing is unsafe here.
            Console.Error.WriteLine("BOOBEES ISOLATION FAILED: " + error.Message);
            Environment.Exit(73);
            throw new InvalidOperationException("Isolation abort unexpectedly returned.", error);
        }
    }

    public static class PrivatePrefs
    {
        private static readonly Dictionary<string, object> values = new Dictionary<string, object>();
        private static readonly object sync = new object();
        public static bool HasKey(string key) { lock (sync) return values.ContainsKey(key); }
        public static void SetInt(string key, int value) { lock (sync) values[key] = value; }
        public static int GetInt(string key) => GetInt(key, 0);
        public static int GetInt(string key, int defaultValue) { lock (sync) return values.TryGetValue(key, out var v) ? Convert.ToInt32(v) : defaultValue; }
        public static void SetFloat(string key, float value) { lock (sync) values[key] = value; }
        public static float GetFloat(string key) => GetFloat(key, 0);
        public static float GetFloat(string key, float defaultValue) { lock (sync) return values.TryGetValue(key, out var v) ? Convert.ToSingle(v) : defaultValue; }
        public static void SetString(string key, string value) { lock (sync) values[key] = value; }
        public static string GetString(string key) => GetString(key, "");
        public static string GetString(string key, string defaultValue) { lock (sync) return values.TryGetValue(key, out var v) ? (string)v : defaultValue; }
        public static void DeleteKey(string key) { lock (sync) values.Remove(key); }
        public static void DeleteAll() { lock (sync) values.Clear(); }
        public static void Save() { }
    }
}
