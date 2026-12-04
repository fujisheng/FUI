using System;
using UnityEditor;
using URUI.Editor.LiveReload;

namespace FUI.Rendering.URUI.Editor
{
    [InitializeOnLoad]
    internal static class LiveReloadBridge
    {
        static LiveReloadBridge()
        {
            View.EditorGenerationRestoreFailed -= OnGenerationRestoreFailed;
            View.EditorGenerationRestoreFailed += OnGenerationRestoreFailed;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        static void OnBeforeAssemblyReload()
        {
            View.EditorGenerationRestoreFailed -= OnGenerationRestoreFailed;
        }

        static void OnGenerationRestoreFailed(global::URUI.Documents.Document document, Exception error)
        {
            LiveReloadExtensions.ReportGenerationRestoreFailure(document, error);
        }
    }
}
