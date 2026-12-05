using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using System;
using System.Linq;
using FUI.Generators;

namespace FUI.Analyzer.AttributeBinding
{
    /// <summary>
    /// 实现属性绑定目标、类型转换和 nameof 用法的分析规则。
    /// </summary>
    public partial class AttributeBindingAnalyzer
    {
        #region Rules
        /// <summary>
        /// 绑定目标组件非FUI.Rendering.IElement
        /// </summary>
        static readonly DiagnosticDescriptor TargetNotElementRule = Utility.CreateAttributeBindingRule(
            RuleIds.TargetNotElementRuleId,
            "Target '{0}' not 'FUI.Rendering.IElement'");

        /// <summary>
        /// 绑定目标属性非 FUI.Binding.BindableProperty
        /// </summary>
        static readonly DiagnosticDescriptor TargetPropertyNotBindableRule = Utility.CreateAttributeBindingRule(
            RuleIds.TargetPropertyNotBindableRuleId,
            "Target property '{0}' not 'FUI.Binding.BindableProperty<>'.");

        /// <summary>
        /// 设置的转换器非 FUI.Binding.IValueConverter
        /// </summary>
        static readonly DiagnosticDescriptor ConverterNotIConverterRule = Utility.CreateAttributeBindingRule(
            RuleIds.ConverterNotIConverterRuleId,
            "Converter '{0}' not 'FUI.Binding.IValueConverter<,>'.");

        /// <summary>
        /// 没有转换器的时候 源属性无法转换成目标属性值类型
        /// </summary>
        static readonly DiagnosticDescriptor PropertyToTargetWithoutConverterRule = Utility.CreateAttributeBindingRule(
            RuleIds.PropertyToTargetWithoutConverterRuleId,
            "Can not convert property type '{0}' to target value type '{1}', Please consider using a 'ValueConverter' or changing the property type.");

        /// <summary>
        /// 有转换器的时候 源属性无法转换成转换器源类型 或 转换器目标类型无法转换成目标属性值类型
        /// </summary>
        static readonly DiagnosticDescriptor PropertyToTargetWithConverterRule = Utility.CreateAttributeBindingRule(
            RuleIds.PropertyToTargetWithConverterRuleId,
            "Can not convert property type '{0}' to converter source type '{1}' or converter target type '{2}' to target value type '{3}'.");

        /// <summary>
        /// 设置目标的时候必须通过nameof来赋值  以防止直接用字符串赋值而无法解析到对应的类型信息
        /// </summary>
        static readonly DiagnosticDescriptor TargetMustBeNameOfRule = Utility.CreateAttributeBindingRule(
            RuleIds.TargetMustBeNameOfRuleId,
            "The target must be assigned a value using 'nameof(Element.Property)'.");
        #endregion

        /// <summary>
        /// 属性绑定规则
        /// </summary>
        static readonly DiagnosticDescriptor[] PropertyBindingRules = new  DiagnosticDescriptor[]
        {
            TargetNotElementRule,
            TargetPropertyNotBindableRule,
            ConverterNotIConverterRule,
            PropertyToTargetWithoutConverterRule,
            PropertyToTargetWithConverterRule,
            TargetMustBeNameOfRule,
        };

        /// <summary>
        /// 分析一个属性的绑定标签是否合法
        /// </summary>
        void AnalyzeProperty(SyntaxNodeAnalysisContext context)
        {
            if (!(context.Node is PropertyDeclarationSyntax property))
            {
                return;
            }

            var propertyType = context.SemanticModel.GetTypeInfo(property.Type).Type;
            var attributes = property.AttributeLists.SelectMany((list) => list.Attributes);
            foreach (var attribute in attributes)
            {
                if (context.SemanticModel.GetTypeInfo(attribute).Type.IsType(typeof(FUI.Binding.BindAttribute)))
                {
                    AnalyzePropertyAttribute(context, propertyType, attribute);
                }
            }
        }

        /// <summary>
        /// 分析标记 [ObservableProperty] 的字段上的绑定标签是否合法
        /// </summary>
        void AnalyzeField(SyntaxNodeAnalysisContext context)
        {
            if (!(context.Node is FieldDeclarationSyntax field))
            {
                return;
            }

            if (!FUI.Generators.Utility.HasAttribute(field.AttributeLists, "ObservableProperty", "ObservablePropertyAttribute"))
            {
                return;
            }

            var fieldType = context.SemanticModel.GetTypeInfo(field.Declaration.Type).Type;
            var attributes = field.AttributeLists.SelectMany((list) => list.Attributes);
            foreach (var attribute in attributes)
            {
                if (context.SemanticModel.GetTypeInfo(attribute).Type.IsType(typeof(FUI.Binding.BindAttribute)))
                {
                    AnalyzePropertyAttribute(context, fieldType, attribute);
                }
            }
        }

