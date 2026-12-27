using System;
using System.Globalization;
using UnityEngine;

namespace UnityEngine.UIElements
{
    public sealed class TextElement : VisualElement
    {
        internal Action<EventBase> Edit;
    }

    // While editing a delayed field, the input text is a draft. Setting the
    // public value commits immediately, as do Return and loss of focus.
    public abstract class TextInput<T> : BaseField<T>
    {
        public const string inputUssClassName = "unity-base-text-field__input";
        public bool isDelayed, multiline;
        public int maxLength = -1;
        public string text { get; protected set; } = "";
        bool selectAll;
        protected TextInput(string label) : base(label)
        {
            var input = new TextElement { Edit = Edit };
            input.AddToClassList(inputUssClassName);
            input.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                evt.menu.AppendAction("Copy", _ => GUIUtility.systemCopyBuffer = text);
                evt.menu.AppendAction("Paste", _ =>
                {
                    var draft = (selectAll ? "" : text) + GUIUtility.systemCopyBuffer;
                    text = maxLength < 0 || draft.Length <= maxLength ? draft : draft[..maxLength];
                    selectAll = false;
                    SendEvent(new InputEvent());
                    if (!isDelayed) value = StringToValue(text);
                });
            }));
            Add(input);
        }
        public void SelectAll() => selectAll = true;
        public override void SetValueWithoutNotify(T newValue)
        {
            base.SetValueWithoutNotify(newValue);
            text = ValueToString(newValue);
        }
        protected abstract string ValueToString(T value);
        protected abstract T StringToValue(string input);
        void Edit(EventBase evt)
        {
            if (evt is FocusOutEvent || evt is KeyDownEvent { keyCode: KeyCode.Return or KeyCode.KeypadEnter } && !multiline)
            {
                selectAll = false;
                if (isDelayed) value = StringToValue(text);
                return;
            }
            var input = selectAll ? "" : text;
            if (evt is ExecuteCommandEvent { commandName: "Delete" }) input = "";
            else if (evt is KeyDownEvent { character: not '\0' } key)
            {
                if (key.character == '\b') { if (input.Length > 0) input = input[..^1]; }
                else if (maxLength < 0 || input.Length < maxLength) input += key.character;
            }
            else return;
            selectAll = false;
            text = input;
            SendEvent(new InputEvent());
            if (!isDelayed) value = StringToValue(input);
        }
    }
    public class TextField(string label = null) : TextInput<string>(label)
    {
        public new string text { get => base.text; set => this.value = value; }
        protected override string ValueToString(string value) => value ?? "";
        protected override string StringToValue(string input) => input;
    }
    public class FloatField(string label = null) : TextInput<float>(label)
    {
        protected override string ValueToString(float value) => value.ToString("G7", CultureInfo.InvariantCulture);
        protected override float StringToValue(string input)
        {
            // Basic arithmetic entered in a numeric field, with precedence.
            double sum = 0, term = 1;
            char operation = '*';
            int pos = 0;
            while (pos < input.Length)
            {
                int start = pos;
                if (input[pos] is '+' or '-') pos++;
                while (pos < input.Length && input[pos] is not ('+' or '-' or '*' or '/'))
                {
                    if (input[pos++] is 'e' or 'E' && pos < input.Length && input[pos] is '+' or '-') pos++;
                }
                if (!double.TryParse(input.AsSpan(start, pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return value;
                switch (operation)
                {
                    case '*': term *= number; break;
                    case '/': term /= number; break;
                    case '+': sum += term; term = number; break;
                    case '-': sum += term; term = -number; break;
                }
                if (pos == input.Length) break;
                operation = input[pos++];
                if (pos == input.Length) return value;
            }
            return input.Length == 0 ? 0 : (float)(sum + term);
        }
    }
}
namespace UnityEditor.UIElements
{
    using UnityEngine.UIElements;
    public class ToolbarSearchField : BaseField<string>
    {
        readonly TextField input = new();
        public ToolbarSearchField() : base(null)
        {
            Add(input);
            input.RegisterValueChangedCallback(e => value = e.newValue);
        }
        public override void SetValueWithoutNotify(string current)
        {
            input.SetValueWithoutNotify(current);
            base.SetValueWithoutNotify(current);
        }
    }
}
