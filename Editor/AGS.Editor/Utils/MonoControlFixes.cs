using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace AGS.Editor
{
    /// <summary>
    /// Tracks all the opened forms, and works around Mono's problems in the standard controls:
    /// - Label with AutoSize does not wrap its text when MaximumSize is set, but cuts it off
    ///   after the first line; the sizing of such labels is done here instead;
    /// - NumericUpDown does not display its value if the text is not left-aligned.
    /// </summary>
    internal static class MonoControlFixes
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

            NumericUpDown numeric = control as NumericUpDown;
            if (numeric != null)
            {
                numeric.TextAlign = HorizontalAlignment.Left;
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
