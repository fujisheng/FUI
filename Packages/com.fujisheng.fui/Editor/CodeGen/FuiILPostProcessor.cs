using FUI.CodeGen;
using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using Unity.CompilationPipeline.Common.Diagnostics;
using Unity.CompilationPipeline.Common.ILPostProcessing;

namespace Unity.FUI.CodeGen
{
    /// <summary>
    /// Unity 编译管线正式 ILPostProcessor 入口：在 Editor、Player 构建及测试程序集编译期自动注入 Mixed 模式属性 setter。
    /// </summary>
    internal sealed class FuiILPostProcessor : ILPostProcessor
    {
        /// <summary>
        /// 返回当前 ILPostProcessor 实例供 Unity Bee 编译管线调用。
        /// </summary>
        public override ILPostProcessor GetInstance()
        {
            return this;
        }

        /// <summary>
        /// 仅处理引用了 FUI.Core 且非 FUI.Core 或 CodeGen 自身的受管程序集。
        /// </summary>
        public override bool WillProcess(ICompiledAssembly compiledAssembly)
        {
            return FuiILPostProcessorRunner.ShouldProcessAssembly(
                compiledAssembly?.Name,
                compiledAssembly?.References,
                compiledAssembly?.InMemoryAssembly?.PeData != null);
        }

        /// <summary>
        /// 在内存中读取 PE 与 Portable PDB，执行可观察属性 IL 注入并返回修改后的程序集。
        /// </summary>
        public override ILPostProcessResult Process(ICompiledAssembly compiledAssembly)
        {
            var diagnostics = new List<DiagnosticMessage>();
            var rewritten = FuiILPostProcessorRunner.TryProcessAssemblyInMemory(
                compiledAssembly?.Name,
                compiledAssembly?.References,
                compiledAssembly?.InMemoryAssembly?.PeData,
                compiledAssembly?.InMemoryAssembly?.PdbData,
                out var rewrittenPe,
                out var rewrittenPdb,
                out var errors);

            for (var i = 0; i < errors.Count; i++)
            {
                diagnostics.Add(new DiagnosticMessage
                {
                    DiagnosticType = DiagnosticType.Error,
                    MessageData = errors[i],
                    File = string.Empty,
                    Line = 0,
                    Column = 0,
                });
            }

            return new ILPostProcessResult(
                rewritten ? new InMemoryAssembly(rewrittenPe, rewrittenPdb) : null,
                diagnostics);
        }
    }