        /// <summary>
        /// 分析成员绑定标签是否合法
        /// </summary>
        void AnalyzePropertyAttribute(SyntaxNodeAnalysisContext context, ITypeSymbol propertyType, AttributeSyntax attribute)
        {
            var bindingMode = GetBindingMode(context.SemanticModel, attribute);
            var converter = GetConverterInfo(context, attribute, bindingMode);
            var targetPropertyType = GetTargetPropertyType(context, attribute, propertyType, converter);

            if (propertyType == null || targetPropertyType == null)
            {
                return;
            }

            if (!converter.hasConverter
                && bindingMode == BindingMode.OneWay
                && propertyType.IsObservableList()
                && targetPropertyType.IsObservableList())
            {
                return;
            }

            var needsForward = bindingMode.HasFlag(BindingMode.OneWay);
            var needsBackward = bindingMode.HasFlag(BindingMode.OneWayToSource);

            if (!converter.hasConverter)
            {
                if (needsForward && !context.Compilation.CanConvertTo(propertyType, targetPropertyType))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        PropertyToTargetWithoutConverterRule,
                        attribute.GetLocation(),
                        propertyType,
                        targetPropertyType));
                    return;
                }

                if (needsBackward && !context.Compilation.CanConvertTo(targetPropertyType, propertyType))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        PropertyToTargetWithoutConverterRule,
                        attribute.GetLocation(),
                        targetPropertyType,
                        propertyType));
                }
                return;
            }

            if (!converter.isValid)
            {
                return;
            }

            if (needsForward
                && (!context.Compilation.CanConvertTo(propertyType, converter.forwardSource)
                    || !context.Compilation.CanConvertTo(converter.forwardTarget, targetPropertyType)))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    PropertyToTargetWithConverterRule,
                    attribute.GetLocation(),
                    propertyType,
                    converter.forwardSource,
                    converter.forwardTarget,
                    targetPropertyType));
                return;
            }

            if (needsBackward
                && (!context.Compilation.CanConvertTo(targetPropertyType, converter.backwardTarget)
                    || !context.Compilation.CanConvertTo(converter.backwardSource, propertyType)))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    PropertyToTargetWithConverterRule,
                    attribute.GetLocation(),
                    targetPropertyType,
                    converter.backwardTarget,
                    converter.backwardSource,
                    propertyType));
            }
        }

        static BindingMode GetBindingMode(SemanticModel semanticModel, AttributeSyntax attribute)
        {
            if (attribute?.ArgumentList == null)
            {
                return BindingMode.OneWay;
            }

            foreach (var arg in attribute.ArgumentList.Arguments)
            {
                var argType = semanticModel.GetTypeInfo(arg.Expression).Type;
                if (argType != null && argType.ToDisplayString() == "FUI.Binding.BindingMode")
                {
                    var constValue = semanticModel.GetConstantValue(arg.Expression);
                    if (constValue.HasValue && constValue.Value != null)
                    {
                        return (BindingMode)Convert.ToInt32(constValue.Value);
                    }
                }
            }

            return BindingMode.OneWay;
        }

        /// <summary>
        /// 获取绑定目标属性的类型信息
        /// </summary>
        ITypeSymbol GetTargetPropertyTypeInfo(
            SyntaxNodeAnalysisContext context,
            AttributeSyntax attribute,
            out MemberAccessExpressionSyntax memberAccess,
            bool emitMissingTargetDiagnostic = true)
        {
            memberAccess = null;
            if (attribute.ArgumentList == null)
            {
                return null;
            }

            var targetArgs = attribute.ArgumentList.Arguments
                .FirstOrDefault((item) => item.Expression is InvocationExpressionSyntax invocation
                && invocation.Expression.ToString() == "nameof");

            if (targetArgs == null)
            {
                if (emitMissingTargetDiagnostic)
                {
                    var diagnostic = Diagnostic.Create(TargetMustBeNameOfRule, attribute.GetLocation());
                    context.ReportDiagnostic(diagnostic);
                }
                return null;
            }

            var targetInvocationArgs = targetArgs.Expression as InvocationExpressionSyntax;
            memberAccess = targetInvocationArgs.ArgumentList.Arguments.FirstOrDefault()?.Expression as MemberAccessExpressionSyntax
                ?? targetInvocationArgs.ArgumentList.Arguments.FirstOrDefault()?.ChildNodes().OfType<MemberAccessExpressionSyntax>().FirstOrDefault();
            if (memberAccess == null)
            {
                return null;
            }

            var elementTypeSymbol = context.SemanticModel.GetSymbolInfo(memberAccess.Expression).Symbol as INamedTypeSymbol
                ?? context.SemanticModel.GetTypeInfo(memberAccess.Expression).Type as INamedTypeSymbol;

            if (elementTypeSymbol == null || !elementTypeSymbol.Extends(typeof(FUI.Rendering.IElement)))
            {
                var diagnostic = Diagnostic.Create(TargetNotElementRule, memberAccess.Expression.GetLocation(), elementTypeSymbol ?? (object)"<unknown>");
                context.ReportDiagnostic(diagnostic);
                return null;
            }

            var elementPath = FUI.Analyzer.Utility.FindFirstStringConstantArgument(context.SemanticModel, attribute);
            if (string.IsNullOrEmpty(elementPath))
            {
                return null;
            }

            var memberType = context.SemanticModel.GetTypeInfo(memberAccess.Name).Type;
            if (memberType == null)
            {
                var symbol = context.SemanticModel.GetSymbolInfo(memberAccess).Symbol;
                memberType = (symbol as IPropertySymbol)?.Type ?? (symbol as IFieldSymbol)?.Type;
            }

            return memberType;
        }

        /// <summary>
        /// 获取目标绑定属性的值类型
        /// </summary>
        ITypeSymbol GetTargetPropertyType(
            SyntaxNodeAnalysisContext context,
            AttributeSyntax attribute,
            ITypeSymbol propertyType,
            (bool hasConverter, bool isValid, ITypeSymbol forwardSource, ITypeSymbol forwardTarget, ITypeSymbol backwardSource, ITypeSymbol backwardTarget) converter)
        {
            ITypeSymbol targetPropertyType = null;
            MemberAccessExpressionSyntax memberAccess = null;

            if (BindingInference.IsShorthandBindAttribute(context.SemanticModel, attribute))
            {
                targetPropertyType = GetTargetPropertyTypeInfo(context, attribute, out memberAccess, emitMissingTargetDiagnostic: false);
                if (targetPropertyType == null)
                {
                    if (converter.hasConverter && !converter.isValid)
                    {
                        return null;
                    }

                    var elementPath = FUI.Analyzer.Utility.FindFirstStringConstantArgument(context.SemanticModel, attribute);
                    if (string.IsNullOrEmpty(elementPath))
                    {
                        return null;
                    }

                    var effectiveValueType = converter.hasConverter
                        ? (converter.forwardTarget ?? converter.backwardTarget)
                        : propertyType;

                    if (BindingInference.TryInferPropertyTarget(
                        context.Compilation,
                        effectiveValueType,
                        out _,
                        out var inferredProperty))
                    {
                        targetPropertyType = inferredProperty.Type;
                    }
                    else
                    {
                        context.ReportDiagnostic(Diagnostic.Create(TargetMustBeNameOfRule, attribute.GetLocation()));
                        return null;
                    }
                }
            }
            else
            {
                targetPropertyType = GetTargetPropertyTypeInfo(context, attribute, out memberAccess);
            }

            if (targetPropertyType == null)
            {
                return null;
            }

            if (!targetPropertyType.IsBindableProperty(out var targetValueType))
            {
                var location = memberAccess != null ? memberAccess.Name.GetLocation() : attribute.GetLocation();
                var diagnostic = Diagnostic.Create(TargetPropertyNotBindableRule, location, targetPropertyType);
                context.ReportDiagnostic(diagnostic);
                return null;
            }

            return targetValueType;
        }

        /// <summary>
        /// 解析与验证值转换器支持的绑定方向及源/目标类型。
        /// </summary>
        (bool hasConverter, bool isValid, ITypeSymbol forwardSource, ITypeSymbol forwardTarget, ITypeSymbol backwardSource, ITypeSymbol backwardTarget)
            GetConverterInfo(SyntaxNodeAnalysisContext context, AttributeSyntax attribute, BindingMode bindingMode)
        {
            var converterTypeOf = attribute.ArgumentList?.Arguments
                .FirstOrDefault((item) => item.Expression is TypeOfExpressionSyntax);

            if (converterTypeOf == null)
            {
                return default;
            }

            var typeofExpression = converterTypeOf.Expression as TypeOfExpressionSyntax;
            var typeInfo = context.SemanticModel.GetTypeInfo(typeofExpression.Type);
            var converterType = typeInfo.Type;
            if (converterType == null)
            {
                return (true, false, null, null, null, null);
            }

            var needsForward = bindingMode.HasFlag(BindingMode.OneWay);
            var needsBackward = bindingMode.HasFlag(BindingMode.OneWayToSource);
            var hasForward = converterType.TryGetForwardValueConverter(out var forwardSource, out var forwardTarget);
            var hasBackward = converterType.TryGetBackwardValueConverter(out var backwardSource, out var backwardTarget);

            if ((needsForward && !hasForward) || (needsBackward && !hasBackward))
            {
                var diagnostic = Diagnostic.Create(ConverterNotIConverterRule, typeofExpression.Type.GetLocation(), converterType);
                context.ReportDiagnostic(diagnostic);
                return (true, false, null, null, null, null);
            }

            return (true, true, forwardSource, forwardTarget, backwardSource, backwardTarget);
        }
    }
}
