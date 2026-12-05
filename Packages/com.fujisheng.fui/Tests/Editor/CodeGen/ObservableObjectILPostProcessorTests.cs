using FUI.CodeGen;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using Unity.FUI.CodeGen;

namespace FUI.Tests.CodeGen
{
    public sealed class ObservableObjectILPostProcessorTests
    {
        [Test]
        public void MixedModeInstrumentsBindableAutoPropertyExactlyOnce()
        {
            using (var assembly = CreateAssembly(1, true, true))
            {
                var setter = FindSetter(assembly);

                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(assembly), Is.True);
                Assert.That(
                    setter.Body.Instructions.Count(instruction => IsSetHelperCall(instruction)),
                    Is.EqualTo(1));
                Assert.That(setter.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldfld), Is.True);
                Assert.That(setter.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Stfld), Is.True);

                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(assembly), Is.False);
                Assert.That(
                    setter.Body.Instructions.Count(instruction => IsSetHelperCall(instruction)),
                    Is.EqualTo(1));
            }
        }

        [Test]
        public void PureAndUnconfiguredModesDoNotRewriteSetter()
        {
            using (var pureAssembly = CreateAssembly(0, true, true))
            using (var unconfiguredAssembly = CreateAssembly(null, true, true))
            {
                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(pureAssembly), Is.False);
                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(unconfiguredAssembly), Is.False);
                Assert.That(FindSetter(pureAssembly).Body.Instructions.Any(IsSetHelperCall), Is.False);
                Assert.That(FindSetter(unconfiguredAssembly).Body.Instructions.Any(IsSetHelperCall), Is.False);
            }
        }

        [Test]
        public void MixedModeSkipsUnboundAndNonAutomaticProperties()
        {
            using (var unboundAssembly = CreateAssembly(1, false, true))
            using (var manualAssembly = CreateAssembly(1, true, false))
            {
                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(unboundAssembly), Is.False);
                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(manualAssembly), Is.False);
                Assert.That(FindSetter(unboundAssembly).Body.Instructions.Any(IsSetHelperCall), Is.False);
                Assert.That(FindSetter(manualAssembly).Body.Instructions.Any(IsSetHelperCall), Is.False);
            }
        }

        [Test]
        public void MixedModeInstrumentsNestedObservableObjectTypes()
        {
            using (var assembly = CreateAssembly(1, true, true, nested: true))
            {
                var outer = assembly.MainModule.Types.Single(type => type.FullName == "FUI.Tests.OuterHost");
                var nested = outer.NestedTypes.Single(type => type.Name == "NestedViewModel");
                var setter = nested.Methods.Single(method => method.Name == "set_Title");

                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(assembly), Is.True);
                Assert.That(setter.Body.Instructions.Count(IsSetHelperCall), Is.EqualTo(1));
                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(assembly), Is.False);
            }
        }

        [Test]
        public void FuiILPostProcessorWillProcessFiltersByFuiCoreReference()
        {
            Assert.That(
                FuiILPostProcessorRunner.ShouldProcessAssembly("Game.UI", new[] { "/path/FUI.Core.dll" }, hasPeData: true),
                Is.True);
            Assert.That(
                FuiILPostProcessorRunner.ShouldProcessAssembly("FUI.Core", new[] { "/path/mscorlib.dll" }, hasPeData: true),
                Is.False);
            Assert.That(
                FuiILPostProcessorRunner.ShouldProcessAssembly("Unity.FUI.CodeGen", new[] { "/path/FUI.Core.dll" }, hasPeData: true),
                Is.False);
            Assert.That(
                FuiILPostProcessorRunner.ShouldProcessAssembly("Game.Audio", new[] { "/path/UnityEngine.dll" }, hasPeData: true),
                Is.False);
            Assert.That(
                FuiILPostProcessorRunner.ShouldProcessAssembly("Game.UI", new[] { "/path/FUI.Core.dll" }, hasPeData: false),
                Is.False);
        }

        [Test]
        public void FuiILPostProcessorRewritesCompiledAssemblyInMemoryWithPortablePdb()
        {
            byte[] peBytes;
            byte[] pdbBytes;

            using (var assembly = CreateAssembly(1, true, true))
            {
                var setter = FindSetter(assembly);
                var document = new Document("NestedSetter.cs");
                setter.DebugInformation.SequencePoints.Add(new SequencePoint(setter.Body.Instructions[0], document)
                {
                    StartLine = 12,
                    StartColumn = 5,
                    EndLine = 12,
                    EndColumn = 20,
                });

                using (var pe = new MemoryStream())
                using (var pdb = new MemoryStream())
                {
                    assembly.Write(pe, new WriterParameters
                    {
                        WriteSymbols = true,
                        SymbolWriterProvider = new PortablePdbWriterProvider(),
                        SymbolStream = pdb,
                    });
                    peBytes = pe.ToArray();
                    pdbBytes = pdb.ToArray();
                }
            }

            var modified = FuiILPostProcessorRunner.TryProcessAssemblyInMemory(
                "FUI.ILPP.Test",
                new[] { typeof(object).Assembly.Location },
                peBytes,
                pdbBytes,
                out var rewrittenPe,
                out var rewrittenPdb,
                out var errors);

            Assert.That(errors, Is.Empty);
            Assert.That(modified, Is.True);
            Assert.That(rewrittenPe, Is.Not.Null);
            Assert.That(rewrittenPdb, Is.Not.Null);

            using (var dll = new MemoryStream(rewrittenPe))
            using (var pdb = new MemoryStream(rewrittenPdb))
            using (var reloaded = AssemblyDefinition.ReadAssembly(dll, new ReaderParameters
            {
                ReadSymbols = true,
                SymbolReaderProvider = new PortablePdbReaderProvider(),
                SymbolStream = pdb,
            }))
            {
                var setter = FindSetter(reloaded);
                Assert.That(setter.Body.Instructions.Count(IsSetHelperCall), Is.EqualTo(1));
                Assert.That(setter.DebugInformation.SequencePoints.Any(point => !point.IsHidden && point.StartLine == 12), Is.True);
            }
        }

        [TestCase(1)]
        [TestCase(3)]
        public void RewrittenSetterPreservesValidPortablePdbSequencePoints(int originalPointCount)
        {
            using (var assembly = CreateAssembly(1, true, true))
            {
                var setter = FindSetter(assembly);
                var document = new Document("PortableSetter.cs");
                for (var i = 0; i < originalPointCount; i++)
                {
                    setter.DebugInformation.SequencePoints.Add(new SequencePoint(setter.Body.Instructions[i], document)
                    {
                        StartLine = 10 + i,
                        StartColumn = 1,
                        EndLine = 10 + i,
                        EndColumn = 8,
                    });
                }
                Assert.That(ObservableObjectILPostProcessor.ProcessAssembly(assembly), Is.True);
                Assert.That(setter.DebugInformation.SequencePoints.All(point => point.IsHidden
                    || point.EndLine > point.StartLine || point.EndColumn > point.StartColumn), Is.True,
                    "Portable PDB visible sequence points must have a nonzero source span");
                using (var dll = new MemoryStream())
                using (var pdb = new MemoryStream())
                {
                    assembly.Write(dll, new WriterParameters
                    {
                        WriteSymbols = true,
                        SymbolWriterProvider = new PortablePdbWriterProvider(),
                        SymbolStream = pdb,
                    });
                    var offsets = setter.DebugInformation.SequencePoints.Select(point => point.Offset).ToArray();
                    Assert.That(offsets.Distinct().Count(), Is.EqualTo(offsets.Length),
                        "Repeated IL offsets are encoded as document-switch markers");
                    dll.Position = 0;
                    pdb.Position = 0;
                    using (var reloaded = AssemblyDefinition.ReadAssembly(dll, new ReaderParameters
                    {
                        ReadSymbols = true,
                        SymbolReaderProvider = new PortablePdbReaderProvider(),
                        SymbolStream = pdb,
                    }))
                    {
                        var points = FindSetter(reloaded).DebugInformation.SequencePoints;
                        Assert.That(points.Any(point => !point.IsHidden && point.StartLine == 10 && point.StartColumn == 1), Is.True);
                        Assert.That(points.All(point => point.Document.Url == "PortableSetter.cs"), Is.True);
                    }
                }
            }
        }

        static AssemblyDefinition CreateAssembly(int? propertyMode, bool bindProperty, bool automaticProperty, bool nested = false)
        {
            var assembly = AssemblyDefinition.CreateAssembly(
                new AssemblyNameDefinition("FUI.ILPP.Test", new Version(1, 0, 0, 0)),
                "FUI.ILPP.Test",
                ModuleKind.Dll);
            var module = assembly.MainModule;
            var attributeBase = module.ImportReference(typeof(Attribute));

            var viewModuleAttribute = CreateAttributeType(module, "FUI.Binding", "ViewModuleAttribute", attributeBase);
            if (propertyMode.HasValue)
            {
                var moduleAttribute = new CustomAttribute(viewModuleAttribute.Methods[0]);
                moduleAttribute.Properties.Add(new CustomAttributeNamedArgument(
                    "PropertyMode",
                    new CustomAttributeArgument(module.TypeSystem.Int32, propertyMode.Value)));
                assembly.CustomAttributes.Add(moduleAttribute);
            }

            var bindAttribute = CreateAttributeType(module, "FUI.Binding", "BindAttribute", attributeBase);
            var observableObject = new TypeDefinition(
                "FUI.Binding",
                "ObservableObject",
                TypeAttributes.Public | TypeAttributes.Class,
                module.TypeSystem.Object);
            module.Types.Add(observableObject);

            TypeDefinition viewModel;
            if (nested)
            {
                var outer = new TypeDefinition(
                    "FUI.Tests",
                    "OuterHost",
                    TypeAttributes.Public | TypeAttributes.Class,
                    module.TypeSystem.Object);
                module.Types.Add(outer);

                viewModel = new TypeDefinition(
                    string.Empty,
                    "NestedViewModel",
                    TypeAttributes.NestedPublic | TypeAttributes.Class,
                    observableObject);
                outer.NestedTypes.Add(viewModel);
            }
            else
            {
                viewModel = new TypeDefinition(
                    "FUI.Tests",
                    "SampleViewModel",
                    TypeAttributes.Public | TypeAttributes.Class,
                    observableObject);
                module.Types.Add(viewModel);
            }

            var backingField = automaticProperty
                ? new FieldDefinition("<Title>k__BackingField", FieldAttributes.Private, module.TypeSystem.String)
                : new FieldDefinition("title", FieldAttributes.Private, module.TypeSystem.String);
            viewModel.Fields.Add(backingField);

            var setter = new MethodDefinition(
                "set_Title",
                MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName,
                module.TypeSystem.Void);
            setter.Parameters.Add(new ParameterDefinition("value", ParameterAttributes.None, module.TypeSystem.String));
            var setterIl = setter.Body.GetILProcessor();
            setterIl.Append(setterIl.Create(OpCodes.Ldarg_0));
            setterIl.Append(setterIl.Create(OpCodes.Ldarg_1));
            setterIl.Append(setterIl.Create(OpCodes.Stfld, backingField));
            setterIl.Append(setterIl.Create(OpCodes.Ret));
            viewModel.Methods.Add(setter);

            var property = new PropertyDefinition("Title", PropertyAttributes.None, module.TypeSystem.String)
            {
                SetMethod = setter,
            };
            if (bindProperty)
            {
                property.CustomAttributes.Add(new CustomAttribute(bindAttribute.Methods[0]));
            }
            viewModel.Properties.Add(property);

            var helper = new MethodDefinition(
                "__Set_Title",
                MethodAttributes.Public | MethodAttributes.HideBySig,
                module.TypeSystem.Void);
            helper.Parameters.Add(new ParameterDefinition("oldValue", ParameterAttributes.None, module.TypeSystem.String));
            helper.Parameters.Add(new ParameterDefinition("newValue", ParameterAttributes.None, module.TypeSystem.String));
            helper.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
            viewModel.Methods.Add(helper);

            return assembly;
        }

        static TypeDefinition CreateAttributeType(
            ModuleDefinition module,
            string attributeNamespace,
            string name,
            TypeReference attributeBase)
        {
            var attribute = new TypeDefinition(
                attributeNamespace,
                name,
                TypeAttributes.Public | TypeAttributes.Class,
                attributeBase);
            var constructor = new MethodDefinition(
                ".ctor",
                MethodAttributes.Public
                    | MethodAttributes.HideBySig
                    | MethodAttributes.SpecialName
                    | MethodAttributes.RTSpecialName,
                module.TypeSystem.Void);
            constructor.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
            attribute.Methods.Add(constructor);
            module.Types.Add(attribute);
            return attribute;
        }

        static MethodDefinition FindSetter(AssemblyDefinition assembly)
        {
            return assembly.MainModule.Types
                .Single(type => type.FullName == "FUI.Tests.SampleViewModel")
                .Methods
                .Single(method => method.Name == "set_Title");
        }

        static bool IsSetHelperCall(Instruction instruction)
        {
            return (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt)
                && instruction.Operand is MethodReference method
                && method.Name == "__Set_Title";
        }
    }
}
