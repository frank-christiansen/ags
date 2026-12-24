using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ScintillaNET
{
    // The control as it runs under Mono, where there is no native Scintilla window class.
    // The native library only edits, and draws into bitmaps; the windows, the input,
    // the timers and the clipboard are all Windows Forms ones.
    // See Editor/scintilla/mono for the native side.
    public partial class Scintilla
    {
        #region Fields

        internal static readonly bool IsMono = Environment.OSVersion.Platform == PlatformID.Unix;

        // PlatMono.h: MonoWindowKind
        private const int MONO_WINDOW_CALLTIP = 1;
        private const int MONO_WINDOW_LIST = 2;

        // PlatMono.h: ListBoxMono::MouseEvent
        private const int MONO_MOUSE_DOWN = 0;
        private const int MONO_MOUSE_MOVE = 1;
        private const int MONO_MOUSE_UP = 2;
        private const int MONO_MOUSE_DOUBLECLICK = 3;

        // Scintilla remembers how the copied text was selected, but the X11 clipboard only carries the text
        private static string monoCopiedText;
        private static int monoCopiedShape;

        private MonoCallbacks monoCallbacks; // referenced by the native side
        private readonly Timer[] monoTimers = new Timer[5];
        private readonly MonoPopup[] monoPopups = new MonoPopup[3];
        private System.Windows.Forms.VScrollBar monoVertical;
        private System.Windows.Forms.HScrollBar monoHorizontal;
        private bool monoVerticalShown;
        private bool monoHorizontalShown;
        private bool monoUpdatingScroll;
        private bool monoKeyConsumed;
        private char monoHighSurrogate;
        private bool monoDestroyed;

        #endregion Fields

        #region Creation

        private void MonoInitStyles()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.Opaque |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable,
                     true);

            monoVertical = new System.Windows.Forms.VScrollBar();
            monoHorizontal = new System.Windows.Forms.HScrollBar();
            foreach (ScrollBar bar in new ScrollBar[] { monoVertical, monoHorizontal })
            {
                bar.Visible = false;
                bar.TabStop = false;
                bar.Cursor = Cursors.Default;
                bar.ValueChanged += MonoScrollBar_ValueChanged;
                Controls.Add(bar);
            }
        }

        private void MonoCreate()
        {
            if (monoDestroyed)
                throw new ObjectDisposedException(GetType().Name);

            monoCallbacks = new MonoCallbacks
            {
                Notify = scn => MonoCall(() => MonoNotify(scn)),
                Invalidate = (left, top, right, bottom) => MonoCall(() => Invalidate(Rectangle.FromLTRB(left, top, right, bottom))),
                ScrollInfo = (vertPos, vertMax, vertPage, horzPos, horzMax, horzPage) =>
                    MonoCall(() => MonoUpdateScrollBars(vertPos, vertMax, vertPage, horzPos, horzMax, horzPage)),
                SetCursor = cursor => MonoCall(() => base.Cursor = MonoGetCursor(cursor)),
                SetTimer = (timer, millis) => MonoCall(() => MonoSetTimer(timer, millis)),
                PopupShow = (window, left, top, right, bottom) =>
                    MonoCall(() => MonoShowPopup(window, Rectangle.FromLTRB(left, top, right, bottom))),
                PopupHide = window => MonoCall(() => MonoHidePopup(window)),
                PopupInvalidate = window => MonoCall(() => monoPopups[window]?.Invalidate()),
                MonitorRect = (x, y, rect) => MonoCall(() => MonoGetMonitorRect(x, y, rect)),
                Copy = (text, length, shape) => MonoCall(() => MonoCopy(text, length, shape)),
                Paste = () => MonoCall(MonoPaste),
                GrabFocus = () => MonoCall(() => Focus())
            };

            int dpi;
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
                dpi = (int)g.DpiY;

            directFunction = MonoNative.AgsSci_DirectFunction;
            sciPtr = MonoNative.AgsSci_Create(ref monoCallbacks, dpi);
            InitControl();
            MonoLayout();
        }

        private void MonoDestroy()
        {
            monoDestroyed = true;
            if (sciPtr != IntPtr.Zero)
            {
                var ptr = sciPtr;
                sciPtr = IntPtr.Zero;
                MonoNative.AgsSci_Destroy(ptr);
            }

            foreach (var timer in monoTimers)
                timer?.Dispose();
            foreach (var popup in monoPopups)
                popup?.Dispose();
        }

        /// <summary>
        /// Exceptions must not get into the native code which called us.
        /// </summary>
        private static void MonoCall(MethodInvoker method)
        {
            try
            {
                method();
            }
            catch (Exception ex)
            {
                Application.OnThreadException(ex);
            }
        }

        private void MonoNotify(IntPtr scn)
        {
            if (sciPtr == IntPtr.Zero)
                return;

            // Same as the message that the parent window reflects on Windows
            var m = Message.Create(IsHandleCreated ? Handle : IntPtr.Zero, NativeMethods.WM_REFLECT + NativeMethods.WM_NOTIFY, IntPtr.Zero, scn);
            WmReflectNotify(ref m);
        }

        private void MonoSetTimer(int index, int millis)
        {
            var timer = monoTimers[index];
            if (timer == null)
            {
                if (millis == 0)
                    return;

                timer = monoTimers[index] = new Timer();
                timer.Tick += (sender, e) =>
                {
                    if (sciPtr != IntPtr.Zero)
                        MonoNative.AgsSci_Tick(sciPtr, index);
                };
            }

            timer.Stop();
            if (millis > 0)
            {
                timer.Interval = millis;
                timer.Start();
            }
        }

        private static Cursor MonoGetCursor(int cursor)
        {
            // Platform.h: Window::Cursor
            switch (cursor)
            {
                case 1: return Cursors.IBeam;
                case 3: return Cursors.UpArrow;
                case 4: return Cursors.WaitCursor;
                case 5: return Cursors.SizeWE;
                case 6: return Cursors.SizeNS;
                case 8: return Cursors.Hand;
                default: return Cursors.Arrow;
            }
        }

        #endregion Creation

        #region Layout and Painting

        private void MonoLayout()
        {
            if (sciPtr == IntPtr.Zero)
                return;

            var area = MonoTextArea;
            monoVertical.SetBounds(area.Width, 0, monoVertical.Width, area.Height);
            monoHorizontal.SetBounds(0, area.Height, area.Width, monoHorizontal.Height);
            MonoNative.AgsSci_Resize(sciPtr, area.Width, area.Height);
        }

        private Rectangle MonoTextArea
        {
            get
            {
                var client = ClientSize;
                return new Rectangle(0, 0,
                    Math.Max(client.Width - (monoVerticalShown ? monoVertical.Width : 0), 0),
                    Math.Max(client.Height - (monoHorizontalShown ? monoHorizontal.Height : 0), 0));
            }
        }

        private void MonoUpdateScrollBars(int vertPos, int vertMax, int vertPage, int horzPos, int horzMax, int horzPage)
        {
            var wasUpdating = monoUpdatingScroll;
            monoUpdatingScroll = true;
            var changed = MonoUpdateScrollBar(monoVertical, ref monoVerticalShown, vertPos, vertMax, vertPage);
            changed |= MonoUpdateScrollBar(monoHorizontal, ref monoHorizontalShown, horzPos, horzMax, horzPage);
            monoUpdatingScroll = wasUpdating;

            if (changed)
            {
                MonoLayout();
                Invalidate();
            }
        }

        private static bool MonoUpdateScrollBar(ScrollBar bar, ref bool shown, int pos, int max, int page)
        {
            var visible = page <= max;
            if (visible)
            {
                page = Math.Max(page, 1);
                bar.Maximum = max;
                bar.LargeChange = page;
                bar.SmallChange = bar is System.Windows.Forms.VScrollBar ? 1 : 20;
                bar.Value = Helpers.Clamp(pos, 0, max - page + 1);
            }

            if (visible == shown)
                return false;
            shown = visible;
            bar.Visible = visible;
            return true;
        }

        private void MonoScrollBar_ValueChanged(object sender, EventArgs e)
        {
            if (!monoUpdatingScroll && sciPtr != IntPtr.Zero)
                MonoNative.AgsSci_Scroll(sciPtr, sender == monoVertical ? 1 : 0, ((ScrollBar)sender).Value);
        }

        /// <summary>
        /// Raises the Resize event.
        /// </summary>
        /// <param name="e">An EventArgs that contains the event data.</param>
        protected override void OnResize(EventArgs e)
        {
            if (IsMono)
                MonoLayout();

            base.OnResize(e);
        }

        /// <summary>
        /// Raises the Paint event.
        /// </summary>
        /// <param name="e">A PaintEventArgs that contains the event data.</param>
        protected override void OnPaint(PaintEventArgs e)
        {
            if (IsMono)
                MonoPaint(e.Graphics, e.ClipRectangle);

            base.OnPaint(e);
        }

        private void MonoPaint(Graphics g, Rectangle clip)
        {
            var ptr = SciPointer;
            var full = MonoTextArea;

            // The corner between the scroll bars
            if (monoVerticalShown && monoHorizontalShown)
                g.FillRectangle(SystemBrushes.Control, full.Width, full.Height, monoVertical.Width, monoHorizontal.Height);

            clip.Intersect(full);
            var completed = true;
            MonoPaintBitmap(g, clip, (pixels, stride) =>
                completed = MonoNative.AgsSci_Paint(ptr, pixels, stride, clip.Left, clip.Top, clip.Right, clip.Bottom) != 0);

            if (!completed)
            {
                // Styling the text changed something outside of the clip area
                using (var whole = CreateGraphics())
                {
                    MonoPaintBitmap(whole, full, (pixels, stride) =>
                        MonoNative.AgsSci_Paint(ptr, pixels, stride, full.Left, full.Top, full.Right, full.Bottom));
                }
            }
        }

        /// <summary>
        /// Lets the native side draw an area.
        /// </summary>
        private static void MonoPaintBitmap(Graphics g, Rectangle area, Action<IntPtr, int> paint)
        {
            if (area.Width <= 0 || area.Height <= 0)
                return;

            using (var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
            {
                var data = bitmap.LockBits(new Rectangle(Point.Empty, area.Size), ImageLockMode.WriteOnly, bitmap.PixelFormat);
                try
                {
                    paint(data.Scan0, data.Stride);
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }

                g.DrawImageUnscaled(bitmap, area.Location);
            }
        }

        #endregion Layout and Painting

        #region Popups

        private void MonoShowPopup(int window, Rectangle bounds)
        {
            var popup = monoPopups[window];
            if (popup == null)
                popup = monoPopups[window] = new MonoPopup(this, window);

            bounds.Location = PointToScreen(bounds.Location);
            popup.Bounds = bounds;
            popup.Visible = true;
            popup.Invalidate();
        }

        private void MonoHidePopup(int window)
        {
            var popup = monoPopups[window];
            if (popup != null)
                popup.Visible = false;
        }

        private void MonoGetMonitorRect(int x, int y, IntPtr rect)
        {
            var bounds = Screen.FromPoint(PointToScreen(new Point(x, y))).WorkingArea;
            bounds.Location = PointToClient(bounds.Location);
            Marshal.Copy(new[] { bounds.Left, bounds.Top, bounds.Right, bounds.Bottom }, 0, rect, 4);
        }

        #endregion Popups

        #region Clipboard

        private static void MonoCopy(IntPtr text, int length, int shape)
        {
            monoCopiedText = Helpers.GetString(text, length, Encoding.UTF8);
            monoCopiedShape = shape;
            if (monoCopiedText.Length > 0)
                Clipboard.SetText(monoCopiedText, TextDataFormat.UnicodeText);
        }

        private void MonoPaste()
        {
            var text = Clipboard.GetText(TextDataFormat.UnicodeText);
            if (string.IsNullOrEmpty(text))
                return;

            var bytes = Encoding.UTF8.GetBytes(text);
            MonoNative.AgsSci_Paste(SciPointer, bytes, bytes.Length, text == monoCopiedText ? monoCopiedShape : 0);
        }

        #endregion Clipboard

        #region Input

        private static int MonoModifiers(Keys keys)
        {
            // Same values as SCMOD_SHIFT, SCMOD_CTRL and SCMOD_ALT
            return (int)(keys & Keys.Modifiers) >> 16;
        }

        /// <summary>
        /// Determines whether the specified key is a regular input key or a special key that requires preprocessing.
        /// </summary>
        /// <param name="keyData">One of the Keys values.</param>
        /// <returns>true if the specified key is a regular input key; otherwise, false.</returns>
        protected override bool IsInputKey(Keys keyData)
        {
            if (IsMono)
            {
                // Native Scintilla answers WM_GETDLGCODE with DLGC_WANTALLKEYS.
                // Mono would also use Alt with a navigation key to change the focus.
                var keyCode = keyData & Keys.KeyCode;
                return (keyData & Keys.Alt) == 0 || (keyCode >= Keys.PageUp && keyCode <= Keys.Delete);
            }

            return base.IsInputKey(keyData);
        }

        /// <summary>
        /// Determines if a character is an input character that the control recognizes.
        /// </summary>
        /// <param name="charCode">The character to test.</param>
        /// <returns>true if the character should be sent directly to the control and not preprocessed; otherwise, false.</returns>
        protected override bool IsInputChar(char charCode)
        {
            return IsMono || base.IsInputChar(charCode);
        }

        /// <summary>
        /// Raises the KeyDown event.
        /// </summary>
        /// <param name="e">A KeyEventArgs that contains the event data.</param>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (IsMono)
            {
                monoKeyConsumed = false;
                if (!e.Handled)
                {
                    monoKeyConsumed = MonoNative.AgsSci_Key(SciPointer, Helpers.TranslateKeys(e.KeyCode), MonoModifiers(e.KeyData)) != 0;
                    e.Handled = monoKeyConsumed;
                }
            }
        }

        /// <summary>
        /// Raises the KeyPress event.
        /// </summary>
        /// <param name="e">A KeyPressEventArgs that contains the event data.</param>
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);

            if (IsMono && !e.Handled)
            {
                e.Handled = true;
                MonoAddChar(e.KeyChar);
            }
        }

        private void MonoAddChar(char ch)
        {
            // Key combinations are not text, except for those made with AltGr
            var modifiers = ModifierKeys & (Keys.Control | Keys.Alt);
            if (monoKeyConsumed || char.IsControl(ch) || modifiers == Keys.Control)
                return;

            string text;
            if (char.IsHighSurrogate(ch))
            {
                monoHighSurrogate = ch;
                return;
            }
            else if (char.IsLowSurrogate(ch))
            {
                text = new string(new[] { monoHighSurrogate, ch });
            }
            else
            {
                text = ch.ToString();
            }

            var bytes = Encoding.UTF8.GetBytes(text);
            MonoNative.AgsSci_Text(SciPointer, bytes, bytes.Length);
        }

        /// <summary>
        /// Raises the MouseDown event.
        /// </summary>
        /// <param name="e">A MouseEventArgs that contains the event data.</param>
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (IsMono && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right))
            {
                Focus();
                MonoNative.AgsSci_MouseDown(SciPointer, e.Button == MouseButtons.Right ? 1 : 0, e.X, e.Y, MonoModifiers(ModifierKeys));
            }

            base.OnMouseDown(e);
        }

        /// <summary>
        /// Raises the MouseMove event.
        /// </summary>
        /// <param name="e">A MouseEventArgs that contains the event data.</param>
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (IsMono)
                MonoNative.AgsSci_MouseMove(SciPointer, e.X, e.Y, MonoModifiers(ModifierKeys));

            base.OnMouseMove(e);
        }

        private void MonoMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                MonoNative.AgsSci_MouseUp(SciPointer, e.X, e.Y, MonoModifiers(ModifierKeys));
        }

        /// <summary>
        /// Raises the MouseLeave event.
        /// </summary>
        /// <param name="e">An EventArgs that contains the event data.</param>
        protected override void OnMouseLeave(EventArgs e)
        {
            if (IsMono && sciPtr != IntPtr.Zero)
                MonoNative.AgsSci_MouseLeave(sciPtr);

            base.OnMouseLeave(e);
        }

        /// <summary>
        /// Raises the MouseWheel event.
        /// </summary>
        /// <param name="e">A MouseEventArgs that contains the event data.</param>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);

            if (IsMono)
                MonoWheel(e);
        }

        private void MonoWheel(MouseEventArgs e)
        {
            MonoNative.AgsSci_MouseWheel(SciPointer, e.Delta, SystemInformation.MouseWheelScrollLines, MonoModifiers(ModifierKeys));
        }

        /// <summary>
        /// Raises the GotFocus event.
        /// </summary>
        /// <param name="e">An EventArgs that contains the event data.</param>
        protected override void OnGotFocus(EventArgs e)
        {
            if (IsMono)
                MonoNative.AgsSci_Focus(SciPointer, 1);

            base.OnGotFocus(e);
        }

        /// <summary>
        /// Raises the LostFocus event.
        /// </summary>
        /// <param name="e">An EventArgs that contains the event data.</param>
        protected override void OnLostFocus(EventArgs e)
        {
            if (IsMono && sciPtr != IntPtr.Zero)
                MonoNative.AgsSci_Focus(sciPtr, 0);

            base.OnLostFocus(e);
        }

        #endregion Input

        #region Types

        // Must match Scintilla::MonoCallbacks (PlatMono.h)
        [StructLayout(LayoutKind.Sequential)]
        private struct MonoCallbacks
        {
            public PointerCallback Notify;
            public RectCallback Invalidate;
            public ScrollInfoCallback ScrollInfo;
            public IntCallback SetCursor;
            public TimerCallback SetTimer;
            public PopupShowCallback PopupShow;
            public IntCallback PopupHide;
            public IntCallback PopupInvalidate;
            public MonitorRectCallback MonitorRect;
            public CopyCallback Copy;
            public PlainCallback Paste;
            public PlainCallback GrabFocus;

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void PlainCallback();

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void PointerCallback(IntPtr ptr);

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void IntCallback(int value);

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void RectCallback(int left, int top, int right, int bottom);

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void ScrollInfoCallback(int vertPos, int vertMax, int vertPage, int horzPos, int horzMax, int horzPage);

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void TimerCallback(int timer, int millis);

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void PopupShowCallback(int window, int left, int top, int right, int bottom);

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void MonitorRectCallback(int x, int y, IntPtr rect);

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            public delegate void CopyCallback(IntPtr text, int length, int shape);
        }

        private static class MonoNative
        {
            private const string DLL_NAME = "agsscintilla";

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr AgsSci_Create(ref MonoCallbacks callbacks, int dpi);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_Destroy(IntPtr sci);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern IntPtr AgsSci_DirectFunction(IntPtr sci, int message, IntPtr wParam, IntPtr lParam);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_Resize(IntPtr sci, int width, int height);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern int AgsSci_Paint(IntPtr sci, IntPtr pixels, int stride, int left, int top, int right, int bottom);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_PopupPaint(IntPtr sci, int window, IntPtr pixels, int stride, int width, int height);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_PopupMouse(IntPtr sci, int window, int mouseEvent, int x, int y);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_Tick(IntPtr sci, int timer);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_Scroll(IntPtr sci, int vertical, int position);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern int AgsSci_Key(IntPtr sci, int key, int modifiers);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_Text(IntPtr sci, byte[] text, int length);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_MouseDown(IntPtr sci, int rightButton, int x, int y, int modifiers);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_MouseMove(IntPtr sci, int x, int y, int modifiers);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_MouseUp(IntPtr sci, int x, int y, int modifiers);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_MouseLeave(IntPtr sci);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_MouseWheel(IntPtr sci, int delta, int lines, int modifiers);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_Focus(IntPtr sci, int focused);

            [DllImport(DLL_NAME, CallingConvention = CallingConvention.Cdecl)]
            public static extern void AgsSci_Paste(IntPtr sci, byte[] text, int length, int shape);
        }

        /// <summary>
        /// Window of the autocompletion list or of the call tip, which never gets activated.
        /// </summary>
        private sealed class MonoPopup : Control
        {
            private const int WM_MOUSEACTIVATE = 0x0021;
            private const int MA_NOACTIVATE = 3;
            private const int WS_POPUP = unchecked((int)0x80000000);
            private const int WS_EX_TOPMOST = 0x00000008;
            private const int WS_EX_TOOLWINDOW = 0x00000080;

            private readonly Scintilla owner;
            private readonly int window;

            public MonoPopup(Scintilla owner, int window)
            {
                this.owner = owner;
                this.window = window;
                Visible = false;
                SetStyle(ControlStyles.Selectable, false);
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
                SetTopLevel(true);
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.Style = WS_POPUP;
                    cp.ExStyle = WS_EX_TOPMOST | WS_EX_TOOLWINDOW;
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_MOUSEACTIVATE)
                {
                    m.Result = new IntPtr(MA_NOACTIVATE);
                    return;
                }

                base.WndProc(ref m);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (owner.sciPtr != IntPtr.Zero)
                {
                    MonoPaintBitmap(e.Graphics, ClientRectangle, (pixels, stride) =>
                        MonoNative.AgsSci_PopupPaint(owner.sciPtr, window, pixels, stride, ClientSize.Width, ClientSize.Height));
                }
            }

            private void SendMouse(int mouseEvent, MouseEventArgs e)
            {
                if (owner.sciPtr != IntPtr.Zero && e.Button == MouseButtons.Left)
                    MonoNative.AgsSci_PopupMouse(owner.sciPtr, window, mouseEvent, e.X, e.Y);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                SendMouse(e.Clicks > 1 ? MONO_MOUSE_DOUBLECLICK : MONO_MOUSE_DOWN, e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                SendMouse(MONO_MOUSE_MOVE, e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                SendMouse(MONO_MOUSE_UP, e);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                owner.MonoWheel(e);
            }
        }

        #endregion Types
    }
}
