using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using System.Linq;
using FUI.Generators;

namespace FUI.Analyzer.AttributeBinding
{
    /// <summary>
    /// 实现 ViewModel 继承关系、partial 声明和 ViewContract 参数的分析规则。
    /// </summary>
    public partial class AttributeBindingAnalyzer
    {
        /// <summary>
        /// 可观察对象必须为 partial
        /// </summary>
        static readonly DiagnosticDescriptor ObservableObjectMustBePartialRule = Utility.CreateAttributeBindingRule(
            RuleIds.ObservableObjectMustBePartialRuleId,
            "ObservableObject '{0}' must be declared as 'partial'.");

        /// <summary>
        /// 绑定的对象不是ObservableObject
        /// </summary>
        static readonly DiagnosticDescriptor BindingObjectNotObservableObjectRule = Utility.CreateAttributeBindingRule(
            RuleIds.BindingObjectNotObservableObjectRuleId,
            "Target object '{0}' not 'FUI.Binding.ObservableObject'.");

        /// <summary>
        /// 绑定的对象参数数量不是1或2
        /// </summary>
        static readonly DiagnosticDescriptor BindingObjectArgsCountNotOneRule = Utility.CreateAttributeBindingRule(
            RuleIds.BindingObjectArgsCountNotOneRuleId,
            "ViewContract attribute args count must be 1 or 2, but got {0}.");

        /// <summary>
        /// 绑定对象规则
        /// </summary>
        static readonly DiagnosticDescriptor[] BindingObjectRules = new DiagnosticDescriptor[]
        {
            ObservableObjectMustBePartialRule,
            BindingObjectNotObservableObjectRule,
            BindingObjectArgsCountNotOneRule,
        };

        void AnalyzeClass(SyntaxNodeAnalysisContext context)
        {
            if (!(context.Node is ClassDeclarationSyntax classDeclaration))
            {
                return;
            }

            var attributes = classDeclaration.AttributeLists.SelectMany((list) => list.Attributes);
            foreach (var attribute in attributes)
            {
                if (context.SemanticModel.GetTypeInfo(attribute).Type.IsType(typeof(FUI.Binding.ViewContractAttribute)))
                {
                    AnalyzeClassAttribute(context, classDeclaration, attribute);
                }
            }

            // 规则：使用 FUI 绑定特性的可观察对象必须声明为 partial，每个类声明最多报告一次。
            var typeSymbol = context.SemanticModel.GetDeclaredSymbol(classDeclaration) as INamedTypeSymbol;
            if (typeSymbol == null || !typeSymbol.IsObservableObject())
            {
                return;
            }

            var fullName = typeSymbol.ToDisplayString();
            if (fullName == "FUI.Binding.ObservableObject"
                || fullName == "FUI.Presentation.ViewModel"
                || fullName == "FUI.Presentation.EmptyViewModel")
            {
                return;
            }

            if (!classDeclaration.IsObservableObject())
            {
                return;
            }

            if (!classDeclaration.Modifiers.Any(m => m.IsKind(SyntaxKind.PartialKeyword)))
            {
                var diagnostic = Diagnostic.Create(
                    ObservableObjectMustBePartialRule,
                    classDeclaration.Identifier.GetLocation(),
                    fullName);
                context.ReportDiagnostic(diagnostic);
            }
        }

        /// <summary>
        /// 分析类型的绑定标签是否合法
        /// </summary>
        void AnalyzeClassAttribute(SyntaxNodeAnalysisContext context, ClassDeclarationSyntax classDeclaration, AttributeSyntax attribute)
        {
            var symbol = context.SemanticModel.GetDeclaredSymbol(classDeclaration);

            if (!(symbol is INamedTypeSymbol namedType))
            {
                return;
            }

            if (!namedType.IsObservableObject())
            {
                var diagnostic = Diagnostic.Create(BindingObjectNotObservableObjectRule, attribute.GetLocation(), namedType.ToString());
                context.ReportDiagnostic(diagnostic);
                return;
            }

            var argsCount = attribute.ArgumentList?.Arguments.Count ?? 0;
            if (argsCount < 1 || argsCount > 2)
            {
                var diagnostic = Diagnostic.Create(BindingObjectArgsCountNotOneRule, attribute.GetLocation(), argsCount);
                context.ReportDiagnostic(diagnostic);
            }
        }
    }
}
