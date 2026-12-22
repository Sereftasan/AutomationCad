using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace AutomationCad.Core
{
    /// <summary>
    /// The texts of a placed component (a drive's model, axis and rotary switch, the function of a card's terminals) as
    /// properties of their own in the property list, so that they are seen and changed like X and Y.
    /// </summary>
    public partial class SymbolEntity : ICustomTypeDescriptor
    {
        private class ValueProperty : PropertyDescriptor
        {
            private readonly string field, shown, help;
            private readonly bool translated;
            public ValueProperty(string field, string shown, string help, bool translated) : base("field:" + field, null) { this.field = field; this.shown = shown; this.help = help; this.translated = translated; }
            public override string DisplayName { get { return shown; } }
            public override string Category { get { return "Component values"; } }
            public override string Description { get { return help; } }
            public override Type ComponentType { get { return typeof(SymbolEntity); } }
            public override Type PropertyType { get { return typeof(string); } }
            public override bool IsReadOnly { get { return translated; } }
            public override bool CanResetValue(object c) { return false; }
            public override void ResetValue(object c) { }
            public override bool ShouldSerializeValue(object c) { return ((string)GetValue(c)) != ""; }

            public override object GetValue(object c)
            {
                TextEntity f = ((SymbolEntity)c).FieldText(field);
                return f == null ? "" : f.DisplayText.Replace("\n", " / ");
            }

            public override void SetValue(object c, object value)
            {
                SymbolEntity s = (SymbolEntity)c;
                string v = (Convert.ToString(value) ?? "").Replace(" / ", "\n");
                TextEntity f = s.FieldText(field);
                if (f != null && f.Text == v) return;
                s.SetField(field, v, "");
                OnValueChanged(c, EventArgs.Empty);
            }
        }

        public PropertyDescriptorCollection GetProperties(Attribute[] a)
        {
            List<PropertyDescriptor> list = TypeDescriptor.GetProperties(this, a, true).Cast<PropertyDescriptor>().ToList();
            SymbolDef d = Def;
            if (d != null)
                foreach (string f in d.Graphics.OfType<TextEntity>().Where(t => t.Field != "").Select(t => t.Field).Distinct().OrderBy(Reports.Natural))
                {
                    LocText n;
                    string shown = d.FieldNames.TryGetValue(f, out n) && n.Get(L.Lang) != "" ? n.Get(L.Lang) : f;
                    TextEntity mine = FieldText(f);
                    bool translated = mine != null && mine.Key != "";
                    list.Add(new ValueProperty(f, shown, translated ? "A translated text (" + mine.Key + "): double-click the component to change it in each language."
                                                                    : "A text of this component on the drawing. \" / \" starts a new line.", translated));
                }
            return new PropertyDescriptorCollection(list.ToArray());
        }

        public PropertyDescriptorCollection GetProperties() { return GetProperties(null); }
        public AttributeCollection GetAttributes() { return TypeDescriptor.GetAttributes(this, true); }
        public string GetClassName() { return TypeDescriptor.GetClassName(this, true); }
        public string GetComponentName() { return TypeDescriptor.GetComponentName(this, true); }
        public TypeConverter GetConverter() { return TypeDescriptor.GetConverter(this, true); }
        public EventDescriptor GetDefaultEvent() { return TypeDescriptor.GetDefaultEvent(this, true); }
        public PropertyDescriptor GetDefaultProperty() { return null; }
        public object GetEditor(Type t) { return TypeDescriptor.GetEditor(this, t, true); }
        public EventDescriptorCollection GetEvents(Attribute[] a) { return TypeDescriptor.GetEvents(this, a, true); }
        public EventDescriptorCollection GetEvents() { return TypeDescriptor.GetEvents(this, true); }
        public object GetPropertyOwner(PropertyDescriptor p) { return this; }
    }
}