    /// <summary>
    /// 纯 .NET / Cecil IL 后处理执行器：不依赖 Unity.CompilationPipeline.Common 类型，供编译管线与单元测试共用。
    /// </summary>
    internal static class FuiILPostProcessorRunner
    {
        /// <summary>
        /// 判断目标程序集是否需要由 FUI ILPostProcessor 执行可观察属性注入。
        /// </summary>
        internal static bool ShouldProcessAssembly(string assemblyName, string[] references, bool hasPeData)
        {
            if (!hasPeData)
            {
                return false;
            }

            var name = assemblyName ?? string.Empty;
            if (name == "FUI.Core"
                || name.EndsWith(".CodeGen", StringComparison.Ordinal)
                || name.EndsWith(".CodeGen.Tests", StringComparison.Ordinal)
                || name.EndsWith(".CodeGen.Tests.Editor", StringComparison.Ordinal))
            {
                return false;
            }

            if (references == null)
            {
                return false;
            }

            for (var i = 0; i < references.Length; i++)
            {
                var fileName = Path.GetFileNameWithoutExtension(references[i]);
                if (string.Equals(fileName, "FUI.Core", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 在纯内存流上运行 Cecil IL 注入与 Portable PDB 写回，供编译管线与单元测试共用。
        /// </summary>
        internal static bool TryProcessAssemblyInMemory(
            string assemblyName,
            string[] references,
            byte[] peData,
            byte[] pdbData,
            out byte[] rewrittenPe,
            out byte[] rewrittenPdb,
            out List<string> errors)
        {
            rewrittenPe = null;
            rewrittenPdb = null;
            errors = new List<string>();
            if (peData == null || peData.Length == 0)
            {
                return false;
            }

            var hasSymbols = pdbData != null && pdbData.Length > 0;
            using (var resolver = new PostProcessorAssemblyResolver(assemblyName, references))
            using (var peStream = new MemoryStream(peData))
            using (var pdbStream = hasSymbols ? new MemoryStream(pdbData) : null)
            {
                // PortablePdbReader 在遍历或写入方法 DebugInformation 时仍可能按需读取 SymbolStream，
                // 因此 peStream 与 pdbStream 必须在整个 Read/Process/Write 生命周期内保持打开。
                AssemblyDefinition assemblyDefinition;
                try
                {
                    var readerParameters = new ReaderParameters
                    {
                        ReadSymbols = hasSymbols,
                        SymbolStream = pdbStream,
                        SymbolReaderProvider = hasSymbols ? new PortablePdbReaderProvider() : null,
                        AssemblyResolver = resolver,
                        ReflectionImporterProvider = new PostProcessorReflectionImporterProvider(),
                        ReadingMode = ReadingMode.Immediate,
                        InMemory = true,
                    };
                    assemblyDefinition = AssemblyDefinition.ReadAssembly(peStream, readerParameters);
                }
                catch (BadImageFormatException)
                {
                    return false;
                }

                using (assemblyDefinition)
                {
                    resolver.SetSelfAssembly(assemblyDefinition);

                    var modified = ObservableObjectILPostProcessor.ProcessAssembly(assemblyDefinition, errors);
                    if (!modified || errors.Count > 0)
                    {
                        return false;
                    }

                    using (var peOut = new MemoryStream())
                    using (var pdbOut = hasSymbols ? new MemoryStream() : null)
                    {
                        var writerParameters = new WriterParameters
                        {
                            WriteSymbols = hasSymbols,
                            SymbolWriterProvider = hasSymbols ? new PortablePdbWriterProvider() : null,
                            SymbolStream = pdbOut,
                        };
                        assemblyDefinition.Write(peOut, writerParameters);
                        rewrittenPe = peOut.ToArray();
                        rewrittenPdb = pdbOut?.ToArray();
                        return true;
                    }
                }
            }
        }

        /// <summary>
        /// 基于 Unity ICompiledAssembly.References 的内存程序集解析器，支持直接及同目录传递引用与安全释放。
        /// </summary>
        sealed class PostProcessorAssemblyResolver : IAssemblyResolver
        {
            readonly string selfAssemblyName;
            readonly Dictionary<string, HashSet<string>> referenceToPathMap = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> referenceDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, AssemblyDefinition> cache = new Dictionary<string, AssemblyDefinition>(StringComparer.OrdinalIgnoreCase);
            AssemblyDefinition selfAssembly;

            /// <summary>
            /// 初始化内存 IL 后处理解析器并索引全部编译引用目录。
            /// </summary>
            public PostProcessorAssemblyResolver(string assemblyName, string[] references)
            {
                selfAssemblyName = assemblyName ?? string.Empty;
                if (references == null)
                {
                    return;
                }

                foreach (var reference in references)
                {
                    if (string.IsNullOrEmpty(reference))
                    {
                        continue;
                    }

                    var refAssemblyName = Path.GetFileNameWithoutExtension(reference);
                    if (!referenceToPathMap.TryGetValue(refAssemblyName, out var paths))
                    {
                        paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        referenceToPathMap[refAssemblyName] = paths;
                    }
                    paths.Add(reference);

                    var dir = Path.GetDirectoryName(reference);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        referenceDirectories.Add(dir);
                    }
                }
            }

            /// <summary>
            /// 注册当前正在处理的程序集自身，避免类型自解析失败。
            /// </summary>
            public void SetSelfAssembly(AssemblyDefinition assemblyDefinition)
            {
                selfAssembly = assemblyDefinition;
            }

            public AssemblyDefinition Resolve(AssemblyNameReference name)
            {
                return Resolve(name, new ReaderParameters(ReadingMode.Deferred));
            }

            public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
            {
                if (name == null)
                {
                    return null;
                }

                if (string.Equals(name.Name, selfAssemblyName, StringComparison.Ordinal))
                {
                    return selfAssembly;
                }

                var fileName = FindFile(name);
                if (fileName == null)
                {
                    return null;
                }

                if (cache.TryGetValue(fileName, out var cached))
                {
                    return cached;
                }

                var effectiveParameters = new ReaderParameters(ReadingMode.Immediate)
                {
                    AssemblyResolver = this,
                    InMemory = true,
                    ReadSymbols = false,
                };

                using (var peStream = MemoryStreamFor(fileName))
                {
                    var assemblyDefinition = AssemblyDefinition.ReadAssembly(peStream, effectiveParameters);
                    cache[fileName] = assemblyDefinition;
                    return assemblyDefinition;
                }
            }

            string FindFile(AssemblyNameReference name)
            {
                if (referenceToPathMap.TryGetValue(name.Name, out var paths))
                {
                    if (paths.Count == 1)
                    {
                        using (var enumerator = paths.GetEnumerator())
                        {
                            enumerator.MoveNext();
                            return enumerator.Current;
                        }
                    }

                    foreach (var path in paths)
                    {
                        var onDiskName = AssemblyName.GetAssemblyName(path);
                        if (onDiskName.FullName == name.FullName)
                        {
                            return path;
                        }
                    }

                    throw new ArgumentException($"Tried to resolve reference '{name.FullName}', but no candidate path matched.");
                }

                foreach (var dir in referenceDirectories)
                {
                    var candidate = Path.Combine(dir, name.Name + ".dll");
                    if (File.Exists(candidate))
                    {
                        if (!referenceToPathMap.TryGetValue(name.Name, out var cachedPaths))
                        {
                            cachedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            referenceToPathMap[name.Name] = cachedPaths;
                        }
                        cachedPaths.Add(candidate);
                        return candidate;
                    }
                }

                return null;
            }

            static MemoryStream MemoryStreamFor(string filePath)
            {
                return Retry(10, TimeSpan.FromMilliseconds(100), () =>
                {
                    using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        var buffer = new byte[fs.Length];
                        var offset = 0;
                        while (offset < buffer.Length)
                        {
                            var read = fs.Read(buffer, offset, buffer.Length - offset);
                            if (read <= 0)
                            {
                                throw new EndOfStreamException($"Unexpected end of file while reading '{filePath}'.");
                            }
                            offset += read;
                        }
                        return new MemoryStream(buffer);
                    }
                });
            }

            static MemoryStream Retry(int retryCount, TimeSpan waitTime, Func<MemoryStream> action)
            {
                try
                {
                    return action();
                }
                catch (IOException)
                {
                    if (retryCount <= 0)
                    {
                        throw;
                    }
                    Thread.Sleep(waitTime);
                    return Retry(retryCount - 1, waitTime, action);
                }
            }

            public void Dispose()
            {
                foreach (var assembly in cache.Values)
                {
                    try
                    {
                        assembly?.Dispose();
                    }
                    catch
                    {
                    }
                }
                cache.Clear();
            }
        }

        /// <summary>
        /// 为 IL 后处理提供统一的核心库引用导入器，避免在目标模块中引入错误的 System.Private.CoreLib 引用。
        /// </summary>
        sealed class PostProcessorReflectionImporterProvider : IReflectionImporterProvider
        {
            public IReflectionImporter GetReflectionImporter(ModuleDefinition module)
            {
                return new PostProcessorReflectionImporter(module);
            }
        }

        /// <summary>
        /// 将 System.Private.CoreLib 反射引用重定向到目标模块实际引用的标准核心库。
        /// </summary>
        sealed class PostProcessorReflectionImporter : DefaultReflectionImporter
        {
            const string SystemPrivateCoreLib = "System.Private.CoreLib";
            readonly AssemblyNameReference correctCorlib;

            public PostProcessorReflectionImporter(ModuleDefinition module) : base(module)
            {
                foreach (var reference in module.AssemblyReferences)
                {
                    if (reference.Name == "mscorlib" || reference.Name == "netstandard" || reference.Name == SystemPrivateCoreLib)
                    {
                        correctCorlib = reference;
                        break;
                    }
                }
            }

            public override AssemblyNameReference ImportReference(AssemblyName reference)
            {
                if (correctCorlib != null && reference.Name == SystemPrivateCoreLib)
                {
                    return correctCorlib;
                }

                return base.ImportReference(reference);
            }
        }
    }
}
