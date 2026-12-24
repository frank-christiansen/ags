using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Text;

namespace AGS.Editor
{
    public static class Hacks
    {
        private const int WM_SETTEXT = 0xC;
        private const int WM_SETREDRAW = 0x0b;
        private const int WM_USER = 0x400;
        // RichTextBox messages
        private const int EM_SETSEL = 0x00B1;
        private const int EM_REPLACESEL = 0x00C2;
        private const int EM_GETSCROLLPOS = WM_USER + 221;
        private const int EM_SETSCROLLPOS = WM_USER + 222;
        private const int EM_SETMARGINS = 0xD3;
        private const int EC_LEFTMARGIN = 0x1;
        private const int EC_RIGHTMARGIN = 0x2;
        // TreeView messages
        private const int TV_FIRST = 0x1100;
        private const int TVM_GETEDITCONTROL = (TV_FIRST + 15);

        [DllImport("user32", CharSet = CharSet.Auto)]
        static extern int SendMessage(IntPtr hwnd, int wMsg, int wParam, IntPtr lParam);

        // NOTE: there are no window messages to send when running under Mono, therefore all
        // the methods here need an alternate solution, which may rely on Mono's implementation

        private static ScrollBar GetMonoScrollBar(TextBoxBase textBox, string name)
        {
            PropertyInfo property = typeof(TextBoxBase).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance);
            return (property != null) ? (ScrollBar)property.GetValue(textBox) : null;
        }

        /// <summary>
        /// Disable Control's redrawing itself.
        /// </summary>
        public static void SuspendDrawing(this Control control)
        {
            if (Utilities.IsMonoRunning())
                return;
            SendMessage(control.Handle, WM_SETREDRAW, 0, IntPtr.Zero);
        }

        /// <summary>
        /// Enable Controls' redrawing itself.
        /// </summary>
        public static void ResumeDrawing(this Control control)
        {
            if (!Utilities.IsMonoRunning())
                SendMessage(control.Handle, WM_SETREDRAW, 1, IntPtr.Zero);
            control.Invalidate();
        }

        /// <summary>
        /// Gets current RichTextBox scroll position.
        /// </summary>
        public static Point GetScrollPos(this RichTextBox rtb)
        {
            if (Utilities.IsMonoRunning())
            {
                ScrollBar hscroll = GetMonoScrollBar(rtb, "UIAHScrollBar");
                ScrollBar vscroll = GetMonoScrollBar(rtb, "UIAVScrollBar");
                return new Point(hscroll != null ? hscroll.Value : 0, vscroll != null ? vscroll.Value : 0);
            }

            IntPtr pnt = Marshal.AllocHGlobal(Marshal.SizeOf<Point>());
            SendMessage(rtb.Handle, EM_GETSCROLLPOS, 0, pnt);
            var pos = Marshal.PtrToStructure(pnt, typeof(Point));
            Marshal.FreeHGlobal(pnt);
            return (Point)pos;
        }

        /// <summary>
        /// Sets current RichTextBox scroll position.
        /// </summary>
        public static void SetScrollPos(this RichTextBox rtb, Point pos)
        {
            if (Utilities.IsMonoRunning())
            {
                SetMonoScrollBarValue(GetMonoScrollBar(rtb, "UIAHScrollBar"), pos.X);
                SetMonoScrollBarValue(GetMonoScrollBar(rtb, "UIAVScrollBar"), pos.Y);
                return;
            }

            IntPtr pnt = Marshal.AllocHGlobal(Marshal.SizeOf(pos));
            Marshal.StructureToPtr(pos, pnt, false);
            SendMessage(rtb.Handle, EM_SETSCROLLPOS, 0, pnt);
            Marshal.FreeHGlobal(pnt);
        }

        private static void SetMonoScrollBarValue(ScrollBar scrollBar, int value)
        {
            if (scrollBar != null && scrollBar.Enabled)
            {
                scrollBar.Value = Math.Max(scrollBar.Minimum, Math.Min(value, scrollBar.Maximum - scrollBar.LargeChange + 1));
            }
        }

