using Microsoft.CodeAnalysis;

using System;
using System.Collections.Generic;
using System.Text;

namespace FUI.Generators
{
    /// <summary>
    /// 提供识别 FUI 框架核心类型和绑定契约的 Roslyn 符号扩展方法。
    /// </summary>
    internal static class FrameworkTypeSymbolExtensions
    {
        /// <summary>
        /// 判断一个类型是否是可观察对象
        /// </summary>
        public static bool IsObservableObject(this ITypeSymbol type)
        {
            return type.Extends(typeof(FUI.Binding.INotifyPropertyChanged));
        }

        /// <summary>
        /// 判断一个类型是否实现了ISynchronizeProperties接口
        /// </summary>
        public static bool IsISynchronizeProperties(this ITypeSymbol type)
        {
            return type.Extends(typeof(FUI.Presentation.ISynchronizeProperties));
        }

        /// <summary>
        /// 判断一个类型是否是可观察列表
        /// </summary>
        public static bool IsObservableList(this ITypeSymbol type)
        {
            return type.Extends(typeof(FUI.Binding.INotifyCollectionChanged));
        }

        /// <summary>
        /// 判断一个类型是否是可观察属性
        /// </summary>
        public static bool IsBindableProperty(this ITypeSymbol type, out ITypeSymbol propertyValueType)
        {
            propertyValueType = null;
            var bindablePropertyType = typeof(FUI.Binding.IBindableProperty<>).GetGenericTypeDefinition();
            foreach (var interfaceType in type.AllInterfaces)
            {
                if (interfaceType.IsGenericType && interfaceType.ConstructedFrom.Matches(bindablePropertyType))
                {
                    propertyValueType = interfaceType.TypeArguments[0];
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 判断一个类型是否是命令
        /// </summary>
        public static bool IsCommand(this ITypeSymbol type, out IReadOnlyList<ITypeSymbol> arguments)
        {
            var commandType = typeof(FUI.Binding.CommandTemplate<>).GetGenericTypeDefinition();
            arguments = null;
            foreach (var t in type.GetBaseTypesAndThis())
            {
                if (t is not INamedTypeSymbol named)
                {
                    continue;
                }

                if (named.IsGenericType && named.ConstructedFrom.Matches(commandType))
                {
                    var args = named.TypeArguments;
                    if (args.Length != 1)
                    {
                        return false;
                    }

                    var actionType = args[0] as INamedTypeSymbol;
                    if (actionType == null)
                    {
                        return false;
                    }

                    arguments = actionType.TypeArguments;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 判断一个类型是否是值转换器
        /// </summary>
        /// <param name="type">类型</param>
        /// <param name="valueType">值转换器 值类型</param>
        /// <param name="targetType">值转换器 目标类型</param>
        /// <returns></returns>
        public static bool IsValueConverter(this ITypeSymbol type, out ITypeSymbol valueType, out ITypeSymbol targetType)
        {
            return TryMatchConverterInterface(type, typeof(FUI.Binding.IValueConverter<,>).GetGenericTypeDefinition(), out valueType, out targetType);
        }

        /// <summary>
        /// 判断一个类型是否提供正向值转换能力（实现 IForwardValueConverter&lt;,&gt; 或 IValueConverter&lt;,&gt;）。
        /// </summary>
        public static bool TryGetForwardValueConverter(this ITypeSymbol type, out ITypeSymbol valueType, out ITypeSymbol targetType)
        {
            if (TryMatchConverterInterface(type, typeof(FUI.Binding.IForwardValueConverter<,>).GetGenericTypeDefinition(), out valueType, out targetType))
            {
                return true;
            }

            return IsValueConverter(type, out valueType, out targetType);
        }

        /// <summary>
        /// 判断一个类型是否提供反向值转换能力（实现 IBackwardValueConverter&lt;,&gt; 或 IValueConverter&lt;,&gt;）。
        /// </summary>
        public static bool TryGetBackwardValueConverter(this ITypeSymbol type, out ITypeSymbol valueType, out ITypeSymbol targetType)
        {
            if (TryMatchConverterInterface(type, typeof(FUI.Binding.IBackwardValueConverter<,>).GetGenericTypeDefinition(), out valueType, out targetType))
            {
                return true;
            }

            return IsValueConverter(type, out valueType, out targetType);
        }

        /// <summary>
        /// 判断元素属性是否通过 [ExternalValue] 标记为由外部系统修改的可同步属性。
        /// </summary>
        public static bool IsExternalValueProperty(this IPropertySymbol property)
        {
            for (var current = property; current != null; current = current.OverriddenProperty)
            {
                if (HasExternalValueAttribute(current))
                {
                    return true;
                }
            }

            if (property?.ContainingType != null)
            {
                foreach (var iface in property.ContainingType.AllInterfaces)
                {
                    foreach (var member in iface.GetMembers(property.Name))
                    {
                        if (member is IPropertySymbol ifaceProp && HasExternalValueAttribute(ifaceProp))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        static bool HasExternalValueAttribute(IPropertySymbol property)
        {
            foreach (var attribute in property.GetAttributes())
            {
                var fullName = attribute.AttributeClass?.ToDisplayString();
                if (fullName == "FUI.Binding.ExternalValueAttribute")
                {
                    return true;
                }
            }
            return false;
        }

        static bool TryMatchConverterInterface(ITypeSymbol type, Type openInterfaceType, out ITypeSymbol valueType, out ITypeSymbol targetType)
        {
            valueType = null;
            targetType = null;
            if (type == null)
            {
                return false;
            }

            if (type is INamedTypeSymbol selfNamed && selfNamed.IsGenericType && selfNamed.ConstructedFrom.Matches(openInterfaceType))
            {
                valueType = selfNamed.TypeArguments[0];
                targetType = selfNamed.TypeArguments[1];
                return true;
            }

            foreach (var interfaceType in type.AllInterfaces)
            {
                if (interfaceType.IsGenericType && interfaceType.ConstructedFrom.Matches(openInterfaceType))
                {
                    valueType = interfaceType.TypeArguments[0];
                    targetType = interfaceType.TypeArguments[1];
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 判断一个类型是否是绑定上下文描述器
        /// </summary>
        /// <param name="type">目标类型</param>
        /// <param name="viewModelType">viewModel类型</param>
        public static bool IsContextDescriptor(this ITypeSymbol type, out ITypeSymbol viewModelType)
        {
            viewModelType = null;
            var descriptorType = typeof(FUI.Infrastructure.Binding.ContextDescriptor<>).GetGenericTypeDefinition();
            foreach (var t in type.GetBaseTypesAndThis())
            {
                if (t is not INamedTypeSymbol named)
                {
                    continue;
                }

                if (named.IsGenericType && named.ConstructedFrom.Matches(descriptorType))
                {
                    viewModelType = named.TypeArguments[0];
                    return true;
                }
            }
            return false;
        }
    }
}
