using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// Builds the game for oliverneal.dev. Unity.exe -batchmode -quit -buildTarget WebGL -executeMethod WebBuild.Run -out <folder> [-tex astc|dxt|etc2]
public static class WebBuild
{
    static string Arg(string name, string fallback)
    {
        var a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
    }

    public static void Run()
    {
        try
        {
            string folder = Arg("-out", "Builds/web"), tex = Arg("-tex", "dxt");
            var web = NamedBuildTarget.WebGL;

            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;                          // or its picture is packed anyway, 2.7 MB of it
            PlayerSettings.runInBackground = false;
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetManagedStrippingLevel(web, ManagedStrippingLevel.High);
            PlayerSettings.SetIl2CppCodeGeneration(web, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetScriptingBackend(web, ScriptingImplementation.IL2CPP);
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithoutStacktrace;   // with less, one null reference stops the whole game
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;   // the site packs the files itself
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            PlayerSettings.WebGL.dataCaching = false;                                   // the browser's own cache does this
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
            PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            PlayerSettings.WebGL.wasm2023 = true;                                       // smaller and faster; Safari 16.4 and newer
            PlayerSettings.WebGL.initialMemorySize = 64;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.WebGL.maximumMemorySize = 512;                               // a phone's browser gives a page about 1.5 GB in all, and an old iPhone less
            // A game's own steps first, if it has a class called WebBefore with a static Run.
            AppDomain.CurrentDomain.GetAssemblies().Select(x => x.GetType("WebBefore")).FirstOrDefault(x => x != null)?.GetMethod("Run")?.Invoke(null, null);
            Quiet();
            Audio();
            Lean();
            UnityEditor.WebGL.UserBuildSettings.codeOptimization =
                (UnityEditor.WebGL.WasmCodeOptimization)Enum.Parse(typeof(UnityEditor.WebGL.WasmCodeOptimization), Arg("-opt", "DiskSizeLTO"));
            EditorUserBuildSettings.webGLBuildSubtarget = (WebGLTextureSubtarget)Enum.Parse(typeof(WebGLTextureSubtarget), tex, true);
            EditorUserBuildSettings.development = false;

            Directory.CreateDirectory(folder);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = folder,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.CleanBuildCache | BuildOptions.DetailedBuildReport,
            });
            foreach (var step in report.steps) foreach (var m in step.messages) if (m.type == LogType.Error || m.type == LogType.Exception || m.type == LogType.Assert) Debug.Log("WEBBUILD error in " + step.name + ": " + m.content);
            Debug.Log($"WEBBUILD {report.summary.result} {report.summary.totalErrors} errors in {report.summary.totalTime}");
            Sizes(report, folder);
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
        catch (Exception e)
        {
            Debug.LogError("WEBBUILD threw " + e);
            EditorApplication.Exit(1);
        }
    }

    /// Nothing is sent to Unity while someone plays.
    static void Quiet()
    {
        var p = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
        var a = p.FindProperty("submitAnalytics");
        if (a != null) { a.boolValue = false; p.ApplyModifiedPropertiesWithoutUndo(); }
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/UnityConnectSettings.asset"))
        {
            var c = new SerializedObject(o);
            var e = c.FindProperty("m_Enabled");
            if (e != null) { e.boolValue = false; c.ApplyModifiedPropertiesWithoutUndo(); }
        }
        AssetDatabase.SaveAssets();
    }

    /// Music was exported at full quality, which is most of what a phone would have to fetch.
    static void Audio()
    {
        foreach (var id in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(id);
            if (AssetImporter.GetAtPath(path) is not AudioImporter im) continue;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            bool music = clip && clip.length > 12;
            var s = im.defaultSampleSettings;
            s.compressionFormat = AudioCompressionFormat.Vorbis;   // which the web player's own import turns into AAC
            s.quality = music ? .12f : .2f;
            s.loadType = music ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            if (im.defaultSampleSettings.Equals(s)) continue;
            im.defaultSampleSettings = s;
            im.SaveAndReimport();
        }
    }

