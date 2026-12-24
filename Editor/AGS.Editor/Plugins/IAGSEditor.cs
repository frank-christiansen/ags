using System;
using System.Runtime.InteropServices;

namespace AGS.Editor
{
    // Yuck -- this whole thing is horrible, but then so is interop
    // between C# and flat DLL's. Hey, be glad it works at all!

    /// <summary>
    /// The AGSEditor interface that is passed to the native code plugins
    /// </summary>
    [StructLayout(LayoutKind.Explicit)]
    public class IAGSEditorForNativePlugins
    {
#if AGS_UNIX
        // Native plugins are always 64-bit there
        private const int POINTER_SIZE = 8;
#else
        private const int POINTER_SIZE = 4;
#endif
        public const int VTABLE_BYTE_OFFSET = POINTER_SIZE + 8;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
		public delegate IntPtr GetEditorHandleDelegate(IAGSEditorForNativePlugins instance);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
		public delegate IntPtr GetWindowHandleDelegate(IAGSEditorForNativePlugins instance);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
		public delegate void RegisterScriptHeaderDelegate(IAGSEditorForNativePlugins instance, string headerText);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
		public delegate void UnRegisterScriptHeaderDelegate(IAGSEditorForNativePlugins instance, string headerText);

        [FieldOffset(0)]
        public IntPtr vtablePtr;
        [FieldOffset(POINTER_SIZE)]
        public int version;
        [FieldOffset(POINTER_SIZE + 4)]
        public int pluginID;

        [FieldOffset(VTABLE_BYTE_OFFSET)]
        public IntPtr GetEditorHandle;
        [FieldOffset(VTABLE_BYTE_OFFSET + POINTER_SIZE)]
        public IntPtr GetWindowHandle;
        [FieldOffset(VTABLE_BYTE_OFFSET + POINTER_SIZE * 2)]
        public IntPtr RegisterScriptHeader;
        [FieldOffset(VTABLE_BYTE_OFFSET + POINTER_SIZE * 3)]
        public IntPtr UnregisterScriptHeader;
    }
}
