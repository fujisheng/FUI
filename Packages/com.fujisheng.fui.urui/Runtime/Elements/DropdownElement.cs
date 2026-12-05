using System;
using System.Collections.Generic;
using FUI.Binding;
using FUI.Rendering;
using URUI.Events;

namespace FUI.Rendering.URUI
{
    /// <summary>
    /// 原生 select 下拉控件适配器，实现选项同步、静默索引写入、越界钳制与延迟用户变更事件。
    /// </summary>
    public sealed class DropdownElement : ElementAdapter, IDropdownElement
    {
        readonly global::URUI.Controls.Dropdown dropdown;
        readonly IDisposable subscription;
        int writeDepth;
        bool initialized;
        bool disposed;

        static global::URUI.Elements.Element RequireDropdown(
            global::URUI.Elements.Element element,
            out global::URUI.Controls.Dropdown typedDropdown)
        {
            if (element is not global::URUI.Controls.Dropdown matched)
            {
                throw new ArgumentException("下拉适配器需要原生 select 下拉控件。", nameof(element));
            }

            typedDropdown = matched;
            return element;
        }

        public DropdownElement(global::URUI.Elements.Element element, string name)
            : base(RequireDropdown(element, out var typedDropdown), name)
        {
            dropdown = typedDropdown;
            Value = new BindableProperty<int>(dropdown.SelectedIndex, null, NormalizeValue);
            Options = new BindableProperty<IReadOnlyList<string>>(dropdown.Choices, (_, value) => ApplyOptions(value));
            AlphaFadeSpeed = new BindableProperty<float>(0.15f);
            MultiSelect = new BindableProperty<bool>(false);
            ValueChanged = new Command<int>();
            initialized = true;

            try
            {
                subscription = dropdown.RegisterCallback<ChangeEvent<string>>(evt =>
                {
                    if (writeDepth != 0 || evt.Target != dropdown)
                    {
                        return;
                    }

                    dropdown.Document.RunAfterEvent(() =>
                    {
                        if (disposed || Element == null || !Element.IsValid)
                        {
                            return;
                        }

                        writeDepth++;
                        try
                        {
                            Value.Value = dropdown.SelectedIndex;
                        }
                        finally
                        {
                            writeDepth--;
                        }

                        if (!disposed && Element != null && Element.IsValid)
                        {
                            ValueChanged.Invoke(Value.Value);
                        }
                    });
                });
            }
            catch
            {
                AlphaFadeSpeed.Dispose();
                MultiSelect.Dispose();
                Options.Dispose();
                Value.Dispose();
                ValueChanged.Dispose();
                base.Dispose();
                throw;
            }
        }

        public BindableProperty<int> Value { get; }

        public BindableProperty<IReadOnlyList<string>> Options { get; }

        public BindableProperty<float> AlphaFadeSpeed { get; }

        public BindableProperty<bool> MultiSelect { get; }

        public Command<int> ValueChanged { get; }

        int NormalizeValue(int value)
        {
            if (!initialized || writeDepth > 0 || !dropdown.IsValid)
            {
                return value;
            }

            var choices = dropdown.Choices;
            var count = choices.Count;
            if (count <= 0)
            {
                return -1;
            }

            var clamped = Math.Clamp(value, 0, count - 1);
            writeDepth++;
            try
            {
                dropdown.SelectedIndex = clamped;
                return dropdown.SelectedIndex;
            }
            finally
            {
                writeDepth--;
            }
        }

        void ApplyOptions(IReadOnlyList<string> value)
        {
            if (!initialized || !dropdown.IsValid)
            {
                return;
            }

            var sanitized = SanitizeOptions(value);
            writeDepth++;
            try
            {
                dropdown.Choices = sanitized;
                Value.Value = dropdown.SelectedIndex;
            }
            finally
            {
                writeDepth--;
            }
        }

        static IReadOnlyList<string> SanitizeOptions(IReadOnlyList<string> options)
        {
            if (options == null || options.Count == 0)
            {
                return Array.Empty<string>();
            }

            var copy = new string[options.Count];
            for (var i = 0; i < options.Count; i++)
            {
                copy[i] = options[i] ?? string.Empty;
            }

            return copy;
        }

        public override void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            subscription?.Dispose();
            Value.Dispose();
            Options.Dispose();
            AlphaFadeSpeed.Dispose();
            MultiSelect.Dispose();
            ValueChanged.Dispose();
            base.Dispose();
        }
    }
}
