extern alias RuntimeCore;
extern alias RuntimeNavigation;

using FUI.Analyzer.AttributeBinding;
using FUI.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using NUnit.Framework;
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace FUI.Generators.Tests
{
    public sealed class Phase2GeneratorAndAnalyzerTests
    {
        static CSharpCompilation CreateCompilation(string source, string assemblyName = "Phase2Probe", params MetadataReference[] extraReferences)
        {
            var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("FUI.", StringComparison.Ordinal));
            var references = platform
                .Concat(new[]
                {
                    typeof(RuntimeCore::FUI.Binding.ObservableObject).Assembly.Location,
                    typeof(RuntimeNavigation::FUI.Navigation.Route).Assembly.Location,
                })
                .Distinct()
                .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
                .Concat(extraReferences);

            return CSharpCompilation.Create(
                assemblyName + "_" + Guid.NewGuid().ToString("N"),
                new[] { CSharpSyntaxTree.ParseText(source, path: "Probe.cs") },
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        }

        static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source)
        {
            var compilation = CreateCompilation(source);
            var analyzer = new AttributeBindingAnalyzer();
            return await compilation
                .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(analyzer))
                .GetAnalyzerDiagnosticsAsync();
        }

        [Test]
        public async Task AnalyzerReportsFui0001ThroughFui0010AndPassesValidDirectionalAndListBindings()
        {
            const string source = @"
using System;
using System.Threading;
using System.Threading.Tasks;
using FUI.Binding;
using FUI.Presentation;
using FUI.Rendering;

public sealed class NonElement { public BindableProperty<string> Text { get; } }
public sealed class ForwardIntToString : IForwardValueConverter<int, string>
{
    public string Convert(int value) => value.ToString();
}
public sealed class BackwardStringToInt : IBackwardValueConverter<int, string>
{
    public int ConvertBack(string value) => int.TryParse(value, out var n) ? n : 0;
}
public sealed class WrongArgConverter : IValueConverter<bool, float>
{
    public float Convert(bool v) => v ? 1f : 0f;
    public bool ConvertBack(float v) => v > 0f;
}
public sealed class NotAConverter { }

[ViewContract(""NonObservable"")]
public partial class PlainContract { }

[ViewContract]
public partial class ZeroArgsVm : ViewModel { }

[ViewContract(""A"", ""B"", ""C"")]
public partial class ThreeArgsVm : ViewModel { }

[ViewContract(""NonPartial"")]
public class NonPartialVm : ViewModel
{
    [Bind(""Title"", nameof(ITextElement.Text))]
    public string Title { get; set; }
}

public class HandRolledItem : ObservableObject { public int Id { get; set; } }

public sealed class CustomRow : ObservableObject { }

[ViewContract(""Bad"", ""Asset"")]
public partial class BadVm : ViewModel
{
    [Bind(""A"", nameof(NonElement.Text))]
    public string P1 { get; set; }

    [Bind(""B"", nameof(IElement.Name))]
    public string P2 { get; set; }

    [Bind(""C"", nameof(ITextElement.Text), typeof(NotAConverter))]
    public string P3 { get; set; }

    [Bind(""D"", nameof(ITextElement.Text), typeof(BackwardStringToInt), BindingMode.OneWay)]
    public int P4 { get; set; }

    [Bind(""E"", nameof(ITextElement.Text), typeof(ForwardIntToString), BindingMode.OneWayToSource)]
    public int P5 { get; set; }

    [Bind(""F"", nameof(ITextElement.Text), typeof(ForwardIntToString), BindingMode.TwoWay)]
    public int P6 { get; set; }

    [Bind(""G"", nameof(ITextElement.Text))]
    public int P7 { get; set; }

    [Bind(""H"", nameof(ITextElement.Text), typeof(WrongArgConverter))]
    public string P8 { get; set; }

    [Bind(""I"", ""Text"")]
    public string P9 { get; set; }

    [Command(""J"", nameof(IToggleElement.ValueChanged))]
    public void BadCommand(string wrongArg) { }
}

[ViewContract(""Good"", ""AssetGood"")]
public partial class GoodVm : ViewModel
{
    [ObservableProperty]
    [Bind(""T1"", nameof(ITextElement.Text), typeof(ForwardIntToString), BindingMode.OneWay)]
    int forwardCount;

    [ObservableProperty]
    [Bind(""T2"", nameof(ITextElement.Text), typeof(BackwardStringToInt), BindingMode.OneWayToSource)]
    int backwardCount;

    [ObservableProperty]
    [Bind(""L1"", nameof(IListView.ItemsSource))]
    ObservableList<CustomRow> rows;

    [Command(""B1"", nameof(IButtonElement.Click))]
    public ValueTask ClickAsync(CancellationToken token) => default;

    [Command(""B2"", nameof(IToggleElement.ValueChanged))]
    public void BoolChanged(bool value) { }
}
";
            var diagnostics = await AnalyzeAsync(source);
            var ids = diagnostics.Select(d => d.Id).ToArray();

            Assert.That(ids, Does.Contain("FUI0001"));
            Assert.That(ids, Does.Contain("FUI0002"));
            Assert.That(ids.Count(id => id == "FUI0003"), Is.GreaterThanOrEqualTo(4));
            Assert.That(ids, Does.Contain("FUI0004"));
            Assert.That(ids, Does.Contain("FUI0005"));
            Assert.That(ids, Does.Contain("FUI0006"));
            Assert.That(ids, Does.Contain("FUI0007"));
            Assert.That(ids, Does.Contain("FUI0008"));
            Assert.That(ids.Count(id => id == "FUI0009"), Is.EqualTo(2));
            Assert.That(ids.Count(id => id == "FUI0010"), Is.EqualTo(1));

            var goodStartLine = source.Split('\n')
                .Select((line, index) => (line, index))
                .First(pair => pair.line.Contains("public partial class GoodVm"))
                .index;
            var goodLineDiagnostics = diagnostics.Where(d =>
                d.Location.GetLineSpan().StartLinePosition.Line >= goodStartLine).ToArray();
            Assert.That(goodLineDiagnostics, Is.Empty, string.Join("\n", goodLineDiagnostics.Select(d => d.ToString())));
        }

        [Test]
        public void GeneratorSupportsGlobalNamespaceNestedViewModelStructWithoutInequalityConstPathSlashContractStatelessConverterAndListConverter()
        {
            const string source = @"
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FUI.Binding;
using FUI.Navigation;
using FUI.Presentation;
using FUI.Rendering;

[assembly: ViewModule(""Phase2Tests.Generated"", PropertyMode = PropertyGenerationMode.Pure)]

public struct PlainPoint
{
    public int X;
    public int Y;
}

public interface IPointElement : IElement
{
    [ExternalValue]
    BindableProperty<PlainPoint> CustomExternalPoint { get; }
}

public interface IStringListElement : IElement
{
    BindableProperty<string> Text { get; }
}

public static class ElementPaths
{
    public const string Title = ""TitlePath"";
}

public sealed class StatelessIntToString : IForwardValueConverter<int, string>
{
    public string Convert(int value) => ""#"" + value;
}

public sealed class StatefulConverter : IForwardValueConverter<int, string>
{
    public int Offset { get; set; }
    public string Convert(int value) => (value + Offset).ToString();
}

public sealed class ListCountConverter : IForwardValueConverter<ObservableList<int>, string>
{
    public string Convert(ObservableList<int> list) => (list?.Count ?? 0).ToString();
}

[ViewContract(""Folder/SubView"")]
[RoutePolicy((Layer)1234)]
public partial class GlobalViewModel : ViewModel
{
    [ObservableProperty]
    [Bind(ElementPaths.Title, nameof(ITextElement.Text))]
    string title;
}

namespace NestedScope
{
    public partial class Container
    {
        [ViewContract(""NestedView"")]
        public partial class InnerViewModel : ViewModel
        {
            [ObservableProperty]
            [Bind(""Pt"", nameof(IPointElement.CustomExternalPoint), bindingMode: BindingMode.TwoWay)]
            PlainPoint point;

            [ObservableProperty]
            [Bind(""S1"", nameof(ITextElement.Text), typeof(StatelessIntToString))]
            int score;

            [ObservableProperty]
            [Bind(""S2"", nameof(ITextElement.Text), typeof(StatefulConverter))]
            int bonus;

            [ObservableProperty]
            [Bind(""Cnt"", nameof(IStringListElement.Text), typeof(ListCountConverter))]
            ObservableList<int> numbers;

            [Command(""Btn"", nameof(IButtonElement.Click))]
            public void OnClick() { }
        }
    }
}
";
            var compilation = CreateCompilation(source);
            GeneratorDriver driver = CSharpGeneratorDriver.Create(new BindingSourceGenerator().AsSourceGenerator());
            driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var genDiagnostics);
            Assert.That(genDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, string.Join("\n", genDiagnostics));

            var result = driver.GetRunResult();
            using var pe = new MemoryStream();
            var emit = output.Emit(pe);
            Assert.That(emit.Success, Is.True, string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

            var globalPropCode = result.GeneratedTrees.Single(t => t.FilePath.Contains("GlobalViewModel.PropertyChanged")).ToString();
            Assert.That(globalPropCode, Does.Not.Contain("<global namespace>"));

            var globalCtxCode = result.GeneratedTrees.Single(t => t.FilePath.Contains("GlobalViewModel") && t.FilePath.Contains("BindingContext")).ToString();
            Assert.That(globalCtxCode, Does.Contain("GlobalViewModel_Folder_SubView_BindingContext"));
            Assert.That(globalCtxCode, Does.Contain("[FUI.Infrastructure.Binding.ViewAttribute(\"Folder/SubView\")]"));

            var innerCtxCode = result.GeneratedTrees.Single(t => t.FilePath.Contains("InnerViewModel") && t.FilePath.Contains("BindingContext")).ToString();
            Assert.That(innerCtxCode, Does.Contain("EqualityComparer<PlainPoint>.Default.Equals"));
            Assert.That(innerCtxCode, Does.Contain("static readonly StatelessIntToString"));
            Assert.That(innerCtxCode, Does.Not.Contain("static readonly StatefulConverter"));
            Assert.That(innerCtxCode, Does.Contain("this._externalSources ??= new FUI.Rendering.IExternalValueSource[1]"));
            Assert.That(innerCtxCode, Does.Not.Contain("BindingContextUtility.BindingList"));
            Assert.That(innerCtxCode, Does.Contain("_cmdHandler__"));

            var routesCode = result.GeneratedTrees.Single(t => t.FilePath.Contains("Routes.g.cs")).ToString();
            Assert.That(routesCode, Does.Contain("(FUI.Navigation.Layer)(1234)"));
        }

        [Test]
        public void GeneratorResolvesCrossAssemblyBaseViewModelRequiredBeforeRouteAndPresenter()
        {
            const string sharedSource = @"
using FUI.Binding;
using FUI.Presentation;
using FUI.Rendering;

[assembly: ViewModule(""SharedModule.UI"", PropertyMode = PropertyGenerationMode.Pure)]

namespace SharedModule
{
    [ViewContract(""SharedHeaderView"")]
    public partial class SharedHeaderViewModel : ViewModel
    {
        [ObservableProperty]
        [Bind(""Header"", nameof(ITextElement.Text))]
        string header;
    }

    public sealed class SharedChildPresenter : Presenter<SharedChildViewModel> { }

    [ViewContract(""SharedChildView"")]
    public partial class SharedChildViewModel : ViewModel { }
}
";
            var sharedCompilation = CreateCompilation(sharedSource, "SharedModule");
            CSharpGeneratorDriver.Create(new BindingSourceGenerator().AsSourceGenerator())
                .RunGeneratorsAndUpdateCompilation(sharedCompilation, out var sharedOutput, out var sharedGenDiag);
            Assert.That(sharedGenDiag.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);

            using var sharedPe = new MemoryStream();
            var sharedEmit = sharedOutput.Emit(sharedPe);
            Assert.That(sharedEmit.Success, Is.True, string.Join("\n", sharedEmit.Diagnostics));
            var sharedRef = MetadataReference.CreateFromImage(sharedPe.ToArray());

            const string appSource = @"
using FUI.Binding;
using FUI.Navigation;
using FUI.Rendering;
using SharedModule;

[assembly: ViewModule(""AppModule.UI"", PropertyMode = PropertyGenerationMode.Pure)]

namespace AppModule
{
    [ViewContract(""DerivedChildView"")]
    [RoutePolicy(Layer.Panel, RequiredBefore = new[] { typeof(SharedHeaderViewModel) })]
    public partial class DerivedChildViewModel : SharedChildViewModel
    {
        [ObservableProperty]
        [Bind(""Body"", nameof(ITextElement.Text))]
        string body;
    }
}
";
            var appCompilation = CreateCompilation(appSource, "AppModule", sharedRef);
            GeneratorDriver driver = CSharpGeneratorDriver.Create(new BindingSourceGenerator().AsSourceGenerator());
            driver = driver.RunGeneratorsAndUpdateCompilation(appCompilation, out var appOutput, out var appGenDiag);
            Assert.That(appGenDiag.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, string.Join("\n", appGenDiag));

            using var appPe = new MemoryStream();
            var appEmit = appOutput.Emit(appPe);
            Assert.That(appEmit.Success, Is.True, string.Join("\n", appEmit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

            var result = driver.GetRunResult();
            var routes = result.GeneratedTrees.Single(t => t.FilePath.Contains("Routes.g.cs")).ToString();
            var propCode = result.GeneratedTrees.Single(t => t.FilePath.Contains("DerivedChildViewModel.PropertyChanged")).ToString();

            Assert.That(propCode, Does.Contain("public override void Synchronize()"));
            Assert.That(routes, Does.Contain("global::SharedModule.UI.Routes.SharedHeaderView"));
            Assert.That(routes, Does.Contain("typeof(global::SharedModule.SharedChildPresenter)")
                .Or.Contain("typeof(global::FUI.Presentation.EmptyPresenter)"));
        }

        [Test]
        public async Task ShorthandBindAndCommandInferUnambiguousTargetsAndRejectAmbiguousOnes()
        {
            const string source = @"
using System;
using System.Threading;
using System.Threading.Tasks;
using FUI.Binding;
using FUI.Presentation;
using FUI.Rendering;

[assembly: ViewModule(""ShorthandProbe.UI"", PropertyMode = PropertyGenerationMode.Pure)]

namespace ShorthandProbe
{
    public sealed class FloatToRgbaConverter : IValueConverter<float, Rgba>
    {
        public Rgba Convert(float value) => new Rgba(value, 1f, 1f, 1f);
        public float ConvertBack(Rgba value) => value.r;
    }

    public partial class ShorthandItem : ObservableObject
    {
        [ObservableProperty]
        [Bind(""ItemTitle"")]
        string label;
    }

    [ViewContract(""ShorthandPage"")]
    public partial class ShorthandViewModel : ObservableObject
    {
        [ObservableProperty]
        [Bind(""Title"")]
        string title;

        [ObservableProperty]
        [Bind(""Items"")]
        ObservableList<ShorthandItem> items;

        [ObservableProperty]
        [Bind(""ItemsScroll"")]
        ItemScrollRequest? scrollRequest;

        [ObservableProperty]
        [Bind(""TemplateHost"")]
        ProjectionTemplate template;

        [ObservableProperty]
        [Bind(""Banner"")]
        Rgba bannerTint;

        [ObservableProperty]
        [Bind(""HpFill"", typeof(FloatToRgbaConverter), BindingMode.TwoWay)]
        float hpRatio;

        [Command(""SubmitBtn"")]
        public ValueTask SubmitAsync(CancellationToken ct) => default;

        [Command(""AgreeToggle"")]
        public void OnToggleChanged(bool isOn) { }

        [Command(""VolumeSlider"")]
        public void OnSliderChanged(float value) { }

        [Command(""QualityDropdown"")]
        public void OnDropdownChanged(int index) { }

        [Command(""EvtButton"")]
        public event Action EvtTriggered;

        // 歧义与非法显式写法应触发 FUI0006
        [Bind(""AmbiguousBool"")]
        public bool AmbiguousBool { get; set; }

        [Bind(""ExplicitString"", ""Text"")]
        public string ExplicitString { get; set; }

        [Command(""AmbiguousStringCmd"")]
        public void OnInputChanged(string value) { }
    }
}
";
            var compilation = CreateCompilation(source);
            var diagnostics = await compilation
                .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new AttributeBindingAnalyzer()))
                .GetAnalyzerDiagnosticsAsync();

            var diagnosticLines = diagnostics
                .Select(d => (Id: d.Id, Line: d.Location.GetLineSpan().StartLinePosition.Line + 1))
                .ToArray();

            // 确保 3 个歧义/非法属性精确触发 FUI0006，其余推导用例零诊断
            Assert.That(diagnosticLines.Length, Is.EqualTo(3), string.Join("\n", diagnostics.Select(d => d.ToString())));
            Assert.That(diagnosticLines.All(item => item.Id == "FUI0006"), Is.True);

            // 验证针对合法部分生成的代码确实包含正确强类型要素契约
            const string validOnlySource = @"
using System;
using System.Threading;
using System.Threading.Tasks;
using FUI.Binding;
using FUI.Presentation;
using FUI.Rendering;

[assembly: ViewModule(""ShorthandValid.UI"", PropertyMode = PropertyGenerationMode.Pure)]

namespace ShorthandValid
{
    public sealed class FloatToRgbaConverter : IValueConverter<float, Rgba>
    {
        public Rgba Convert(float value) => new Rgba(value, 1f, 1f, 1f);
        public float ConvertBack(Rgba value) => value.r;
    }

    public partial class ShorthandItem : ObservableObject
    {
        [ObservableProperty]
        [Bind(""ItemTitle"")]
        string label;
    }

    [ViewContract(""ShorthandPage"")]
    public partial class ShorthandViewModel : ObservableObject
    {
        [ObservableProperty]
        [Bind(""Title"")]
        string title;

        [ObservableProperty]
        [Bind(""Items"")]
        ObservableList<ShorthandItem> items;

        [ObservableProperty]
        [Bind(""ItemsScroll"")]
        ItemScrollRequest? scrollRequest;

        [ObservableProperty]
        [Bind(""TemplateHost"")]
        ProjectionTemplate template;

        [ObservableProperty]
        [Bind(""Banner"")]
        Rgba bannerTint;

        [ObservableProperty]
        [Bind(""HpFill"", typeof(FloatToRgbaConverter), BindingMode.TwoWay)]
        float hpRatio;

        [Command(""SubmitBtn"")]
        public ValueTask SubmitAsync(CancellationToken ct) => default;

        [Command(""AgreeToggle"")]
        public void OnToggleChanged(bool isOn) { }

        [Command(""VolumeSlider"")]
        public void OnSliderChanged(float value) { }

        [Command(""QualityDropdown"")]
        public void OnDropdownChanged(int index) { }

        [Command(""EvtButton"")]
        public event Action EvtTriggered;
    }
}
";
            var validCompilation = CreateCompilation(validOnlySource);
            var validCompileErrors = validCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.That(validCompileErrors, Is.Empty, string.Join("\n", validCompileErrors.Select(d => d.ToString())));
            var validAnalyzerDiagnostics = await validCompilation
                .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new AttributeBindingAnalyzer()))
                .GetAnalyzerDiagnosticsAsync();
            Assert.That(validAnalyzerDiagnostics, Is.Empty, string.Join("\n", validAnalyzerDiagnostics));

            GeneratorDriver driver = CSharpGeneratorDriver.Create(new BindingSourceGenerator().AsSourceGenerator());
            driver = driver.RunGeneratorsAndUpdateCompilation(validCompilation, out var outputCompilation, out var genDiagnostics);
            Assert.That(genDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, string.Join("\n", genDiagnostics));

            using var pe = new MemoryStream();
            var emitResult = outputCompilation.Emit(pe);
            Assert.That(emitResult.Success, Is.True, string.Join("\n", emitResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

            var generatedTree = driver.GetRunResult().GeneratedTrees
                .Single(t => t.FilePath.Contains("ShorthandPage.BindingContext.g"))
                .ToString();
            Assert.That(generatedTree, Does.Contain("ITextElement"));
            Assert.That(generatedTree, Does.Contain("IListView"));
            Assert.That(generatedTree, Does.Contain("BindingContextUtility.BindingList"));
            Assert.That(generatedTree, Does.Contain("IProjectionTemplateElement"));
            Assert.That(generatedTree, Does.Contain("IGraphicElement"));
            Assert.That(generatedTree, Does.Contain("IButtonElement"));
            Assert.That(generatedTree, Does.Contain("IToggleElement"));
            Assert.That(generatedTree, Does.Contain("ISliderElement"));
            Assert.That(generatedTree, Does.Contain("IDropdownElement"));
        }
    }
}
