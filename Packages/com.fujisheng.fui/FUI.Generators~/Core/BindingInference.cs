using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Linq;

namespace FUI.Generators
{
    /// <summary>
    /// Provides unambiguous property and command target inference for shorthand [Bind] and [Command] attributes.
    /// </summary>
    internal static class BindingInference
    {
        const string StringFullName = "System.String";
        const string ItemScrollRequestFullName = "FUI.Rendering.ItemScrollRequest";
        const string ProjectionTemplateFullName = "FUI.Presentation.ProjectionTemplate";
        const string RgbaFullName = "FUI.Rendering.Rgba";
        const string RedDotKeyFullName = "FUI.RedDot.RedDotKey";

        const string ListViewMetadataName = "FUI.Rendering.IListView";
        const string ProjectionTemplateElementMetadataName = "FUI.Rendering.IProjectionTemplateElement";
        const string GraphicElementMetadataName = "FUI.Rendering.IGraphicElement";
        const string RedDotElementMetadataName = "FUI.RedDot.IRedDotElement";
        const string TextElementMetadataName = "FUI.Rendering.ITextElement";
        const string ButtonElementMetadataName = "FUI.Rendering.IButtonElement";
        const string ToggleElementMetadataName = "FUI.Rendering.IToggleElement";
        const string SliderElementMetadataName = "FUI.Rendering.ISliderElement";
        const string DropdownElementMetadataName = "FUI.Rendering.IDropdownElement";

        /// <summary>
        /// Returns true when the [Bind] attribute binds using an overload without an explicit property name parameter.
        /// </summary>
        public static bool IsShorthandBindAttribute(SemanticModel semanticModel, AttributeSyntax attribute)
        {
            if (semanticModel == null || attribute == null)
            {
                return false;
            }

            return semanticModel.GetSymbolInfo(attribute).Symbol is IMethodSymbol ctor
                && ctor.Parameters.Length > 0
                && !ctor.Parameters.Any(parameter => parameter.Name == "propertyName");
        }

        /// <summary>
        /// Returns true when the [Command] attribute binds using the single-argument target overload.
        /// </summary>
        public static bool IsShorthandCommandAttribute(SemanticModel semanticModel, AttributeSyntax attribute)
        {
            if (semanticModel == null || attribute == null)
            {
                return false;
            }

            return semanticModel.GetSymbolInfo(attribute).Symbol is IMethodSymbol ctor
                && ctor.Parameters.Length == 1;
        }

        /// <summary>
        /// Infers an unambiguous target element interface and property from the effective bound value type.
        /// </summary>
        public static bool TryInferPropertyTarget(
            Compilation compilation,
            ITypeSymbol effectiveValueType,
            out INamedTypeSymbol elementType,
            out IPropertySymbol targetProperty)
        {
            elementType = null;
            targetProperty = null;
            if (compilation == null || effectiveValueType == null)
            {
                return false;
            }

            string interfaceMetadataName = null;
            string propertyName = null;

            if (effectiveValueType.IsObservableList())
            {
                interfaceMetadataName = ListViewMetadataName;
                propertyName = "ItemsSource";
            }
            else
            {
                var unwrapped = UnwrapNullable(effectiveValueType);
                var fullName = unwrapped.ToDisplayString();

                if (fullName == ItemScrollRequestFullName)
                {
                    interfaceMetadataName = ListViewMetadataName;
                    propertyName = "ScrollRequest";
                }
                else if (effectiveValueType.ToDisplayString() == ProjectionTemplateFullName)
                {
                    interfaceMetadataName = ProjectionTemplateElementMetadataName;
                    propertyName = "Template";
                }
                else if (effectiveValueType.ToDisplayString() == RgbaFullName)
                {
                    interfaceMetadataName = GraphicElementMetadataName;
                    propertyName = "Tint";
                }
                else if (effectiveValueType.ToDisplayString() == RedDotKeyFullName
                    && compilation.GetTypeByMetadataName(RedDotElementMetadataName) != null)
                {
                    interfaceMetadataName = RedDotElementMetadataName;
                    propertyName = "Key";
                }
                else if (effectiveValueType.SpecialType == SpecialType.System_String
                    || effectiveValueType.ToDisplayString() == StringFullName)
                {
                    interfaceMetadataName = TextElementMetadataName;
                    propertyName = "Text";
                }
            }

            if (string.IsNullOrEmpty(interfaceMetadataName) || string.IsNullOrEmpty(propertyName))
            {
                return false;
            }

            elementType = compilation.GetTypeByMetadataName(interfaceMetadataName);
            targetProperty = FindPropertyOnHierarchy(elementType, propertyName);
            return elementType != null && targetProperty != null;
        }

        /// <summary>
        /// Infers an unambiguous target element interface and command property from parameter types (excluding trailing CancellationToken).
        /// </summary>
        public static bool TryInferCommandTarget(
            Compilation compilation,
            IReadOnlyList<ITypeSymbol> parameterTypes,
            out INamedTypeSymbol elementType,
            out IPropertySymbol commandProperty)
        {
            elementType = null;
            commandProperty = null;
            if (compilation == null || parameterTypes == null)
            {
                return false;
            }

            string interfaceMetadataName = null;
            string propertyName = null;

            if (parameterTypes.Count == 0)
            {
                interfaceMetadataName = ButtonElementMetadataName;
                propertyName = "Click";
            }
            else if (parameterTypes.Count == 1 && parameterTypes[0] != null)
            {
                switch (parameterTypes[0].SpecialType)
                {
                    case SpecialType.System_Boolean:
                        interfaceMetadataName = ToggleElementMetadataName;
                        propertyName = "ValueChanged";
                        break;
                    case SpecialType.System_Single:
                        interfaceMetadataName = SliderElementMetadataName;
                        propertyName = "ValueChanged";
                        break;
                    case SpecialType.System_Int32:
                        interfaceMetadataName = DropdownElementMetadataName;
                        propertyName = "ValueChanged";
                        break;
                }
            }

            if (string.IsNullOrEmpty(interfaceMetadataName) || string.IsNullOrEmpty(propertyName))
            {
                return false;
            }

            elementType = compilation.GetTypeByMetadataName(interfaceMetadataName);
            commandProperty = FindPropertyOnHierarchy(elementType, propertyName);
            return elementType != null && commandProperty != null;
        }

        /// <summary>
        /// Finds a public property on a type or its base types and implemented interfaces.
        /// </summary>
        public static IPropertySymbol FindPropertyOnHierarchy(INamedTypeSymbol type, string memberName)
        {
            if (type == null || string.IsNullOrEmpty(memberName))
            {
                return null;
            }

            foreach (var current in type.GetBaseTypesAndThis())
            {
                var found = current.GetMembers(memberName).OfType<IPropertySymbol>().FirstOrDefault();
                if (found != null)
                {
                    return found;
                }
            }

            foreach (var iface in type.AllInterfaces)
            {
                var found = iface.GetMembers(memberName).OfType<IPropertySymbol>().FirstOrDefault();
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        static ITypeSymbol UnwrapNullable(ITypeSymbol type)
        {
            if (type is INamedTypeSymbol named
                && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
                && named.TypeArguments.Length == 1)
            {
                return named.TypeArguments[0];
            }

            return type;
        }
    }
}
