using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace AGS.Editor
{
    /// <summary>
    /// Mono's Label with AutoSize does not wrap its text when MaximumSize is set,
    /// but cuts it off after the first line. This class tracks all the opened forms,
    /// and does the sizing of such labels itself.
    /// </summary>
    internal static class MonoLabelFix
    {
        private static readonly ConditionalWeakTable<Control, object> _known
            = new ConditionalWeakTable<Control, object>();

        public static void Install()
        {
            Application.Idle += Application_Idle;
        }

        private static void Application_Idle(object sender, EventArgs e)
        {
            foreach (Form form in Application.OpenForms)
            {
                Attach(form);
            }
        }

        private static void Attach(Control control)
        {
            object value;
            if (_known.TryGetValue(control, out value))
                return;
            _known.Add(control, new object());

            Label label = control as Label;
            if (label != null)
            {
                if (label.AutoSize && label.MaximumSize.Width > 0)
                {
                    label.AutoSize = false;
                    label.TextChanged += (s, e) => UpdateSize(label);
                    label.FontChanged += (s, e) => UpdateSize(label);
                    UpdateSize(label);
                }
                return;
            }

            control.ControlAdded += (s, e) => Attach(e.Control);
            foreach (Control child in control.Controls)
            {
                Attach(child);
            }
        }

        private static void UpdateSize(Label label)
        {
            label.Size = label.GetPreferredSize(new Size(label.MaximumSize.Width, 0));
        }
    }
}
