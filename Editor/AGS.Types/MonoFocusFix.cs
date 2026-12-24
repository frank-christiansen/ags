using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace AGS.Types
{
    public static class MonoFocusFix
    {
        /// <summary>
        /// Mono leaves the input focus and the keyboard capture in a drop-down after it
        /// was closed. This method returns them to the active control of the active form.
        /// Does nothing on Windows.
        /// </summary>
        public static void RestoreFocus()
        {
            if (Environment.OSVersion.Platform != PlatformID.Unix)
                return;

            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            PropertyInfo keyboardCapture = typeof(Application).GetProperty("KeyboardCapture", flags);
            MethodInfo setActiveToolStrip = typeof(ToolStripManager).GetMethod("SetActiveToolStrip", flags);
            if (keyboardCapture != null && setActiveToolStrip != null)
            {
                ToolStripDropDown current = keyboardCapture.GetValue(null, null) as ToolStripDropDown;
                if (current != null && current.Visible)
                    return; // another drop-down was opened meanwhile
                setActiveToolStrip.Invoke(null, new object[] { null, false });
            }

            // There may be no active form while the drop-down has focus
            ContainerControl container = Form.ActiveForm ??
                Application.OpenForms.Cast<Form>().LastOrDefault(f => f.TopLevel && f.Visible && f.Enabled);
            if (container == null)
                return;
            while (container.ActiveControl is ContainerControl)
                container = (ContainerControl)container.ActiveControl;
            (container.ActiveControl ?? container).Focus();
        }
    }
}