    /// URP packs its film grain and edge-smoothing pictures whether or not anything uses them: 3 MB. Its renderers get a copy of the settings without them.
    static void Lean()
    {
        const string path = "Assets/Web/LeanPost.asset";
        foreach (var id in AssetDatabase.FindAssets("t:ScriptableRendererData", new[] { "Assets" }))
        {
            var r = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(id)));
            foreach (var name in new[] { "m_PostProcessData", "postProcessData" })
            {
                var p = r.FindProperty(name);
                if (p == null || !p.objectReferenceValue) continue;
                if (AssetDatabase.GetAssetPath(p.objectReferenceValue).StartsWith("Assets/")) continue;      // done already, or the game's own: Cyber Station smooths its edges with SMAA
                var lean = AssetDatabase.LoadMainAssetAtPath(path);
                if (!lean)
                {
                    lean = UnityEngine.Object.Instantiate(p.objectReferenceValue);
                    AssetDatabase.CreateAsset(lean, path);
                    var l = new SerializedObject(lean);
                    var grain = l.FindProperty("textures.filmGrainTex"); if (grain != null) grain.ClearArray();
                    foreach (var t in new[] { "textures.smaaAreaTex", "textures.smaaSearchTex" }) { var q = l.FindProperty(t); if (q != null) q.objectReferenceValue = null; }
                    l.ApplyModifiedPropertiesWithoutUndo();
                }
                p.objectReferenceValue = lean;
                r.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        // The project's own render settings list the same pictures again.
        foreach (var id in AssetDatabase.FindAssets("t:RenderPipelineGlobalSettings", new[] { "Assets" }))
        {
            var g = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(id)));
            var p = g.GetIterator();
            while (p.Next(true))
            {
                if (p.propertyType == SerializedPropertyType.Boolean && p.name.StartsWith("m_StripUnusedPostProcessing")) p.boolValue = true;   // film grain and the like, when no profile uses them
                else if (p.propertyType == SerializedPropertyType.ObjectReference && p.name.StartsWith("smaa") && p.objectReferenceValue) p.objectReferenceValue = null;
            }
            g.ApplyModifiedPropertiesWithoutUndo();
        }
        // URP then leaves the film grain pictures out by itself, but only if no volume profile mentions film grain, even switched off, as Unity's sample ones do.
        foreach (var id in AssetDatabase.FindAssets("t:VolumeProfile", new[] { "Assets" }))
        {
            var parts = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(id))).FindProperty("components");
            for (int i = parts.arraySize - 1; i >= 0; i--)
            {
                var part = parts.GetArrayElementAtIndex(i).objectReferenceValue;
                if (!part || part.GetType().Name != "FilmGrain") continue;
                var grain = new SerializedObject(part);
                if (grain.FindProperty("active").boolValue && grain.FindProperty("intensity.m_OverrideState").boolValue && grain.FindProperty("intensity.m_Value").floatValue > 0) continue;   // really used
                parts.GetArrayElementAtIndex(i).objectReferenceValue = null;
                parts.DeleteArrayElementAtIndex(i);
                parts.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                UnityEngine.Object.DestroyImmediate(part, true);
            }
        }
        AssetDatabase.SaveAssets();
    }

    /// What is in the data file, largest first, so there's something to cut by.
    static void Sizes(BuildReport report, string folder)
    {
        var rows = report.packedAssets.SelectMany(p => p.contents)
            .GroupBy(c => c.sourceAssetPath + " (" + c.type.Name + ")")
            .Select(g => (g.Key, Size: g.Sum(c => (long)c.packedSize)))
            .OrderByDescending(r => r.Size).Take(60);
        var lines = rows.Select(r => $"{r.Size / 1024,8} KB  {r.Key}").ToList();

        // A phone can't read DXT, so those pictures are unpacked into four bytes a pixel. How much is that?
        long phone = 0, all = 0; var big = new System.Collections.Generic.List<(long, string)>();
        foreach (var path in report.packedAssets.SelectMany(p => p.contents).Where(c => typeof(Texture).IsAssignableFrom(c.type)).Select(c => c.sourceAssetPath).Distinct())
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!t) continue;
            long raw = (long)t.width * t.height * 4 * (t.mipmapCount > 1 ? 4 : 3) / 3;
            all += raw;
            if (t.format.ToString().StartsWith("DXT") || t.format.ToString().StartsWith("BC")) phone += raw;
            big.Add((raw, $"{t.width}x{t.height} {t.format} {path}"));
        }
        lines.Insert(0, $"Textures unpacked: {all / 1048576} MB, of which {phone / 1048576} MB only because phones can't read DXT");
        lines.AddRange(big.OrderByDescending(b => b.Item1).Take(20).Select(b => $"{b.Item1 / 1024,8} KB unpacked  {b.Item2}"));
        File.WriteAllLines(Path.Combine(folder, "sizes.txt"), lines);
    }
}