        /// <summary>
        /// Erases a portion of the RichTextBox's text, starting from 'at' pos
        /// and following 'length' characters.
        /// WARNING: changes current selection.
        /// </summary>
        public static void EraseSelectedText(this RichTextBox rtb, int at, int length)
        {
            if (Utilities.IsMonoRunning())
            {
                rtb.ReplaceSelectedText(at, length, string.Empty);
                return;
            }

            SendMessage(rtb.Handle, EM_SETSEL, at, (IntPtr)at + length);
            SendMessage(rtb.Handle, EM_REPLACESEL, 0, IntPtr.Zero);
        }

        /// <summary>
        /// Replaces a portion of the RichTextBox's text, starting from 'at' pos
        /// and following 'length' characters. The 'newText' will be pasted instead.
        /// WARNING: changes current selection.
        /// </summary>
        public static void ReplaceSelectedText(this RichTextBox rtb, int at, int length, string newText)
        {
            if (Utilities.IsMonoRunning())
            {
                rtb.Select(at, length);
                rtb.SelectedText = newText;
                return;
            }

            IntPtr strPtr = Marshal.StringToHGlobalAuto(newText);
            SendMessage(rtb.Handle, EM_SETSEL, at, (IntPtr)at + length);
            SendMessage(rtb.Handle, EM_REPLACESEL, 0, strPtr);
            Marshal.FreeHGlobal(strPtr);
        }

        /// <summary>
        /// Sets RichTextBox's margins
        /// </summary>
        public static void SetRichTextBoxMargins(this RichTextBox rtb, int left, int right)
        {
            if (Utilities.IsMonoRunning())
                return; // not supported

            SendMessage(rtb.Handle, EM_SETMARGINS, (EC_LEFTMARGIN | EC_RIGHTMARGIN), (IntPtr)(right * 0x10000 + left));
        }

        private static TextBox GetMonoTreeViewEditBox(TreeView tree)
        {
            FieldInfo editField = typeof(TreeView).GetField("edit_text_box", BindingFlags.NonPublic | BindingFlags.Instance);
            return (editField != null) ? editField.GetValue(tree) as TextBox : null;
        }

        /// <summary>
        /// Mono's TreeView hides its edit box if there was any change in focus while the edit was
        /// starting, but the node remains in the editing state. This method restores the edit box.
        /// </summary>
        public static void ShowTreeViewEditBox(TreeView tree)
        {
            TextBox editBox = GetMonoTreeViewEditBox(tree);
            if (editBox != null && !editBox.Visible)
            {
                editBox.Visible = true;
                editBox.Focus();
                editBox.SelectAll();
            }
        }

        // Hack to get around the fact that the BeforeLabelEdit event provides no way to
        // let you change the text they're about to edit
        public static void SetTreeViewEditText(TreeView tree, string myText)
        {
            if (Utilities.IsMonoRunning())
            {
                TextBox editBox = GetMonoTreeViewEditBox(tree);
                if (editBox != null)
                {
                    editBox.Text = myText;
                    editBox.SelectAll();
                }
                return;
            }

            IntPtr editHandle = (IntPtr)SendMessage(tree.Handle, TVM_GETEDITCONTROL, 0, IntPtr.Zero);
            IntPtr strPtr = Marshal.StringToHGlobalAuto(myText);
            SendMessage(editHandle, WM_SETTEXT, 0, strPtr);
            Marshal.FreeHGlobal(strPtr);
        }

        /// <summary>
        /// Returns a collection of GridItems for the PropertyGrid.
        /// Reflection-based solution is taken from:
        /// https://stackoverflow.com/questions/5169179/how-to-enumerate-propertygrid-items
        /// </summary>
        public static GridItemCollection GetPropertyGridItems(PropertyGrid grid)
        {
            // First, try getting the root item by traversing up from the selected item
            var selItem = grid.SelectedGridItem;
            if (selItem != null)
            {
                for (; selItem.Parent != null; selItem = selItem.Parent) ;
                return selItem.GridItems;
            }

            // If the above did not work, then try using the reflection.
            // This, of course, will work so long as the internal implementation did not change.
            if (Utilities.IsMonoRunning())
            {
                PropertyInfo property = typeof(PropertyGrid).GetProperty("RootGridItem", BindingFlags.NonPublic | BindingFlags.Instance);
                GridItem rootItem = (property != null) ? (GridItem)property.GetValue(grid) : null;
                return (rootItem != null) ? rootItem.GridItems : null;
            }
            var field = grid.GetType().GetField("gridView", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null)
            {
                field = grid.GetType().GetField("_gridView", BindingFlags.NonPublic | BindingFlags.Instance);
                if (field == null)
                    return null;
            }

            var view = field.GetValue(grid);
            if (view == null)
                return null;

            try
            {
                return (GridItemCollection)view.GetType().InvokeMember("GetAllGridEntries", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance, null, view, null);
            }
            catch
            {
                return null;
            }
        }

