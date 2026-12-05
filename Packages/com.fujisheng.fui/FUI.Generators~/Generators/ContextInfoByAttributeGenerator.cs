using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FUI.Generators
{
    /// <summary>
    /// 通过特性分析生成绑定上下文信息
    /// </summary>
    public class ContextInfoByAttributeGenerator : IContextInfoGenerator
    {
        public List<BindingManifest> Generate(Compilation compilation, ClassDeclarationSyntax classDeclaration)
        {
            var semanticModel = compilation.GetSemanticModel(classDeclaration.SyntaxTree);
            var typeSymbol = semanticModel.GetDeclaredSymbol(classDeclaration) as INamedTypeSymbol;

            var contexts = new List<BindingManifest>();
            if (typeSymbol == null || !typeSymbol.IsObservableObject())
            {
                return contexts;
            }

            var declarations = Utility.GetSourceDeclarations(typeSymbol);
            AttributeSyntax attribute = null;
            SemanticModel attributeSemanticModel = null;
            foreach (var declaration in declarations)
            {
                if (!Utility.TryGetViewBindingAttribute(declaration.AttributeLists, out attribute))
                {
                    continue;
                }

                attributeSemanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
                break;
            }

            contexts.Add(CreateContext(compilation, typeSymbol, declarations, attributeSemanticModel, attribute));
            return contexts;
        }

        /// <summary>
        /// 创建一个绑定上下文配置
        /// </summary>
        /// <param name="bindingInfo">配置</param>
        /// <param name="semanticModel">语义模型</param>
        /// <param name="classDeclaration">类定义节点</param>
        /// <param name="attribute">特性节点</param>
        BindingManifest CreateContext(
            Compilation compilation,
            INamedTypeSymbol type,
            IReadOnlyList<ClassDeclarationSyntax> declarations,
            SemanticModel attributeSemanticModel,
            AttributeSyntax attribute)
        {
            var bindingContext = new BindingManifest();

            bindingContext.viewModelType = type.ToString();
            bindingContext.viewModelShortName = type.Name;
            bindingContext.viewModelNamespace = Utility.GetNamespaceDisplay(type);
            bindingContext.containingTypes = Utility.GetContainingTypeHeaders(type);
            var baseType = type.BaseType;
            if (baseType != null && baseType.NeedGenerateBindingContext())
            {
                bindingContext.baseViewModelType = baseType.ToString();
                bindingContext.baseViewModelShortName = baseType.Name;
                bindingContext.baseViewName = GetBaseViewName(baseType);
                bindingContext.baseViewModelNamespace = Utility.GetNamespaceDisplay(baseType);
            }

            if (attribute == null)
            {
                bindingContext.viewName = string.Empty;
            }
            else
            {
                // 允许常量字符串或字面量作为视图名称
                var firstArg = attribute.ArgumentList != null && attribute.ArgumentList.Arguments.Count > 0
                    ? attribute.ArgumentList.Arguments[0].Expression
                    : null;
                var constViewName = GetStringConstant(attributeSemanticModel, firstArg);
                bindingContext.viewName = constViewName ?? string.Empty;
            }

            foreach (var classDeclaration in declarations)
            {
                var semanticModel = compilation.GetSemanticModel(classDeclaration.SyntaxTree);
                foreach (var property in classDeclaration.Members.OfType<PropertyDeclarationSyntax>())
                {
                    if (!Utility.TryGetPropertyBindingAttributes(property.AttributeLists, out var propertyAttributes))
                    {
                        continue;
                    }

                    foreach (var propertyAttribute in propertyAttributes)
                    {
                        var propertyBindingInfo = CreatePropertyBindingInfo(semanticModel, classDeclaration, property, propertyAttribute);
                        if (propertyBindingInfo != null)
                        {
                            bindingContext.properties.Add(propertyBindingInfo);
                        }
                    }
                }

                foreach (var field in classDeclaration.Members.OfType<FieldDeclarationSyntax>())
                {
                    if (!Utility.HasAttribute(
                            field.AttributeLists,
                            "ObservableProperty",
                            "ObservablePropertyAttribute")
                        || !Utility.TryGetPropertyBindingAttributes(field.AttributeLists, out var fieldAttributes))
                    {
                        continue;
                    }

                    foreach (var variable in field.Declaration.Variables)
                    {
                        foreach (var fieldAttribute in fieldAttributes)
                        {
                            var fieldBindingInfo = CreateFieldBindingInfo(
                                semanticModel,
                                field,
                                variable,
                                fieldAttribute);
                            if (fieldBindingInfo != null)
                            {
                                bindingContext.properties.Add(fieldBindingInfo);
                            }
                        }
                    }
                }

                foreach (var member in classDeclaration.Members)
                {
                    if (!Utility.TryGetCommandAttributes(member.AttributeLists, out var commandAttributes))
                    {
                        continue;
                    }

                    foreach (var commandAttribute in commandAttributes)
                    {
                        var commandBindingInfo = CreateCommand(semanticModel, classDeclaration, member, commandAttribute);
                        if (commandBindingInfo != null)
                        {
                            bindingContext.commands.Add(commandBindingInfo);
                        }
                    }
                }
            }

            return bindingContext;
        }

        /// <summary>
        /// 创建属性绑定配置文件
        /// </summary>
        /// <param name="semanticModel">语义模型</param>
        /// <param name="clazz">类定义节点</param>
        /// <param name="property">属性定义节点</param>
        /// <param name="propertyAttribute">属性特性节点</param>
        /// <returns></returns>
        PropertyBindingDescriptor CreatePropertyBindingInfo(SemanticModel semanticModel, ClassDeclarationSyntax clazz, PropertyDeclarationSyntax property, AttributeSyntax propertyAttribute)
        {
            var propertyType = semanticModel.GetTypeInfo(property.Type).Type;
            var bindingMode = CreateBindingModeInfo(semanticModel, propertyAttribute);
            var converterInfo = CreateConverterInfo(semanticModel, propertyAttribute, bindingMode, out var converterTargetType);
            var targetInfo = CreateTargetInfo(semanticModel, propertyAttribute, converterTargetType ?? propertyType, out var elementTypeSymbol);
            var propertyInfo = CreatePropertyInfo(semanticModel, property, elementTypeSymbol, converterInfo != null);

            if (propertyInfo == null || targetInfo == null)
            {
                return null;
            }

            return new PropertyBindingDescriptor
            {
                propertyInfo = propertyInfo,
                converterInfo = converterInfo,
                targetInfo = targetInfo,
                bindingMode = bindingMode,
            };
        }

        PropertyBindingDescriptor CreateFieldBindingInfo(
            SemanticModel semanticModel,
            FieldDeclarationSyntax field,
            VariableDeclaratorSyntax variable,
            AttributeSyntax bindAttribute)
        {
            var propertyType = semanticModel.GetTypeInfo(field.Declaration.Type).Type;
            if (propertyType == null)
            {
                return null;
            }

            var bindingMode = CreateBindingModeInfo(semanticModel, bindAttribute);
            var converterInfo = CreateConverterInfo(semanticModel, bindAttribute, bindingMode, out var converterTargetType);
            var targetInfo = CreateTargetInfo(semanticModel, bindAttribute, converterTargetType ?? propertyType, out var elementTypeSymbol);
            var propertyInfo = new SourcePropertyDescriptor
            {
                name = ToPropertyName(variable.Identifier.ValueText),
                type = propertyType.ToString(),
                isList = IsListElementBinding(propertyType, elementTypeSymbol, converterInfo != null),
                location = variable.GetLocation().ToLocationInfo(),
            };
            if (string.IsNullOrEmpty(propertyInfo.name) || targetInfo == null)
            {
                return null;
            }

            return new PropertyBindingDescriptor
            {
                propertyInfo = propertyInfo,
                converterInfo = converterInfo,
                targetInfo = targetInfo,
                bindingMode = bindingMode,
            };
        }

        static bool IsListElementBinding(ITypeSymbol propertyType, ITypeSymbol elementTypeSymbol, bool hasConverter)
        {
            if (hasConverter || propertyType == null || !propertyType.IsObservableList())
            {
                return false;
            }

            return elementTypeSymbol != null && elementTypeSymbol.Extends(typeof(FUI.Rendering.IListView));
        }

        static string GetBaseViewName(INamedTypeSymbol baseType)
        {
            var viewContractName = baseType.GetAttributes()
                .FirstOrDefault(item => item.AttributeClass?.ToString() == "FUI.Binding.ViewContractAttribute"
                    || item.AttributeClass?.ToString() == "FUI.Binding.ViewContract")
                ?.ConstructorArguments.FirstOrDefault().Value?.ToString();
            if (!string.IsNullOrEmpty(viewContractName))
            {
                return viewContractName;
            }

            foreach (var nested in baseType.GetTypeMembers())
            {
                if (!nested.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "FUI.Infrastructure.Binding.ViewModelAttribute"))
                {
                    continue;
                }

                var viewAttr = nested.GetAttributes()
                    .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "FUI.Infrastructure.Binding.ViewAttribute");
                if (viewAttr != null)
                {
                    return viewAttr.ConstructorArguments.FirstOrDefault().Value?.ToString() ?? string.Empty;
                }
            }

            return null;
        }

        static string ToPropertyName(string fieldName)
        {
            var trimmed = fieldName?.TrimStart('_');
            if (string.IsNullOrEmpty(trimmed))
            {
                return string.Empty;
            }

            return char.ToUpperInvariant(trimmed[0]) + trimmed.Substring(1);
        }

        /// <summary>
        /// 创建属性信息
        /// </summary>
        SourcePropertyDescriptor CreatePropertyInfo(
            SemanticModel semanticModel,
            PropertyDeclarationSyntax property,
            ITypeSymbol elementTypeSymbol,
            bool hasConverter)
        {
            var propertyName = property.Identifier.Text;
            var propertyType = semanticModel.GetTypeInfo(property.Type).Type;

            return new SourcePropertyDescriptor
            {
                name = propertyName,
                type = propertyType.ToString(),
                isList = IsListElementBinding(propertyType, elementTypeSymbol, hasConverter),
                location = property.GetLocation().ToLocationInfo(),
            };
        }

        /// <summary>
        /// 创建目标信息
        /// </summary>
        ElementTargetDescriptor CreateTargetInfo(
            SemanticModel semanticModel,
            AttributeSyntax attribute,
            ITypeSymbol effectiveValueType,
            out ITypeSymbol elementTypeSymbol)
        {
            elementTypeSymbol = null;
            if (attribute?.ArgumentList == null)
            {
                return null;
            }

            //解析nameof 说明是绑定到某个element的某个属性
            var targetArgs = attribute.ArgumentList.Arguments
                .FirstOrDefault((item) => item.Expression is InvocationExpressionSyntax invocation
                && invocation.Expression.ToString() == "nameof");
            var targetInvocationArgs = targetArgs == null ? null : targetArgs.Expression as InvocationExpressionSyntax;

            // 查找字符串常量/字面量作为元素路径
            string elementPath = FindStringConstantArgument(semanticModel, attribute);
            if (string.IsNullOrEmpty(elementPath))
            {
                return null;
            }

            string elementType = string.Empty;
            string targetPropertyName = string.Empty;
            string targetPropertyType = string.Empty;
            string targetPropertyValueType = string.Empty;
            ITypeSymbol resolvedType = null;
            IPropertySymbol targetPropSymbol = null;

            if (targetInvocationArgs != null && targetInvocationArgs.ArgumentList.Arguments.Count > 0)
            {
                var firstNameofArg = targetInvocationArgs.ArgumentList.Arguments[0];
                var memberAccess = firstNameofArg.Expression as MemberAccessExpressionSyntax
                    ?? firstNameofArg.ChildNodes().OfType<MemberAccessExpressionSyntax>().FirstOrDefault();
                if (memberAccess == null)
                {
                    return null;
                }

                var sm = semanticModel.GetSymbolInfo(memberAccess.Expression);
                if (sm.Symbol is ITypeSymbol typeSymbol)
                {
                    elementTypeSymbol = typeSymbol;
                    elementType = typeSymbol.ToString();
                }

                var typeInfo = semanticModel.GetTypeInfo(memberAccess);
                targetPropertyName = memberAccess.Name.ToString();
                resolvedType = typeInfo.Type
                    ?? (semanticModel.GetSymbolInfo(memberAccess).Symbol as IPropertySymbol)?.Type
                    ?? (semanticModel.GetSymbolInfo(memberAccess).Symbol as IFieldSymbol)?.Type;
                targetPropSymbol = semanticModel.GetSymbolInfo(memberAccess).Symbol as IPropertySymbol
                    ?? BindingInference.FindPropertyOnHierarchy(elementTypeSymbol as INamedTypeSymbol, targetPropertyName);
            }
            else if (BindingInference.IsShorthandBindAttribute(semanticModel, attribute)
                && BindingInference.TryInferPropertyTarget(
                    semanticModel.Compilation,
                    effectiveValueType,
                    out var inferredElementType,
                    out var inferredProperty))
            {
                elementTypeSymbol = inferredElementType;
                elementType = inferredElementType.ToString();
                targetPropertyName = inferredProperty.Name;
                resolvedType = inferredProperty.Type;
                targetPropSymbol = inferredProperty;
            }
            else
            {
                return null;
            }

            targetPropertyType = resolvedType?.ToString() ?? string.Empty;
            if (resolvedType != null)
            {
                foreach (var @interface in resolvedType.AllInterfaces)
                {
                    if (@interface.IsGenericType && @interface.ToString().StartsWith("FUI.Binding.IBindableProperty"))
                    {
                        targetPropertyValueType = @interface.TypeArguments[0].ToString();
                    }
                }
            }

            var isExternalValue = (targetPropSymbol != null && targetPropSymbol.IsExternalValueProperty())
                || BindingContextGenerator.IsLegacyExternalValueProperty(targetPropertyName);

            return new ElementTargetDescriptor
            {
                type = elementType,
                path = elementPath,
                propertyType = targetPropertyType,
                propertyName = targetPropertyName,
                propertyValueType = targetPropertyValueType,
                isExternalValue = isExternalValue,
            };
        }

        /// <summary>
        /// 创建值转换器信息
        /// </summary>
        ConverterDescriptor CreateConverterInfo(
            SemanticModel semanticModel,
            AttributeSyntax attribute,
            BindingMode bindingMode,
            out ITypeSymbol targetType)
        {
            targetType = null;
            var args = attribute.ArgumentList?.Arguments.FirstOrDefault((item) => item.Expression is TypeOfExpressionSyntax);
            if (args == null)
            {
                return null;
            }

            var typeArgs = args.Expression as TypeOfExpressionSyntax;
            var converterType = semanticModel.GetTypeInfo(typeArgs.Type).Type;
            if (converterType == null)
            {
                return null;
            }

            ITypeSymbol valueType = null;
            if (converterType.IsValueConverter(out valueType, out targetType))
            {
            }
            else if (bindingMode == BindingMode.OneWay && converterType.TryGetForwardValueConverter(out valueType, out targetType))
            {
            }
            else if (bindingMode == BindingMode.OneWayToSource && converterType.TryGetBackwardValueConverter(out valueType, out targetType))
            {
            }
            else if (bindingMode == BindingMode.TwoWay
                && converterType.TryGetForwardValueConverter(out valueType, out targetType)
                && converterType.TryGetBackwardValueConverter(out _, out _))
            {
            }
            else
            {
                targetType = null;
                return null;
            }

            return new ConverterDescriptor
            {
                type = converterType.ToString(),
                sourceType = valueType.ToString(),
                targetType = targetType.ToString(),
                isStateless = IsStatelessConverter(converterType),
            };
        }

        static bool IsStatelessConverter(ITypeSymbol type)
        {
            if (!(type is INamedTypeSymbol named) || named.IsAbstract || named.TypeKind == TypeKind.Interface)
            {
                return false;
            }

            var hasAccessibleParameterlessCtor = named.InstanceConstructors.Length == 0
                || named.InstanceConstructors.Any(ctor =>
                    ctor.Parameters.Length == 0
                    && (ctor.DeclaredAccessibility == Accessibility.Public
                        || ctor.DeclaredAccessibility == Accessibility.Internal));
            if (!hasAccessibleParameterlessCtor)
            {
                return false;
            }

            for (var current = named; current != null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
            {
                foreach (var member in current.GetMembers())
                {
                    if (member is IFieldSymbol field && !field.IsStatic)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// 从 Bind 特性的语义参数中读取 BindingMode，避免将常量元素路径误判为 BindingMode。
        /// </summary>
        BindingMode CreateBindingModeInfo(SemanticModel semanticModel, AttributeSyntax attribute)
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

                    if (arg.Expression is MemberAccessExpressionSyntax memberAccess
                        && Enum.TryParse<BindingMode>(memberAccess.Name.ToString(), out var parsed))
                    {
                        return parsed;
                    }
                }
            }

            return BindingMode.OneWay;
        }

        /// <summary>
        /// 创建命令绑定配置文件
        /// </summary>
        /// <param name="semanticModel">语义模型</param>
        /// <param name="clazz">类定义文件</param>
        /// <param name="member">方法定义节点或事件字段节点</param>
        /// <param name="commandAttribute">命令声明特性节点</param>
        CommandBindingDescriptor CreateCommand(SemanticModel semanticModel, ClassDeclarationSyntax clazz, MemberDeclarationSyntax member, AttributeSyntax commandAttribute)
        {
            var methodName = string.Empty;
            var argsType = new List<string>();
            var argSymbols = new List<ITypeSymbol>();
            var returnType = "void";
            var acceptsCancellationToken = false;

            //获取方法命令绑定
            if (member is MethodDeclarationSyntax methodDeclaration)
            {
                methodName = methodDeclaration.Identifier.Text;
                var methodSymbol = semanticModel.GetDeclaredSymbol(methodDeclaration);
                returnType = methodSymbol?.ReturnType.ToDisplayString() ?? "void";
                if (methodDeclaration.ParameterList != null)
                {
                    for (var index = 0; index < methodDeclaration.ParameterList.Parameters.Count; index++)
                    {
                        var parameter = methodDeclaration.ParameterList.Parameters[index];
                        var type = semanticModel.GetTypeInfo(parameter.Type);
                        if (index == methodDeclaration.ParameterList.Parameters.Count - 1
                            && type.Type?.ToDisplayString() == "System.Threading.CancellationToken")
                        {
                            acceptsCancellationToken = true;
                            continue;
                        }
                        argsType.Add(type.Type.ToString());
                        argSymbols.Add(type.Type);
                    }
                }
            }

            //获取事件命令绑定
            if (member is EventFieldDeclarationSyntax eventFieldDeclaration)
            {
                methodName = Utility.GetEventMethodName(eventFieldDeclaration.Declaration.Variables.ToString());
                var type = eventFieldDeclaration.Declaration.Type;
                var typeInfo = semanticModel.GetTypeInfo(type);
                if (typeInfo.Type is INamedTypeSymbol namedTypeSymbol)
                {
                    foreach (var arg in namedTypeSymbol.TypeArguments)
                    {
                        argsType.Add(arg.ToString());
                        argSymbols.Add(arg);
                    }
                }
            }

            if (string.IsNullOrEmpty(methodName))
            {
                return null;
            }

            var elementType = string.Empty;
            var elementPath = string.Empty;
            var targetPropertyName = string.Empty;

            // 仅解析第一个参数为元素路径（支持字符串字面量与常量）
            if (commandAttribute.ArgumentList != null && commandAttribute.ArgumentList.Arguments.Count > 0)
            {
                var firstArgExpr = commandAttribute.ArgumentList.Arguments[0].Expression;
                var constPath = GetStringConstant(semanticModel, firstArgExpr);
                if (!string.IsNullOrEmpty(constPath))
                {
                    elementPath = constPath;
                }
            }

            // 仅解析第二个参数为 nameof(Element.xxx)
            if (commandAttribute.ArgumentList != null && commandAttribute.ArgumentList.Arguments.Count > 1)
            {
                var secondArgExpr = commandAttribute.ArgumentList.Arguments[1].Expression as InvocationExpressionSyntax;
                if (secondArgExpr != null && secondArgExpr.Expression.ToString() == "nameof")
                {
                    var memberAccess = secondArgExpr.ArgumentList.Arguments[0].ChildNodes().OfType<MemberAccessExpressionSyntax>().FirstOrDefault();
                    if (memberAccess != null)
                    {
                        var sm = semanticModel.GetSymbolInfo(memberAccess.Expression);
                        if (sm.Symbol is ITypeSymbol typeSymbol)
                        {
                            elementType = typeSymbol.ToString();
                        }

                        targetPropertyName = memberAccess.Name.ToString();
                    }
                }
            }
            else if (!string.IsNullOrEmpty(elementPath)
                && BindingInference.IsShorthandCommandAttribute(semanticModel, commandAttribute)
                && BindingInference.TryInferCommandTarget(
                    semanticModel.Compilation,
                    argSymbols,
                    out var inferredElementType,
                    out var inferredCommandProperty))
            {
                elementType = inferredElementType.ToString();
                targetPropertyName = inferredCommandProperty.Name;
            }

            if (string.IsNullOrEmpty(elementPath) || string.IsNullOrEmpty(elementType) || string.IsNullOrEmpty(targetPropertyName))
            {
                return null;
            }

            return new CommandBindingDescriptor
            {
                commandInfo = new CommandDescriptor
                {
                    isEvent = member is EventFieldDeclarationSyntax,
                    name = methodName,
                    parameters = argsType,
                    returnType = returnType,
                    acceptsCancellationToken = acceptsCancellationToken,
                    location = member.GetLocation().ToLocationInfo(),
                },

                targetInfo = new CommandTargetDescriptor
                {
                    path = elementPath,
                    type = elementType,
                    propertyName = targetPropertyName,
                    parameters = argsType,
                }
            };
        }

        /// <summary>
        /// 获取字符串常量值（支持字面量与 const 字段）
        /// </summary>
        /// <param name="semanticModel">语义模型</param>
        /// <param name="expression">表达式</param>
        /// <returns>常量字符串或 null</returns>
        string GetStringConstant(SemanticModel semanticModel, ExpressionSyntax expression)
        {
            if (expression == null)
            {
                return null;
            }

            if (expression is LiteralExpressionSyntax les && les.IsKind(SyntaxKind.StringLiteralExpression))
            {
                return les.Token.ValueText;
            }

            var constValue = semanticModel.GetConstantValue(expression);
            if (constValue.HasValue && constValue.Value is string s)
            {
                return s;
            }

            return null;
        }

        /// <summary>
        /// 从特性参数中查找第一个字符串常量（字面量或 const）
        /// </summary>
        /// <param name="semanticModel">语义模型</param>
        /// <param name="attribute">特性</param>
        /// <returns>常量字符串或空</returns>
        string FindStringConstantArgument(SemanticModel semanticModel, AttributeSyntax attribute)
        {
            if (attribute == null || attribute.ArgumentList == null)
            {
                return null;
            }

            for (var i = 0; i < attribute.ArgumentList.Arguments.Count; i++)
            {
                var expr = attribute.ArgumentList.Arguments[i].Expression;
                var value = GetStringConstant(semanticModel, expr);
                if (!string.IsNullOrEmpty(value))
                {
                    return value;
                }
            }

            return null;
        }
    }
}
