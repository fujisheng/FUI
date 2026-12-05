using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using System.Linq;
using FUI.Generators;

namespace FUI.Analyzer.AttributeBinding
{
    /// <summary>
    /// 实现命令绑定声明的参数类型分析规则。
    /// </summary>
    public partial class AttributeBindingAnalyzer
    {
        /// <summary>
        /// 命令参数不匹配
        /// </summary>
        static readonly DiagnosticDescriptor CommandParameterMismatchRule = Utility.CreateAttributeBindingRule(
        RuleIds.CommandParameterMismatchRuleId,
        "Command parameter mismatch, expected '{0}' but got '{1}'.");

        /// <summary>
        /// 命令绑定规则
        /// </summary>
        static readonly DiagnosticDescriptor[] CommandBindingRules = new DiagnosticDescriptor[]
        {
            CommandParameterMismatchRule,
        };

        /// <summary>
        /// 分析一个事件字段
        /// </summary>
        /// <param name="context"></param>
        void AnalyzeEventField(SyntaxNodeAnalysisContext context)
        {
            if(!(context.Node is EventFieldDeclarationSyntax eventField))
            {
                return;
            }

            var attributes = eventField.AttributeLists.SelectMany((list) => list.Attributes);
            foreach(var attribute in attributes)
            {
                if (context.SemanticModel.GetTypeInfo(attribute).Type.IsType(typeof(FUI.Binding.CommandAttribute)))
                {
                    var type = eventField.Declaration.Type;
                    var typeInfo = context.SemanticModel.GetTypeInfo(type);
                    if (!(typeInfo.Type is INamedTypeSymbol namedType))
                    {
                        continue;
                    }

                    AnalyzeCommandAttribute(context, attribute, namedType.TypeArguments.ToArray());
                }
            }
        }

        /// <summary>
        /// 分析一个方法
        /// </summary>
        /// <param name="context"></param>
        void AnalyzeMethod(SyntaxNodeAnalysisContext context)
        {
            if (!(context.Node is MethodDeclarationSyntax method))
            {
                return;
            }

            var attributes = method.AttributeLists.SelectMany((list) => list.Attributes);

            foreach (var attribute in attributes)
            {
                if (context.SemanticModel.GetTypeInfo(attribute).Type.IsType(typeof(FUI.Binding.CommandAttribute)))
                {
                    var methodParameter = method.ParameterList == null
                        ? System.Array.Empty<ITypeSymbol>()
                        : method.ParameterList.Parameters
                            .Select(parameter => context.SemanticModel.GetTypeInfo(parameter.Type).Type)
                            .Where((type, index) => index != method.ParameterList.Parameters.Count - 1
                                || type?.ToDisplayString() != "System.Threading.CancellationToken")
                            .ToArray();
                    AnalyzeCommandAttribute(context, attribute, methodParameter);
                }
            }
        }

        /// <summary>
        /// 分析一个命令绑定是否合法
        /// </summary>
        /// <param name="context"></param>
        /// <param name="attribute"></param>
        /// <param name="param"></param>
        void AnalyzeCommandAttribute(SyntaxNodeAnalysisContext context, AttributeSyntax attribute, params ITypeSymbol[] param)
        {
            ITypeSymbol targetPropertyType;
            if (BindingInference.IsShorthandCommandAttribute(context.SemanticModel, attribute))
            {
                targetPropertyType = GetTargetPropertyTypeInfo(context, attribute, out _, emitMissingTargetDiagnostic: false);
                if (targetPropertyType == null)
                {
                    var elementPath = FUI.Analyzer.Utility.FindFirstStringConstantArgument(context.SemanticModel, attribute);
                    if (string.IsNullOrEmpty(elementPath))
                    {
                        return;
                    }

                    if (BindingInference.TryInferCommandTarget(context.Compilation, param, out _, out var inferredCommandProperty))
                    {
                        targetPropertyType = inferredCommandProperty.Type;
                    }
                    else
                    {
                        context.ReportDiagnostic(Diagnostic.Create(TargetMustBeNameOfRule, attribute.GetLocation()));
                        return;
                    }
                }
            }
            else
            {
                targetPropertyType = GetTargetPropertyTypeInfo(context, attribute, out _);
            }

            if (targetPropertyType == null || !targetPropertyType.IsCommand(out var targetTypeArguments))
            {
                return;
            }

            var expectedArgs = targetTypeArguments.ToArray();
            if (!CompareTypes(context.Compilation, param, expectedArgs))
            {
                var diagnostic = Diagnostic.Create(CommandParameterMismatchRule, attribute.GetLocation(), GetArgumentsString(expectedArgs), GetArgumentsString(param));
                context.ReportDiagnostic(diagnostic);
            }
        }

        string GetArgumentsString(ITypeSymbol[] symbols)
        {
            return $"({string.Join(", ", symbols.Select((symbol) => symbol.ToString()))})";
        }

        bool CompareTypes(Compilation compilation, ITypeSymbol[] methodParameters, ITypeSymbol[] commandArguments)
        {
            if (methodParameters.Length != commandArguments.Length)
            {
                return false;
            }

            for (int i = 0; i < methodParameters.Length; i++)
            {
                var methodParam = methodParameters[i];
                var commandArg = commandArguments[i];
                if (methodParam == null || commandArg == null)
                {
                    return false;
                }

                if (!SymbolEqualityComparer.Default.Equals(methodParam, commandArg)
                    && !compilation.CanConvertTo(commandArg, methodParam))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
