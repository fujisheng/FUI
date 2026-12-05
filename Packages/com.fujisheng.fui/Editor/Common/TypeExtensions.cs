using System;
using System.Collections.Generic;
using System.Linq;

namespace FUI.Editor
{
    /// <summary>
    /// 提供编辑器域内按 C# 显示名或 CLR 名称解析并缓存类型的扩展方法，支持嵌套类、数组与闭合泛型。
    /// </summary>
    internal static class TypeExtensions
    {
        static readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        static readonly Dictionary<string, Type> keywordAliases = new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["bool"] = typeof(bool),
            ["byte"] = typeof(byte),
            ["sbyte"] = typeof(sbyte),
            ["char"] = typeof(char),
            ["decimal"] = typeof(decimal),
            ["double"] = typeof(double),
            ["float"] = typeof(float),
            ["int"] = typeof(int),
            ["uint"] = typeof(uint),
            ["long"] = typeof(long),
            ["ulong"] = typeof(ulong),
            ["object"] = typeof(object),
            ["short"] = typeof(short),
            ["ushort"] = typeof(ushort),
            ["string"] = typeof(string),
            ["void"] = typeof(void),
        };

        public static Type GetNamedType(this string typeFullName)
        {
            return ResolveTypeByDisplayName(typeFullName);
        }

        public static string GetTypeName(this string typeFullName)
        {
            var type = typeFullName.GetNamedType();
            if (type == null)
            {
                return typeFullName;
            }

            return type.Name;
        }

        /// <summary>
        /// 解析完整类型名（兼容 global:: 前缀、嵌套类点号路径、数组与闭合泛型显示名）。
        /// </summary>
        public static Type ResolveTypeByDisplayName(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                return null;
            }

            var key = typeName.Trim();
            if (key.StartsWith("global::", StringComparison.Ordinal))
            {
                key = key.Substring("global::".Length);
            }

            if (typeCache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var resolved = ResolveUnambiguousType(key);
            if (resolved != null)
            {
                typeCache[key] = resolved;
            }
            return resolved;
        }

        static Type ResolveUnambiguousType(string name)
        {
            if (keywordAliases.TryGetValue(name, out var keywordType))
            {
                return keywordType;
            }

            if (name.EndsWith("[]", StringComparison.Ordinal))
            {
                var elementType = ResolveTypeByDisplayName(name.Substring(0, name.Length - 2));
                return elementType?.MakeArrayType();
            }

            var openAngle = FindTopLevelGenericStart(name);
            if (openAngle > 0 && name[name.Length - 1] == '>')
            {
                var genericDefName = name.Substring(0, openAngle).Trim();
                var argsText = name.Substring(openAngle + 1, name.Length - openAngle - 2);
                var argParts = SplitTopLevelGenericArgs(argsText);
                var resolvedArgs = new Type[argParts.Count];
                for (var i = 0; i < argParts.Count; i++)
                {
                    resolvedArgs[i] = ResolveTypeByDisplayName(argParts[i]);
                    if (resolvedArgs[i] == null)
                    {
                        return null;
                    }
                }

                var genericDef = LookupSingleType(genericDefName + "`" + resolvedArgs.Length);
                if (genericDef != null && genericDef.IsGenericTypeDefinition)
                {
                    return genericDef.MakeGenericType(resolvedArgs);
                }
                return null;
            }

            return LookupSingleType(name);
        }

        static Type LookupSingleType(string clrOrNestedName)
        {
            var direct = FindUniqueAcrossAssemblies(clrOrNestedName);
            if (direct != null)
            {
                return direct;
            }

            // 将最右侧的 '.' 逐步替换为 '+' 以解析 C# 风格的嵌套类型名称（Namespace.Outer.Inner）。
            var candidate = clrOrNestedName;
            while (true)
            {
                var lastDot = candidate.LastIndexOf('.');
                if (lastDot <= 0)
                {
                    break;
                }

                candidate = candidate.Substring(0, lastDot) + "+" + candidate.Substring(lastDot + 1);
                var nested = FindUniqueAcrossAssemblies(candidate);
                if (nested != null)
                {
                    return nested;
                }
            }

            return null;
        }

        static Type FindUniqueAcrossAssemblies(string metadataName)
        {
            Type match = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var candidate = assembly.GetType(metadataName, false);
                if (candidate == null)
                {
                    continue;
                }

                if (match == null)
                {
                    match = candidate;
                }
                else if (match != candidate)
                {
                    return null;
                }
            }

            return match;
        }

        static int FindTopLevelGenericStart(string name)
        {
            for (var i = 0; i < name.Length; i++)
            {
                if (name[i] == '<')
                {
                    return i;
                }
            }
            return -1;
        }

        static List<string> SplitTopLevelGenericArgs(string text)
        {
            var args = new List<string>();
            var depth = 0;
            var start = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '<') depth++;
                else if (c == '>') depth--;
                else if (c == ',' && depth == 0)
                {
                    args.Add(text.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }
            args.Add(text.Substring(start).Trim());
            return args;
        }
    }
}
