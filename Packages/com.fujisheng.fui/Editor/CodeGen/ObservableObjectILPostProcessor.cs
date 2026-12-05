using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FUI.CodeGen
{
    /// <summary>
    /// 基于磁盘路径的程序集解析器：从指定引用列表与目标目录加载依赖程序集。
    /// </summary>
    internal sealed class FileAssemblyResolver : BaseAssemblyResolver
    {
        readonly Dictionary<string, AssemblyDefinition> cache = new Dictionary<string, AssemblyDefinition>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> referencesByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 初始化基于文件路径的 Cecil 程序集解析器。
        /// </summary>
        public FileAssemblyResolver(string targetAssemblyPath, IReadOnlyList<string> referencePaths)
        {
            if (!string.IsNullOrEmpty(targetAssemblyPath))
            {
                var targetDir = Path.GetDirectoryName(Path.GetFullPath(targetAssemblyPath));
                if (!string.IsNullOrEmpty(targetDir) && Directory.Exists(targetDir))
                {
                    AddSearchDirectory(targetDir);
                }
            }

            if (referencePaths == null)
            {
                return;
            }

            for (var i = 0; i < referencePaths.Count; i++)
            {
                var refPath = referencePaths[i];
                if (string.IsNullOrEmpty(refPath) || !File.Exists(refPath))
                {
                    continue;
                }

                var assemblyName = Path.GetFileNameWithoutExtension(refPath);
                if (!string.IsNullOrEmpty(assemblyName) && !referencesByName.ContainsKey(assemblyName))
                {
                    referencesByName[assemblyName] = refPath;
                }

                var dir = Path.GetDirectoryName(refPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    AddSearchDirectory(dir);
                }
            }
        }

        /// <summary>
        /// 解析指定程序集引用。
        /// </summary>
        public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
        {
            if (name == null)
            {
                return null;
            }

            if (cache.TryGetValue(name.FullName, out var cached))
            {
                return cached;
            }

            try
            {
                AssemblyDefinition asm = null;
                if (referencesByName.TryGetValue(name.Name, out var filePath) && File.Exists(filePath))
                {
                    var effectiveParams = parameters ?? new ReaderParameters();
                    effectiveParams.AssemblyResolver ??= this;
                    asm = AssemblyDefinition.ReadAssembly(filePath, effectiveParams);
                }
                else
                {
                    asm = base.Resolve(name, parameters);
                }

                cache[name.FullName] = asm;
                return asm;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 使用默认参数解析指定程序集引用。
        /// </summary>
        public override AssemblyDefinition Resolve(AssemblyNameReference name)
        {
            return Resolve(name, new ReaderParameters());
        }

        /// <summary>
        /// 释放解析并缓存的所有程序集定义。
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var kv in cache)
                {
                    try
                    {
                        kv.Value?.Dispose();
                    }
                    catch
                    {
                    }
                }
                cache.Clear();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// 纯 Mono.Cecil IL 后处理器：为 Mixed 模式下标记 [FUI.Binding.Bind] 的自动属性注入统一 setter 调用。
    /// </summary>
    internal static class ObservableObjectILPostProcessor
    {
        const string BindAttributeName = "FUI.Binding.BindAttribute";
        const string ViewModuleAttributeName = "FUI.Binding.ViewModuleAttribute";
        const string ObservableObjectFullName = "FUI.Binding.ObservableObject";
        const string ViewModelFullName = "FUI.Presentation.ViewModel";

        /// <summary>
        /// 处理磁盘程序集并在发生修改且无错误时写回。
        /// </summary>
        public static bool ProcessAssemblyFile(
            string assemblyPath,
            IReadOnlyList<string> referencePaths = null,
            ICollection<string> errorMessages = null)
        {
            if (string.IsNullOrEmpty(assemblyPath) || !File.Exists(assemblyPath))
            {
                return false;
            }

            var pdbPath = Path.ChangeExtension(assemblyPath, ".pdb");
            var hasSymbols = File.Exists(pdbPath);
            using (var resolver = new FileAssemblyResolver(assemblyPath, referencePaths))
            {
                var readerParameters = new ReaderParameters
                {
                    ReadSymbols = hasSymbols,
                    ReadingMode = ReadingMode.Immediate,
                    InMemory = true,
                    AssemblyResolver = resolver,
                };
                if (hasSymbols)
                {
                    readerParameters.SymbolReaderProvider = new PortablePdbReaderProvider();
                }

                using (var asmDef = AssemblyDefinition.ReadAssembly(assemblyPath, readerParameters))
                {
                    var errors = errorMessages ?? new List<string>();
                    var modified = ProcessAssembly(asmDef, errors);
                    if (!modified || errors.Count > 0)
                    {
                        return false;
                    }

                    var writerParameters = new WriterParameters
                    {
                        WriteSymbols = hasSymbols,
                        SymbolWriterProvider = hasSymbols ? new PortablePdbWriterProvider() : null,
                    };
                    asmDef.Write(assemblyPath, writerParameters);
                    return true;
                }
            }
        }

        /// <summary>
        /// 遍历程序集的所有模块及嵌套类型树，处理 Mixed 模式下派生自 ObservableObject 的类型。
        /// </summary>
        internal static bool ProcessAssembly(AssemblyDefinition assembly, ICollection<string> errorMessages = null)
        {
            if (assembly == null || !UsesMixedPropertyMode(assembly))
            {
                return false;
            }

            var modified = false;
            foreach (var module in assembly.Modules)
            {
                for (var i = 0; i < module.Types.Count; i++)
                {
                    if (ProcessTypeTree(module.Types[i], errorMessages))
                    {
                        modified = true;
                    }
                }
            }
            return modified;
        }

        /// <summary>
        /// ViewModule 是属性模式的唯一配置来源，避免 Editor 设置与生成器配置漂移。
        /// </summary>
        static bool UsesMixedPropertyMode(AssemblyDefinition assembly)
        {
            var module = assembly.CustomAttributes.FirstOrDefault(attribute =>
                attribute.AttributeType.FullName == ViewModuleAttributeName);
            if (module == null)
            {
                return false;
            }

            for (var i = 0; i < module.Properties.Count; i++)
            {
                var property = module.Properties[i];
                if (property.Name == "PropertyMode")
                {
                    return Convert.ToInt32(property.Argument.Value) == 1;
                }
            }

            return false;
        }

        static bool ProcessTypeTree(TypeDefinition type, ICollection<string> errorMessages)
        {
            if (type == null)
            {
                return false;
            }

            var modified = false;
            if (IsObservableObjectDerived(type) && InstrumentPropertySetters(type, errorMessages))
            {
                modified = true;
            }

            for (var i = 0; i < type.NestedTypes.Count; i++)
            {
                if (ProcessTypeTree(type.NestedTypes[i], errorMessages))
                {
                    modified = true;
                }
            }

            return modified;
        }

        /// <summary>
        /// 判断类型是否继承自 FUI.Binding.ObservableObject 或 FUI.Presentation.ViewModel。
        /// </summary>
        static bool IsObservableObjectDerived(TypeDefinition type)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var current = type;
            while (current != null)
            {
                var baseRef = current.BaseType;
                if (baseRef == null)
                {
                    break;
                }

                var elementRef = baseRef is GenericInstanceType git ? git.ElementType : baseRef;
                var fullName = elementRef.FullName;
                if (fullName == ObservableObjectFullName || fullName == ViewModelFullName)
                {
                    return true;
                }

                if (!visited.Add(baseRef.FullName))
                {
                    break;
                }

                current = ResolveTypeDefinition(elementRef);
            }

            return false;
        }

        static TypeDefinition ResolveTypeDefinition(TypeReference reference)
        {
            if (reference == null)
            {
                return null;
            }

            if (reference is TypeDefinition definition)
            {
                return definition;
            }

            try
            {
                return reference.Resolve();
            }
            catch
            {
                return null;
            }
        }

        static bool InstrumentPropertySetters(TypeDefinition type, ICollection<string> errorMessages)
        {
            var modified = false;
            for (var i = 0; i < type.Properties.Count; i++)
            {
                var prop = type.Properties[i];
                if (prop.SetMethod == null || !HasBindingAttribute(prop))
                {
                    continue;
                }

                var backingName = "<" + prop.Name + ">k__BackingField";
                var backing = type.Fields.FirstOrDefault(f => f.Name == backingName);
                if (backing == null || IsSetterAlreadyInstrumented(prop.SetMethod))
                {
                    continue;
                }

                try
                {
                    RewriteSetterBody(type, prop, backing, prop.SetMethod);
                    modified = true;
                }
                catch (Exception ex)
                {
                    errorMessages?.Add("ObservableObject IL PostProcessor: Property injection failed: " + type.FullName + "." + prop.Name + "\n" + ex.Message);
                }
            }

            return modified;
        }

        static bool HasBindingAttribute(PropertyDefinition prop)
        {
            for (var i = 0; i < prop.CustomAttributes.Count; i++)
            {
                var attributeType = prop.CustomAttributes[i].AttributeType;
                if (attributeType != null && attributeType.FullName == BindAttributeName)
                {
                    return true;
                }
            }

            return false;
        }

        static bool IsSetterAlreadyInstrumented(MethodDefinition setter)
        {
            try
            {
                var list = setter.Body?.Instructions;
                if (list == null || list.Count == 0)
                {
                    return false;
                }

                for (var i = 0; i < list.Count; i++)
                {
                    var ins = list[i];
                    if ((ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt)
                        && ins.Operand is MethodReference mr
                        && mr.Name.StartsWith("__Set_", StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // 忽略判断异常，返回未注入。
            }

            return false;
        }

        static void RewriteSetterBody(TypeDefinition type, PropertyDefinition property, FieldDefinition backingField, MethodDefinition setter)
        {
            var debugInfo = setter.DebugInformation;
            SequencePoint firstSp = null;
            if (debugInfo != null && debugInfo.HasSequencePoints)
            {
                firstSp = debugInfo.SequencePoints[0];
            }

            setter.Body.Variables.Clear();
            setter.Body.Instructions.Clear();
            setter.Body.ExceptionHandlers.Clear();
            setter.Body.InitLocals = true;
            if (setter.Parameters == null || setter.Parameters.Count == 0)
            {
                setter.Parameters.Add(new ParameterDefinition("value", ParameterAttributes.None, property.PropertyType));
            }

            var methodName = "__Set_" + property.Name;
            var setHelper = FindSetHelper(type, property, methodName);
            var il = setter.Body.GetILProcessor();
            var propType = type.Module.ImportReference(property.PropertyType);
            var oldValueVar = new VariableDefinition(propType);
            setter.Body.Variables.Add(oldValueVar);

            Instruction firstInstruction;
            if (backingField != null)
            {
                firstInstruction = il.Create(OpCodes.Ldarg_0);
                il.Append(firstInstruction);
                il.Append(il.Create(OpCodes.Ldfld, backingField));
                il.Append(il.Create(OpCodes.Stloc, oldValueVar));
            }
            else if (property.GetMethod != null)
            {
                firstInstruction = il.Create(OpCodes.Ldarg_0);
                il.Append(firstInstruction);
                il.Append(il.Create(OpCodes.Callvirt, type.Module.ImportReference(property.GetMethod)));
                il.Append(il.Create(OpCodes.Stloc, oldValueVar));
            }
            else
            {
                firstInstruction = il.Create(OpCodes.Nop);
                il.Append(firstInstruction);
                il.Append(il.Create(OpCodes.Ldloca_S, oldValueVar));
                il.Append(il.Create(OpCodes.Initobj, propType));
            }

            if (backingField != null)
            {
                il.Append(il.Create(OpCodes.Ldarg_0));
                il.Append(il.Create(OpCodes.Ldarg_1));
                il.Append(il.Create(OpCodes.Stfld, backingField));
            }

            if (setHelper != null)
            {
                il.Append(il.Create(OpCodes.Ldarg_0));
                il.Append(il.Create(OpCodes.Ldloc, oldValueVar));
                il.Append(il.Create(OpCodes.Ldarg_1));
                il.Append(il.Create(OpCodes.Callvirt, type.Module.ImportReference(setHelper)));
            }

            il.Append(il.Create(OpCodes.Ret));
            MapSequencePoints(debugInfo, firstSp, firstInstruction);
        }

        static MethodReference FindSetHelper(TypeDefinition type, PropertyDefinition property, string methodName)
        {
            var current = type;
            TypeReference declaringRef = type;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (current != null)
            {
                if (!visited.Add(current.FullName))
                {
                    break;
                }

                for (var i = 0; i < current.Methods.Count; i++)
                {
                    var m = current.Methods[i];
                    if (m.Name == methodName
                        && m.Parameters.Count == 2
                        && m.Parameters[0].ParameterType.FullName == property.PropertyType.FullName
                        && m.Parameters[1].ParameterType.FullName == property.PropertyType.FullName)
                    {
                        if (declaringRef is GenericInstanceType git)
                        {
                            var methodRef = new MethodReference(m.Name, m.ReturnType, git)
                            {
                                HasThis = m.HasThis,
                                ExplicitThis = m.ExplicitThis,
                                CallingConvention = m.CallingConvention,
                            };
                            for (var p = 0; p < m.Parameters.Count; p++)
                            {
                                methodRef.Parameters.Add(new ParameterDefinition(m.Parameters[p].ParameterType));
                            }
                            return methodRef;
                        }

                        return m;
                    }
                }

                var nextRef = current.BaseType;
                if (nextRef == null)
                {
                    break;
                }

                declaringRef = nextRef;
                current = ResolveTypeDefinition(nextRef is GenericInstanceType nextGit ? nextGit.ElementType : nextRef);
            }

            return null;
        }

        /// <summary>
        /// 用原 setter 的首个源代码跨度标记新方法入口。
        /// 不合成零跨度可见点或重复 IL 偏移，以免生成无法解码的 Portable PDB。
        /// </summary>
        static void MapSequencePoints(MethodDebugInformation debugInfo, SequencePoint firstSp, Instruction firstInstruction)
        {
            if (debugInfo == null || firstSp == null || firstSp.Document == null)
            {
                return;
            }

            debugInfo.SequencePoints.Clear();
            debugInfo.SequencePoints.Add(new SequencePoint(firstInstruction, firstSp.Document)
            {
                StartLine = firstSp.StartLine,
                StartColumn = firstSp.StartColumn,
                EndLine = firstSp.EndLine,
                EndColumn = firstSp.EndColumn
            });
        }
    }
}
