using FUI.Binding;
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace FUI.Editor.Installation
{
    /// <summary>
    /// 在编辑器域加载后检查使用 Mixed 属性模式的程序集是否具备 Mono Cecil 支持。
    /// </summary>
    internal static class MixedModeEnvironmentCheck
    {
        [InitializeOnLoadMethod]
        static void VerifyMixedModeAssemblies()
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (var i = 0; i < assemblies.Length; i++)
            {
                if (string.Equals(assemblies[i].GetName().Name, "Unity.FUI.CodeGen", StringComparison.Ordinal))
                {
                    return;
                }
            }

            for (var i = 0; i < assemblies.Length; i++)
            {
                var assembly = assemblies[i];
                var assemblyName = assembly.GetName().Name ?? string.Empty;
                if (assemblyName.EndsWith(".Generators", StringComparison.Ordinal)
                    || assemblyName.Contains("SourceGenerator", StringComparison.Ordinal)
                    || assemblyName.Contains("Analyzer", StringComparison.Ordinal))
                {
                    continue;
                }

                ViewModuleAttribute moduleAttribute;
                try
                {
                    moduleAttribute = assembly.GetCustomAttribute<ViewModuleAttribute>();
                }
                catch
                {
                    continue;
                }

                if (moduleAttribute != null && moduleAttribute.PropertyMode == PropertyGenerationMode.Mixed)
                {
                    UnityEngine.Debug.LogError(
                        $"Assembly '{assemblyName}' configures ViewModule PropertyMode.Mixed, but 'com.unity.nuget.mono-cecil' (>= 1.11.0) is not installed so Unity.FUI.CodeGen cannot instrument auto-properties. Install Mono Cecil via FUI/Setup or switch to PropertyGenerationMode.Pure.");
                }
            }
        }
    }
}
