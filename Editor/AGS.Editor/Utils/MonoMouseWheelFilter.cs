using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace AGS.Editor
{
    /// <summary>
    /// Mono sends mouse wheel messages to the focused control only. This filter passes them
    /// to the control under the mouse cursor instead, as it's customary on Linux desktops.
    /// </summary>
    internal class MonoMouseWheelFilter : IMessageFilter
    {
        private const int WM_MOUSEWHEEL = 0x020A;

        private readonly MethodInfo _sendMessage;
        private readonly Type _msgType;

        public MonoMouseWheelFilter()
        {
            Assembly forms = typeof(Control).Assembly;
            _msgType = forms.GetType("System.Windows.Forms.Msg");
            Type xplatUI = forms.GetType("System.Windows.Forms.XplatUI");
            if (_msgType != null && xplatUI != null)
            {
                _sendMessage = xplatUI.GetMethod("SendMessage", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new Type[] { typeof(IntPtr), _msgType, typeof(IntPtr), typeof(IntPtr) }, null);
            }
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL || _sendMessage == null)
                return false;

            Form form = Form.ActiveForm;
            Control focused = Control.FromChildHandle(m.HWnd);
            if (form == null || focused == null || focused.TopLevelControl != form)
                return false; // could be a dropdown

            Control hovered = GetControlAt(form, Control.MousePosition);
            if (hovered == null || hovered == focused || ChangesValueOnWheel(hovered))
                return false;

            Point pos = hovered.PointToClient(Control.MousePosition);
            IntPtr lParam = (IntPtr)((pos.Y << 16) | (pos.X & 0xFFFF));
            _sendMessage.Invoke(null, new object[] { hovered.Handle, Enum.ToObject(_msgType, WM_MOUSEWHEEL), m.WParam, lParam });
            return true;
        }

        private static Control GetControlAt(Control parent, Point screenPos)
        {
            if (!parent.ClientRectangle.Contains(parent.PointToClient(screenPos)))
                return null;

            Control child;
            while ((child = parent.GetChildAtPoint(parent.PointToClient(screenPos), GetChildAtPointSkip.Invisible)) != null)
            {
                parent = child;
            }
            return parent;
        }

        private static bool ChangesValueOnWheel(Control control)
        {
            for (; control != null; control = control.Parent)
            {
                if (control is ComboBox || control is UpDownBase || control is TrackBar)
                    return true;
            }
            return false;
        }
    }
}
