using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace FUI.Generators
{
    /// <summary>
    /// 绑定上下文生成器
    /// </summary>
    public partial class BindingContextGenerator
    {
        internal void Generate(SourceProductionContext context, Compilation compilation, ClassDeclarationSyntax classDeclaration)
        {
            var semanticModel = compilation.GetSemanticModel(classDeclaration.SyntaxTree);
            var typeSymbol = semanticModel.GetDeclaredSymbol(classDeclaration);
            if (typeSymbol == null || !typeSymbol.IsObservableObject())
            {
                return;
            }

            var contextInfoGenerator = new ContextInfoByAttributeGenerator();
            var bindingInfos = contextInfoGenerator.Generate(compilation, classDeclaration);
            foreach (var bindingInfo in bindingInfos)
            {
                GenerateBindingContextCode(context, bindingInfo);
            }
        }

        void GenerateBindingContextCode(SourceProductionContext context, BindingManifest bindingInfo)
        {
            var bindingBuilder = new StringBuilder();
            var synchronizationBuilder = new StringBuilder();
            var unbindingBuilder = new StringBuilder();
            var converterTypes = new Dictionary<string, bool>();

            var functionBuilder = new StringBuilder();
            var elementFieldsBuilder = new StringBuilder();
            var delegateFieldsBuilder = new StringBuilder();
            var cacheElementsBuilder = new StringBuilder();
            var clearElementsBuilder = new StringBuilder();
            // 每个绑定目标在 Binding 时只查询一次，后续属性和 Command 回调直接访问强类型字段。
            var elementTargets = bindingInfo.properties
                .Select(property => (property.targetInfo.path, property.targetInfo.type))
                .Concat(bindingInfo.commands.Select(command => (command.targetInfo.path, command.targetInfo.type)))
                .Distinct()
                .ToArray();
            foreach (var target in elementTargets)
            {
                var fieldName = GetElementFieldName(target.path, target.type);
                elementFieldsBuilder.AppendLine($"        {target.type} {fieldName};");
                // 兼容 View 可以只提供自身需要的 Element 子集；完整性由默认 Route 的 Validator 检查。
                cacheElementsBuilder.AppendLine($"            this.{fieldName} = FUI.Rendering.ViewExtensions.TryGetElement<{target.type}>(this.View, @\"{EscapeVerbatim(target.path)}\");");
                clearElementsBuilder.AppendLine($"            this.{fieldName} = null;");
            }

            // 只有反向绑定且无法事件通知的 [ExternalValue] / 空间属性才加入外部值同步，并缓存复用数组实例。
            var externalFields = bindingInfo.properties
                .Where(property => property.bindingMode.HasFlag(BindingMode.OneWayToSource)
                    && (property.targetInfo.isExternalValue || IsLegacyExternalValueProperty(property.targetInfo.propertyName)))
                .Select(property => GetElementFieldName(property.targetInfo.path, property.targetInfo.type))
                .Distinct()
                .ToArray();
            var externalSources = string.Empty;
            var clearExternalSources = string.Empty;
            if (externalFields.Length > 0)
            {
                delegateFieldsBuilder.AppendLine("        FUI.Rendering.IExternalValueSource[] _externalSources;");
                var assignBuilder = new StringBuilder();
                assignBuilder.AppendLine();
                assignBuilder.AppendLine($"            this._externalSources ??= new FUI.Rendering.IExternalValueSource[{externalFields.Length}];");
                for (var i = 0; i < externalFields.Length; i++)
                {
                    assignBuilder.AppendLine($"            this._externalSources[{i}] = this.{externalFields[i]} as FUI.Rendering.IExternalValueSource;");
                }
                assignBuilder.AppendLine("            if (this.View is FUI.Rendering.IExternalValueSynchronizationHost externalHost)");
                assignBuilder.AppendLine("            {");
                assignBuilder.AppendLine("                externalHost.SetExternalValueSources(this._externalSources);");
                assignBuilder.Append("            }");
                externalSources = assignBuilder.ToString();
                clearExternalSources = "\n            if (this._externalSources != null) { System.Array.Clear(this._externalSources, 0, this._externalSources.Length); }";
            }

            //为每个属性生成对应的委托 并添加绑定代码和解绑代码
            foreach (var property in bindingInfo.properties)
            {
                if (property.bindingMode.HasFlag(BindingMode.OneWay))
                {
                    BuildNormalPropertyBinding(bindingInfo, property, ref delegateFieldsBuilder, ref functionBuilder, ref bindingBuilder, ref unbindingBuilder);
                    var propertyTargetUniqueName = GetPropertyTargetUniqueName(bindingInfo, property);
                    synchronizationBuilder.AppendLine(
                        $"            PropertyChanged__{propertyTargetUniqueName}(this.vm, this.vm.{property.propertyInfo.name}, this.vm.{property.propertyInfo.name});");
                }

                //如果是列表 需要单独构建ListUnbinding代码
                if (property.propertyInfo.isList && property.bindingMode.HasFlag(BindingMode.OneWay))
                {
                    var listUnbindingFunctionName = $"UnbindingList_{GetPropertyTargetUniqueName(bindingInfo, property)}";
                    functionBuilder.AppendLine(BuildListUnbindingFunctionCode(listUnbindingFunctionName, property));
                    unbindingBuilder.AppendLine(BuildListUnbindingCode(listUnbindingFunctionName));
                }

                //如果是双向绑定需要构建从View到ViewModel的绑定
                if (property.bindingMode.HasFlag(BindingMode.OneWayToSource))
                {
                    BuildV2VMBinding(bindingInfo, property, ref delegateFieldsBuilder, ref bindingBuilder, ref unbindingBuilder, ref functionBuilder);
                    BuildV2VMInit(bindingInfo, property, ref bindingBuilder, ref functionBuilder);
                }

                //如果有转换器则需要记录以便生成转换器构造代码
                if (property.converterInfo != null && !string.IsNullOrEmpty(property.converterInfo.type))
                {
                    if (converterTypes.TryGetValue(property.converterInfo.type, out var existingStateless))
                    {
                        converterTypes[property.converterInfo.type] = existingStateless && property.converterInfo.isStateless;
                    }
                    else
                    {
                        converterTypes[property.converterInfo.type] = property.converterInfo.isStateless;
                    }
                }
            }

            //为命令生成绑定和解绑代码
            foreach (var command in bindingInfo.commands)
            {
                BuildCommandBinding(bindingInfo, command, ref delegateFieldsBuilder, ref bindingBuilder, ref unbindingBuilder, ref functionBuilder);
            }

            //生成所有的转换器构造代码
            var convertersBuilder = new StringBuilder();
            BuildConverterCostructor(converterTypes, ref convertersBuilder);

            //组装所有的绑定代码
            var code = BuildContextCode(
                bindingInfo,
                convertersBuilder.ToString(),
                elementFieldsBuilder.ToString() + delegateFieldsBuilder.ToString(),
                cacheElementsBuilder.ToString(),
                externalSources,
                clearExternalSources,
                clearElementsBuilder.ToString(),
                bindingBuilder.ToString(),
                synchronizationBuilder.ToString(),
                unbindingBuilder.ToString(),
                functionBuilder.ToString());

            //格式化代码
            code = Utility.FormatCode(code);

            var viewNameFormat = string.IsNullOrEmpty(bindingInfo.viewName) ? "Empty" : bindingInfo.viewName;
            var fileName = $"{Utility.SanitizeFileHint(bindingInfo.viewModelType)}.{Utility.SanitizeFileHint(viewNameFormat)}.BindingContext.g";
            context.AddSource(fileName, code);
        }

        internal static bool IsLegacyExternalValueProperty(string propertyName)
        {
            return propertyName == "RotationValue"
                || propertyName == "WorldPositionValue"
                || propertyName == "LocalPositionValue"
                || propertyName == "LocalScaleValue"
                || propertyName == "AnchoredPositionValue"
                || propertyName == "LayoutValue"
                || propertyName == "Position"
                || propertyName == "LocalPosition"
                || propertyName == "Rotation"
                || propertyName == "LocalRotation"
                || propertyName == "LocalScale"
                || propertyName == "AnchorMin"
                || propertyName == "AnchorMax"
                || propertyName == "AnchoredPosition"
                || propertyName == "AnchoredPosition3D"
                || propertyName == "SizeDelta"
                || propertyName == "Pivot"
                || propertyName == "OffsetMin"
                || propertyName == "OffsetMax";
        }

        //构建普通属性绑定
        void BuildNormalPropertyBinding(BindingManifest bindingContext, PropertyBindingDescriptor property,
            ref StringBuilder delegateFieldsBuilder,
            ref StringBuilder functionBuilder,
            ref StringBuilder bindingItemsBuilder,
            ref StringBuilder unbindingItemsBuilder)
        {
            var delegateName = Utility.GetPropertyChangedDelegateName(property.propertyInfo.name);

            //构建值转换
            var convert = BuildConvert(bindingContext.viewModelType, property);

            //如果这个属性是List则生成List绑定代码
            var listBinding = string.Empty;
            if (property.propertyInfo.isList)
            {
                listBinding = BuildListBindingCode(property);
            }

            //为属性生成对应的绑定方法
            var propertyTargetUniqueName = GetPropertyTargetUniqueName(bindingContext, property);
            var propertyChangedFunctionName = $"PropertyChanged__{propertyTargetUniqueName}";
            var cachedFieldName = $"_propHandler__{propertyTargetUniqueName}";

            delegateFieldsBuilder.AppendLine($"        FUI.Binding.PropertyChangedHandler<{property.propertyInfo.type}> {cachedFieldName};");

            //构建属性绑定代码
            functionBuilder.AppendLine(BuildPropertyChangedFunctionCode(propertyChangedFunctionName, convert, listBinding, property));

            //生成属性绑定代码（缓存委托字段避免重绑分配）
            bindingItemsBuilder.AppendLine($"this.vm.{delegateName} += (this.{cachedFieldName} ??= this.{propertyChangedFunctionName});");

            //生成属性解绑代码
            unbindingItemsBuilder.AppendLine($"if (this.{cachedFieldName} != null) this.vm.{delegateName} -= this.{cachedFieldName};");
        }

        /// <summary>
        /// 构建值转换器
        /// </summary>
        string BuildConvert(string viewModelType, PropertyBindingDescriptor property)
        {
            var convertBuilder = new StringBuilder();

            if (property.converterInfo != null)
            {
                convertBuilder.AppendLine($"var convertedValue = {property.converterInfo.type.ToCSharpIdentifier()}.Convert(@value);");
            }
            else
            {
                convertBuilder.AppendLine($"var convertedValue = @value;");
            }
            return convertBuilder.ToString();
        }

        //构造所有的转换器构造代码（无状态转换器以 static readonly 跨实例共享）
        void BuildConverterCostructor(Dictionary<string, bool> converterTypes, ref StringBuilder convertersBuilder)
        {
            foreach (var pair in converterTypes)
            {
                if (string.IsNullOrEmpty(pair.Key))
                {
                    continue;
                }
                var modifier = pair.Value ? "static readonly" : "readonly";
                convertersBuilder.AppendLine($"{modifier} {pair.Key} {pair.Key.ToCSharpIdentifier()} = new {pair.Key}();");
            }
        }

        static string EscapeVerbatim(string value) => value?.Replace("\"", "\"\"") ?? string.Empty;

        void BuildV2VMBinding(BindingManifest contextInfo, PropertyBindingDescriptor property,
            ref StringBuilder delegateFieldsBuilder,
            ref StringBuilder bindingItemBuilder,
            ref StringBuilder unbindingItemBuilder,
            ref StringBuilder functionBuilder)
        {
            var propertyTargetUniqueName = GetPropertyTargetUniqueName(contextInfo, property);
            var bindingFunctionName = $"BindingV2VM__{propertyTargetUniqueName}";
            var unbindingFunctionName = $"UnbindingV2VM__{propertyTargetUniqueName}";
            var cachedFieldName = $"_v2vmHandler__{propertyTargetUniqueName}";
            bindingItemBuilder.AppendLine($"{bindingFunctionName}();");
            unbindingItemBuilder.AppendLine($"{unbindingFunctionName}();");

            delegateFieldsBuilder.AppendLine($"        FUI.Binding.ValueChangedHandler<{property.targetInfo.propertyValueType}> {cachedFieldName};");

            var invocationName = $"V2VMInvocation__{propertyTargetUniqueName}";

            var convert = BuildConvertBack(contextInfo.viewModelType, property, "@newValue");
            var invocation = BuildV2VMInvocationFunctionCode(contextInfo, property, invocationName, convert);

            var bindingOperate = BuildV2VMBindingOperateCode(invocationName, cachedFieldName, property);
            var unbindingOperate = BuildV2VMUnbindingOperateCode(cachedFieldName, property);

            functionBuilder.AppendLine(BuildV2VMBindingFunctionCode(contextInfo, property, invocation, bindingFunctionName, bindingOperate));
            functionBuilder.AppendLine(BuildV2VMBindingFunctionCode(contextInfo, property, string.Empty, unbindingFunctionName, unbindingOperate));
        }

        /// <summary>
        /// 构建值转换器
        /// </summary>
        string BuildConvertBack(string viewModelType, PropertyBindingDescriptor property, string value)
        {
            var convertBuilder = new StringBuilder();

            if (property.converterInfo != null)
            {
                convertBuilder.AppendLine($"var convertedValue = {property.converterInfo.type.ToCSharpIdentifier()}.ConvertBack({value});");
            }
            else
            {
                convertBuilder.AppendLine($"var convertedValue = {value};");
            }
            return convertBuilder.ToString();
        }

        /// <summary>
        /// 构建从View到ViewModel的值初始化代码
        /// </summary>
        /// <param name="contextInfo">上下文信息</param>
        /// <param name="property">属性绑定信息</param>
        /// <param name="bindingItemBuilder">绑定方法builder</param>
        /// <param name="functionBuilder">方法builder</param>
        void BuildV2VMInit(BindingManifest contextInfo, PropertyBindingDescriptor property,
            ref StringBuilder bindingItemBuilder,
            ref StringBuilder functionBuilder)
        {
            var convertValue = $"element.{property.targetInfo.propertyName}.Value";
            var convert = BuildConvertBack(contextInfo.viewModelType, property, convertValue);
            var propertyTargetUniqueName = GetPropertyTargetUniqueName(contextInfo, property);
            var initFunctionName = $"InitV2VM__{propertyTargetUniqueName}";
            functionBuilder.AppendLine(BuildV2VMInitFunctionCode(contextInfo, property, initFunctionName, convert));
            bindingItemBuilder.AppendLine($"{initFunctionName}();");
        }

        /// <summary>
        /// 构建命令绑定和解绑代码
        /// </summary>
        /// <param name="command">绑定配置</param>
        /// <param name="bindingItemBuilder">绑定代码构建器</param>
        /// <param name="unbindingItemBuilder">解绑代码构建器</param>
        /// <param name="functionBuilder">方法构建器</param>
        void BuildCommandBinding(BindingManifest contextInfo, CommandBindingDescriptor command,
            ref StringBuilder delegateFieldsBuilder,
            ref StringBuilder bindingItemBuilder,
            ref StringBuilder unbindingItemBuilder,
            ref StringBuilder functionBuilder)
        {
            var commandTargetUniqueName = GetCommandTargetUniqueName(contextInfo, command);
            var bindingFunctionName = $"BindingCommand__{commandTargetUniqueName}";
            var unbindingFunctionName = $"UnbindingCommand__{commandTargetUniqueName}";
            var commandHandlerName = $"CommandHandler__{commandTargetUniqueName}";
            var cachedFieldName = $"_cmdHandler__{commandTargetUniqueName}";
            var actionType = command.commandInfo.parameters.Count == 0
                ? "System.Action"
                : $"System.Action<{string.Join(", ", command.commandInfo.parameters)}>";
            delegateFieldsBuilder.AppendLine($"        {actionType} {cachedFieldName};");

            var isAsync = command.commandInfo.returnType == "System.Threading.Tasks.Task"
                || command.commandInfo.returnType == "System.Threading.Tasks.ValueTask";

            bindingItemBuilder.AppendLine($"{bindingFunctionName}();");
            unbindingItemBuilder.AppendLine($"{unbindingFunctionName}();");

            var bindingOperate = BuildCommandBindingOperateCode(contextInfo, command, cachedFieldName, commandHandlerName);
            var unbindingOperate = BuildCommandUnbindingOperateCode(contextInfo, command, cachedFieldName);

            functionBuilder.AppendLine(isAsync
                ? BuildAsyncCommandHandlerFunctionCode(command, commandHandlerName)
                : BuildSyncCommandHandlerFunctionCode(command, commandHandlerName));

            functionBuilder.AppendLine(BuildCommandBindingFunctionCode(contextInfo, command, bindingFunctionName, bindingOperate));
            functionBuilder.AppendLine(BuildCommandBindingFunctionCode(contextInfo, command, unbindingFunctionName, unbindingOperate));
        }
    }
}
