#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using FUI.Navigation;
using FUI.Rendering;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using global::URUI.Documents;
using global::URUI.Resources;

namespace FUI.Rendering.URUI.Tests
{
    public sealed class LiveReloadViewTests
    {
        readonly List<UnityEngine.Object> createdObjects = new();
        readonly List<string> tempFolders = new();
        readonly List<string> tempMounts = new();

        [TearDown]
        public void TearDown()
        {
            LiveReloadTestBridge.ResetPlayModeState();
            for (var i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i])
                {
                    UnityEngine.Object.DestroyImmediate(createdObjects[i]);
                }
            }
            createdObjects.Clear();

            for (var i = tempMounts.Count - 1; i >= 0; i--)
            {
                LiveReloadTestBridge.UnregisterMount(tempMounts[i]);
            }
            tempMounts.Clear();

            for (var i = tempFolders.Count - 1; i >= 0; i--)
            {
                if (AssetDatabase.IsValidFolder(tempFolders[i]))
                {
                    AssetDatabase.DeleteAsset(tempFolders[i]);
                }
            }
            tempFolders.Clear();
        }

        Stage CreateStage()
        {
            var cam = new GameObject("LiveReloadViewCamera", typeof(Camera));
            cam.tag = "MainCamera";
            createdObjects.Add(cam);
            var go = new GameObject("LiveReloadViewStage");
            createdObjects.Add(go);
            return go.AddComponent<Stage>();
        }

        string CreateMountedFolder(string mountPrefix)
        {
            var name = "LiveReloadViewTests_" + Guid.NewGuid().ToString("N");
            var assetFolder = "Assets/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            tempFolders.Add(assetFolder);
            LiveReloadTestBridge.RegisterMount(mountPrefix, assetFolder);
            tempMounts.Add(mountPrefix);
            return assetFolder;
        }

        static IEnumerator PumpFrames(int count = 4)
        {
            for (var i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator HtmlReload_PreservesEnterTransitionCompletionClass()
        {
            const string mount = "/lr-view-trans/";
            var folder = CreateMountedFolder(mount);
            File.WriteAllText(folder + "/panel.html",
                "<!doctype html><html><head><link rel='stylesheet' href='panel.css'></head>" +
                "<body><div id='card'>Hello</div></body></html>");
            File.WriteAllText(folder + "/panel.css",
                "@keyframes enter-anim{from{opacity:0;}to{opacity:1;}}" +
                "#card{display:block;width:100px;height:40px;}" +
                ".entering #card{animation:enter-anim 0.05s linear;}" +
                ".entry-complete #card{opacity:1;}");
            AssetDatabase.Refresh();

            var compiled = LiveReloadTestBridge.CompileAndSave(
                AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/panel.html"), mount + "panel.html", folder + "/panel.asset");

            var stage = CreateStage();
            var scope = stage.OpenPage(compiled, Layer.Panel);
            var doc = scope.Document;
            yield return PumpFrames(2);

            var view = new View("panel", scope);
            try
            {
                view.AddGenerationAction(current =>
                {
                    var card = current.Root.Q("card");
                    var transition = new ClassTransition(current.Root, "entering", card, completionClassName: "entry-complete");
                    current.EnterTransition = transition;
                    current.Own(transition);
                });
                view.Initialize();
                yield return PumpFrames(2);

                var playTask = view.EnterTransition.PlayAsync(CancellationToken.None).AsTask();
                var deadline = Time.realtimeSinceStartup + 2f;
                while (!playTask.IsCompleted && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.IsTrue(playTask.IsCompletedSuccessfully);
                Assert.IsTrue(scope.Root.ClassListContains("entry-complete"));

                var htmlDisk = Path.GetFullPath(folder + "/panel.html");
                File.WriteAllText(htmlDisk,
                    "<!doctype html><html><head><link rel='stylesheet' href='panel.css'></head>" +
                    "<body><div id='card'>Hello</div><div id='reloaded-marker'></div></body></html>");
                LiveReloadTestBridge.ProcessPaths(htmlDisk);
                yield return PumpFrames(6);

                Assert.IsNotNull(doc.Q("reloaded-marker"));
                Assert.IsTrue(scope.Root.ClassListContains("entry-complete"),
                    "Completed enter transition class must be re-applied immediately after HTML reload.");
                Assert.IsFalse(scope.Root.ClassListContains("entering"));
            }
            finally
            {
                view.Destroy();
            }
        }

        [UnityTest]
        public IEnumerator HtmlReload_ReRunsAddGenerationAction_AfterOldGenerationDisposed()
        {
            const string mount = "/lr-view-gen/";
            var folder = CreateMountedFolder(mount);
            File.WriteAllText(folder + "/gen.html",
                "<!doctype html><html><head></head><body><div id='box'></div></body></html>");
            AssetDatabase.Refresh();

            var compiled = LiveReloadTestBridge.CompileAndSave(
                AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/gen.html"), mount + "gen.html", folder + "/gen.asset");

            var stage = CreateStage();
            var scope = stage.OpenPage(compiled, Layer.Panel);
            var doc = scope.Document;
            yield return PumpFrames(2);

            var events = new List<string>();
            var generation = 0;
            var view = new View("gen", scope);
            try
            {
                view.Initialize();
                view.AddGenerationAction(current =>
                {
                    var gen = ++generation;
                    events.Add($"create:{gen}");
                    current.Own(new ActionDisposable(() => events.Add($"dispose:{gen}")));
                });

                CollectionAssert.AreEqual(new[] { "create:1" }, events);

                var htmlDisk = Path.GetFullPath(folder + "/gen.html");
                File.WriteAllText(htmlDisk,
                    "<!doctype html><html><head></head><body><div id='box'>Updated</div></body></html>");
                LiveReloadTestBridge.ProcessPaths(htmlDisk);
                yield return PumpFrames(6);

                CollectionAssert.AreEqual(new[] { "create:1", "dispose:1", "create:2" }, events);
            }
            finally
            {
                view.Destroy();
            }
        }

        [UnityTest]
        public IEnumerator HtmlReload_BreakingBoundSelector_TriggersRestoreFailureAndRollsBack()
        {
            const string mount = "/lr-view-rollback/";
            var folder = CreateMountedFolder(mount);
            File.WriteAllText(folder + "/bound.html",
                "<!doctype html><html><head><link rel='stylesheet' href='bound.css'></head>" +
                "<body><button id='Btn_Start'>Start</button><span id='Txt_Score'>0</span></body></html>");
            File.WriteAllText(folder + "/bound.css",
                "@keyframes enter-anim{from{opacity:0;}to{opacity:1;}}" +
                "#Btn_Start{display:block;width:120px;height:40px;}" +
                "#Txt_Score{display:block;width:80px;height:24px;}" +
                ".entering #Txt_Score{animation:enter-anim 0.05s linear;}" +
                ".entry-complete #Txt_Score{opacity:1;}");
            AssetDatabase.Refresh();

            var compiled = LiveReloadTestBridge.CompileAndSave(
                AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/bound.html"), mount + "bound.html", folder + "/bound.asset");

            var stage = CreateStage();
            var scope = stage.OpenPage(compiled, Layer.Panel);
            var doc = scope.Document;
            yield return PumpFrames(2);

            var view = new View("bound", scope, new[]
            {
                ElementBinding.For("BtnStart", "#Btn_Start", (e, n) => new ButtonElement(e, n)),
                ElementBinding.For("TxtScore", "#Txt_Score", (e, n) => new TextElement(e, n)),
            });
            var failedEvents = 0;
            void OnFailed(Document d, Exception ex)
            {
                if (ReferenceEquals(d, doc))
                {
                    failedEvents++;
                }
            }
            View.EditorGenerationRestoreFailed += OnFailed;
            try
            {
                view.AddGenerationAction(current =>
                {
                    var score = current.Root.Q("Txt_Score");
                    var transition = new ClassTransition(current.Root, "entering", score, completionClassName: "entry-complete");
                    current.EnterTransition = transition;
                    current.Own(transition);
                });
                view.Initialize();
                var enterTask = view.EnterTransition.PlayAsync(CancellationToken.None).AsTask();
                var enterDeadline = Time.realtimeSinceStartup + 2f;
                while (!enterTask.IsCompleted && Time.realtimeSinceStartup < enterDeadline)
                {
                    yield return null;
                }
                Assert.IsTrue(enterTask.IsCompletedSuccessfully);
                Assert.IsTrue(scope.Root.ClassListContains("entry-complete"));
                Assert.IsNotNull(view.GetElement<IButtonElement>("BtnStart"));

                var htmlDisk = Path.GetFullPath(folder + "/bound.html");
                // Valid HTML syntax, but deletes bound #Btn_Start selector.
                File.WriteAllText(htmlDisk,
                    "<!doctype html><html><head><link rel='stylesheet' href='bound.css'></head>" +
                    "<body><div id='Txt_Score'>0</div></body></html>");

                LogAssert.Expect(LogType.Exception, new Regex("has no authored #Btn_Start node"));
                LogAssert.Expect(LogType.Error, new Regex(@"\[URUI LiveReload\] Failed"));
                LiveReloadTestBridge.ProcessPaths(htmlDisk);
                yield return PumpFrames(6);

                Assert.GreaterOrEqual(failedEvents, 1, "EditorGenerationRestoreFailed must fire on missing bound selector.");
                Assert.IsTrue(LiveReloadTestBridge.IsErrorOverlayVisible, "Error banner must remain visible after rollback.");
                Assert.IsTrue(view.IsContentAvailable);
                Assert.IsNotNull(doc.Q("Btn_Start"), "Document must roll back to previous working HTML containing #Btn_Start.");
                Assert.IsNotNull(view.GetElement<IButtonElement>("BtnStart"));
                Assert.IsTrue(scope.Root.ClassListContains("entry-complete"),
                    "Rolled back generation must preserve .entry-complete.");

                // Repair #Btn_Start on disk and reload cleanly.
                File.WriteAllText(htmlDisk,
                    "<!doctype html><html><head><link rel='stylesheet' href='bound.css'></head>" +
                    "<body><button id='Btn_Start'>Start V2</button><span id='Txt_Score'>10</span></body></html>");
                LiveReloadTestBridge.ProcessPaths(htmlDisk);
                yield return PumpFrames(6);

                Assert.IsFalse(LiveReloadTestBridge.IsErrorOverlayVisible);
                Assert.AreEqual("Start V2", doc.Q("Btn_Start").Text);
                Assert.IsTrue(scope.Root.ClassListContains("entry-complete"));
            }
            finally
            {
                View.EditorGenerationRestoreFailed -= OnFailed;
                view.Destroy();
            }
        }

        sealed class ActionDisposable : IDisposable
        {
            readonly Action action;
            public ActionDisposable(Action action) => this.action = action;
            public void Dispose() => action();
        }

        static class LiveReloadTestBridge
        {
            static readonly Assembly EditorAssembly = Assembly.Load("URUI.Editor");
            static Type GetEditorType(string name) => EditorAssembly.GetType(name, throwOnError: true);

            public static void RegisterMount(string urlPrefix, string projectRelativeRoot) =>
                GetEditorType("URUI.Editor.LiveReload.LiveReloadMounts")
                    .GetMethod("Register", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new object[] { urlPrefix, projectRelativeRoot });

            public static void UnregisterMount(string urlPrefix) =>
                GetEditorType("URUI.Editor.LiveReload.LiveReloadMounts")
                    .GetMethod("Unregister", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { urlPrefix });

            public static CompiledDocumentAsset CompileAndSave(TextAsset source, string sourceUrl, string destination) =>
                (CompiledDocumentAsset)GetEditorType("URUI.Editor.Compilation.CompiledDocumentCompiler")
                    .GetMethod("CompileAndSave", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new object[] { source, sourceUrl, destination, null, false });

            public static void ProcessPaths(params string[] fullPaths) =>
                GetEditorType("URUI.Editor.LiveReload.LiveReloadService")
                    .GetMethod("ProcessPathsForTest", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new object[] { (IReadOnlyCollection<string>)fullPaths });

            public static void ResetPlayModeState() =>
                GetEditorType("URUI.Editor.LiveReload.LiveReloadService")
                    .GetMethod("ResetPlayModeStateForTest", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, null);

            public static bool IsErrorOverlayVisible =>
                (bool)GetEditorType("URUI.Editor.LiveReload.LiveReloadErrorOverlay")
                    .GetProperty("IsVisible", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
                    .GetValue(null);
        }
    }
}
#endif