        // The PropertyGrid doesn't provide a settable SelectedTab property. Well, it does now.
        public static void SetSelectedTabInPropertyGrid(PropertyGrid propGrid, int selectedTabIndex)
        {
            if ((selectedTabIndex < 0) || (selectedTabIndex >= propGrid.PropertyTabs.Count))
            {
                throw new ArgumentException("Invalid tab index to select: " + selectedTabIndex);
            }

            if (Utilities.IsMonoRunning())
            {
                typeof(PropertyGrid).InvokeMember("SelectPropertyTab", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.InvokeMethod,
                    null, propGrid, new object[] { propGrid.PropertyTabs[selectedTabIndex] });
                return;
            }

            FieldInfo buttonsField = propGrid.GetType().GetField("viewTabButtons", BindingFlags.NonPublic | BindingFlags.Instance);
            ToolStripButton[] viewTabButtons = (ToolStripButton[])buttonsField.GetValue(propGrid);
            ToolStripButton viewTabButton = viewTabButtons[selectedTabIndex];

            propGrid.GetType().InvokeMember("OnViewTabButtonClick", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.InvokeMethod, null, propGrid, new object[] { viewTabButton, EventArgs.Empty });
        }

        // Using explorer through the process interface opens a new window, this allows to keep an existing window and highlight a file in it
        // Taken from SO, with slight adjustments, from here https://stackoverflow.com/a/72200643
        [DllImport("shell32.dll", SetLastError = true)]
        public static extern int SHOpenFolderAndSelectItems(IntPtr pidlFolder, uint cidl, [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, uint dwFlags);

        [DllImport("shell32.dll", SetLastError = true)]
        public static extern void SHParseDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr bindingContext, [Out] out IntPtr pidl, uint sfgaoIn, [Out] out uint psfgaoOut);

        public static void ShowInExplorer(string filePath)
        {
            ShowInExplorer(System.IO.Path.GetDirectoryName(filePath), System.IO.Path.GetFileName(filePath));
        }
        public static void ShowInExplorer(string folderPath, string file)
        {
            IntPtr nativeFolder;
            uint psfgaoOut;
            SHParseDisplayName(folderPath, IntPtr.Zero, out nativeFolder, 0, out psfgaoOut);

            if (nativeFolder == IntPtr.Zero)
            {
                // can't find folder
                return;
            }

            IntPtr nativeFile = IntPtr.Zero;
            if (!string.IsNullOrEmpty(file))
            {
                SHParseDisplayName(System.IO.Path.Combine(folderPath, file), IntPtr.Zero, out nativeFile, 0, out psfgaoOut);
            }

            IntPtr[] fileArray;
            if (nativeFile == IntPtr.Zero)
            {
                // Open the folder without the file selected if we can't find the file
                fileArray = new IntPtr[] { nativeFolder };
            }
            else
            {
                fileArray = new IntPtr[] { nativeFile };
            }

            SHOpenFolderAndSelectItems(nativeFolder, (uint)fileArray.Length, fileArray, 0);

            Marshal.FreeCoTaskMem(nativeFolder);
            if (nativeFile != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(nativeFile);
            }
        }

        [DllImport("user32.dll")]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder buffer, int buflen);
        public delegate bool EnumThreadWndProc(IntPtr hWnd, IntPtr lp);
        [DllImport("user32.dll")]
        public static extern bool EnumThreadWindows(int tid, EnumThreadWndProc callback, IntPtr lp);
    }
}
