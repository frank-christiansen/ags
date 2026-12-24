using AGS.Types;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AGS.Native
{
    /// <summary>
    /// Description of a locked managed bitmap; must match ManagedBitmap in agsnative_mono.cpp
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeBitmapData
    {
        public IntPtr Pixels;
        public IntPtr Palette; // in ARGB
        public int Width;
        public int Height;
        public int Stride;
        public int ColorDepth;
        public int PaletteLength;
        public int HasAlpha;
    }

    /// <summary>
    /// Imports of the native library, and general helpers for calling it.
    /// </summary>
    internal static class NativeLibrary
    {
        private const string LIB = "agsnative";

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void MessageBoxCallback(IntPtr text, IntPtr caption);

        [DllImport(LIB)] private static extern IntPtr AgsNative_GetError();
        [DllImport(LIB)] private static extern IntPtr AgsNative_GetData(out int length);
        [DllImport(LIB)] public static extern void AgsNative_SetMessageBoxCallback(MessageBoxCallback callback);

        // Painting
        [DllImport(LIB)] private static extern IntPtr AgsNative_BeginPaint(int clipX, int clipY, int clipW, int clipH);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool AgsNative_GetPaintedImage(IntPtr hdc, int index, out IntPtr pixels, out int stride,
            out int x, out int y, out int width, out int height);
        [DllImport(LIB)] private static extern void AgsNative_EndPaint(IntPtr hdc);

        // Initialization and game settings
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_Initialize();
        [DllImport(LIB)] public static extern void AgsNative_Shutdown();
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_SetGameDir(string path);
        [DllImport(LIB)] public static extern void AgsNative_SetPaletteEntry(int index, int r, int g, int b);
        [DllImport(LIB)] public static extern void AgsNative_PaletteUpdated();
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_UpdateGame(byte[] data, int length);

        // Fonts
        [DllImport(LIB)] public static extern void AgsNative_SetFontCount(int count);
        [DllImport(LIB)] public static extern void AgsNative_FreeFont(int font);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_UpdateFont(int font, byte[] data, int length, bool forceUpdate);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ReloadFont(int font);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_MeasureFontHeight(string filename, int pixelHeight, out int height);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ImportSCIFont(string filename, int font);
        [DllImport(LIB)] public static extern void AgsNative_GetFontMetrics(int font, out int lastChar, out int left, out int top, out int width, out int height);
        [DllImport(LIB)] public static extern void AgsNative_GetFontValidCharacters(int font);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawFont(IntPtr hdc, int font, bool ansiMode, bool onlyValidChars,
            int dc_atx, int dc_aty, int draw_atx, int draw_aty, int cell_w, int cell_h, int cell_space_x, int cell_space_y,
            int col_count, int row_count, int first_cell, float scaling);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawText(IntPtr hdc, byte[] text, int font, bool rightToLeft, bool drawOutline,
            int dc_atx, int dc_aty, int dc_width, int dc_height, int text_atx, int text_aty, int max_width, float scaling);

        // Sprites
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ResetSpriteFile(string spriteFile, string indexFile);
        [DllImport(LIB)] public static extern void AgsNative_DetachSpriteFile();
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_GetSpritesModified();
        [DllImport(LIB)] public static extern void AgsNative_SetSpritesModified(bool modified);
        [DllImport(LIB)] public static extern int AgsNative_GetSpriteCompression();
        [DllImport(LIB)] public static extern int AgsNative_GetSpriteStoreFlags();
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_SaveSprites(string spriteFile, string indexFile, int storeFlags, int compress,
            [MarshalAs(UnmanagedType.I1)] out bool indexSaved);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_RegisterSprite(int slot, int flags);
        [DllImport(LIB)] public static extern int AgsNative_GetSpriteSlotCount();
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DoesSpriteExist(int slot);
        [DllImport(LIB)] public static extern void AgsNative_DeleteSprite(int slot);
        [DllImport(LIB)] public static extern int AgsNative_GetSpriteColorDepth(int slot);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_LoadSprite(int slot, out int width, out int height, out int colorDepth);
        [DllImport(LIB)] public static extern void AgsNative_GetSpriteInfo(int slot, out int width, out int height, out int flags);
        [DllImport(LIB)] public static extern int AgsNative_FindFreeSprite(int slot, int[] replaceable, int count);
        [DllImport(LIB)] public static extern void AgsNative_ChangeSpriteNumber(int oldSlot, int newSlot);
        [DllImport(LIB)] public static extern void AgsNative_ChangeSpriteNumbers(int[] oldSlots, int[] newSlots, int count);
        [DllImport(LIB)] public static extern void AgsNative_UpdateSpriteResolution(int slot, bool varRes, bool highRes);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_CropSprites(int[] slots, int count, bool symmetric, out int left, out int top, out int width, out int height);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ImportSprite(ref int slot, ref NativeBitmapData bmp, int importMethod, int transColour,
            bool remapColours, bool useRoomBackgroundColours, bool alphaChannel);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_GetSpriteBitmap(int slot);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_GetSpriteBitmap32(int slot, int width, int height);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawSprite(IntPtr hdc, int x, int y, int slot, bool flip);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawSpriteStretch(IntPtr hdc, int x, int y, int width, int height, int slot, bool flip);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawBlockOfColour(IntPtr hdc, int x, int y, int width, int height, int colour);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawViewLoop(IntPtr hdc, int[] pics, byte[] flipped, int frameCount,
            int x, int y, int size, int[] selected, int selectedCount);

        // Sprite files
        [DllImport(LIB)] public static extern IntPtr AgsNative_OpenSpriteReader(string filename, string indexFilename);
        [DllImport(LIB)] public static extern void AgsNative_CloseSpriteReader(IntPtr reader);
        [DllImport(LIB)] public static extern IntPtr AgsNative_ReadSprite(IntPtr reader, int slot);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_GetBitmap(IntPtr bmp, bool useAlpha);
        [DllImport(LIB)] public static extern void AgsNative_FreeBitmap(IntPtr bmp);
        [DllImport(LIB)] public static extern IntPtr AgsNative_CreateRawSprite();
        [DllImport(LIB)] public static extern void AgsNative_FreeRawSprite(IntPtr raw);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ReadRawSprite(IntPtr reader, int slot, IntPtr raw);
        [DllImport(LIB)] public static extern IntPtr AgsNative_OpenSpriteWriter(string filename);
        [DllImport(LIB)] public static extern void AgsNative_CloseSpriteWriter(IntPtr writer);
        [DllImport(LIB)] public static extern void AgsNative_BeginSpriteFile(IntPtr writer, int storeFlags, int compress);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_WriteBitmap(IntPtr writer, ref NativeBitmapData bmp);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_WriteSprite(IntPtr writer, ref NativeBitmapData bmp, int importMethod,
            int transColour, bool remapColours, bool useRoomBackgroundColours, bool alphaChannel);
        [DllImport(LIB)] public static extern void AgsNative_WriteNativeBitmap(IntPtr writer, IntPtr bmp);
        [DllImport(LIB)] public static extern void AgsNative_WriteRawSprite(IntPtr writer, IntPtr raw);
        [DllImport(LIB)] public static extern void AgsNative_WriteEmptySlot(IntPtr writer);
        [DllImport(LIB)] public static extern IntPtr AgsNative_EndSpriteFile(IntPtr writer);
        [DllImport(LIB)] public static extern void AgsNative_FreeSpriteIndex(IntPtr index);
        [DllImport(LIB)] public static extern void AgsNative_WriteSpriteIndex(string filename, IntPtr index);

        // GUI
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawGUI(IntPtr hdc, int x, int y, byte[] data, int length, int resolutionFactor,
            float scale, int controlTransparency, int selectedControl);

        // Rooms
        [DllImport(LIB)] public static extern IntPtr AgsNative_LoadRoom(string filename, int number, bool forEditing);
        [DllImport(LIB)] public static extern void AgsNative_FreeRoom(IntPtr room);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_SaveRoom(IntPtr room, string filename, byte[] data, int length, IntPtr script, int backgroundCount);
        [DllImport(LIB)] public static extern int AgsNative_GetLoadedRoomNumber();
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_LoadRoomScript(string filename, [MarshalAs(UnmanagedType.I1)] out bool hasScript);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawRoomBackground(IntPtr hdc, IntPtr room, int x, int y, int bgnum, float scale,
            int maskType, int selectedArea, int maskTransparency);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ImportBackground(IntPtr room, int bgnum, ref NativeBitmapData bmp, bool exactPalette,
            bool sharePalette, int width, int height, int resolution, int maskResolution);
        [DllImport(LIB)] public static extern void AgsNative_GetBackgroundInfo(IntPtr room, out int count, out int colorDepth);
        [DllImport(LIB)] public static extern void AgsNative_DeleteBackground(IntPtr room, int bgnum);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_GetBackground(IntPtr room, int bgnum);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_GetBackground32(IntPtr room, int bgnum, int width, int height);
        [DllImport(LIB)] public static extern void AgsNative_AdjustRoomResolution(IntPtr room);
        [DllImport(LIB)] public static extern void AgsNative_AdjustRoomMasks(IntPtr room, int maskResolution);
        [DllImport(LIB)] public static extern void AgsNative_DrawLineOntoMask(IntPtr room, int mask, int x1, int y1, int x2, int y2, int color);
        [DllImport(LIB)] public static extern void AgsNative_DrawRectOntoMask(IntPtr room, int mask, int x1, int y1, int x2, int y2, int color);
        [DllImport(LIB)] public static extern void AgsNative_DrawFillOntoMask(IntPtr room, int mask, int x, int y, int color);
        [DllImport(LIB)] public static extern int AgsNative_GetMaskPixel(IntPtr room, int mask, int x, int y);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ImportMask(IntPtr room, int mask, ref NativeBitmapData bmp);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ExportMask(IntPtr room, int mask);
        [DllImport(LIB)] public static extern void AgsNative_CreateUndoBuffer(IntPtr room, int mask);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DoesUndoBufferExist();
        [DllImport(LIB)] public static extern void AgsNative_ClearUndoBuffer();
        [DllImport(LIB)] public static extern void AgsNative_RestoreFromUndoBuffer(IntPtr room, int mask);
        [DllImport(LIB)] public static extern void AgsNative_SetGreyedOutMasksEnabled(bool enabled);
        [DllImport(LIB)] public static extern void AgsNative_CreateBuffer(int width, int height);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_DrawSpriteToBuffer(int slot, int x, int y, float scale);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_RenderBuffer(IntPtr hdc);

        // Import of games and templates
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ImportGame(string filename);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_LoadTemplateFile(string filename, bool isRoom);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ExtractTemplateFiles(string filename);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ExtractRoomTemplateFiles(string filename, int roomNumber);

        // Script compiler
        [DllImport(LIB)] public static extern void AgsNative_GetScriptExtensions();
        [DllImport(LIB)] public static extern IntPtr AgsNative_CompileScript(string name, byte[] data, int length, ulong options, string editorVersion);
        [DllImport(LIB)] public static extern void AgsNative_FreeScript(IntPtr script);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_WriteScript(IntPtr script);

        // Misc
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_ReadIniFile(string filename);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_WriteIniFile(string filename, byte[] data, int length, bool merge);
        [DllImport(LIB)] [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool AgsNative_GetIntConstant(string name, out int value);
        [DllImport(LIB)] private static extern IntPtr AgsNative_GetStringConstant(string name);

        /// <summary>
        /// Gets the text of the last error, or an empty string if there was none.
        /// </summary>
        public static string GetError()
        {
            return PtrToString(AgsNative_GetError());
        }

        /// <summary>
        /// Throws an exception if the native call was not successful.
        /// </summary>
        public static void Check(bool success)
        {
            if (!success)
                throw new AGSEditorException(GetError());
        }

        /// <summary>
        /// Reads data which was generated by the last native call.
        /// </summary>
        public static NativeReader GetData()
        {
            int length;
            IntPtr ptr = AgsNative_GetData(out length);
            byte[] data = new byte[length];
            Marshal.Copy(ptr, data, 0, length);
            return new NativeReader(data);
        }

        public static string GetStringConstant(string name)
        {
            IntPtr ptr = AgsNative_GetStringConstant(name);
            return ptr == IntPtr.Zero ? null : PtrToString(ptr);
        }

        public static string PtrToString(IntPtr ptr)
        {
            return Marshal.PtrToStringAnsi(ptr); // this is UTF-8 on Mono
        }

        /// <summary>
        /// Lets native code paint, and transfers the result onto the given device context.
        /// </summary>
        public static void Paint(IntPtr hdc, Func<IntPtr, bool> paint)
        {
            using (Graphics g = Graphics.FromHdc(hdc))
            {
                // Mono does not tell the size of the surface, nor copies the clipping from the
                // original Graphics, but there's no use in painting anything beyond the desktop
                Rectangle clip = new Rectangle(Point.Empty, SystemInformation.VirtualScreen.Size);
                IntPtr nativeDC = AgsNative_BeginPaint(clip.X, clip.Y, clip.Width, clip.Height);
                try
                {
                    Check(paint(nativeDC));

                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    IntPtr pixels;
                    int stride, x, y, width, height;
                    for (int i = 0; AgsNative_GetPaintedImage(nativeDC, i, out pixels, out stride, out x, out y, out width, out height); ++i)
                    {
                        using (Bitmap bmp = new Bitmap(width, height, stride, PixelFormat.Format32bppRgb, pixels))
                        {
                            g.DrawImage(bmp, new Rectangle(x, y, width, height));
                        }
                    }
                }
                finally
                {
                    AgsNative_EndPaint(nativeDC);
                }
            }
        }

        public delegate bool BitmapFunc(ref NativeBitmapData data);

        /// <summary>
        /// Calls native function, giving it an access to the managed bitmap's pixels.
        /// </summary>
        public static void WithBitmap(Bitmap bmp, BitmapFunc func)
        {
            int colorDepth;
            PixelFormat format = bmp.PixelFormat;
            switch (format)
            {
                case PixelFormat.Format1bppIndexed: colorDepth = 1; break;
                case PixelFormat.Format4bppIndexed: colorDepth = 4; break;
                case PixelFormat.Format8bppIndexed: colorDepth = 8; break;
                case PixelFormat.Format16bppRgb555: colorDepth = 15; break;
                case PixelFormat.Format16bppRgb565: colorDepth = 16; break;
                case PixelFormat.Format24bppRgb: colorDepth = 24; break;
                case PixelFormat.Format32bppRgb:
                case PixelFormat.Format32bppArgb: colorDepth = 32; break;
                case PixelFormat.Format32bppPArgb: colorDepth = 32; format = PixelFormat.Format32bppArgb; break;
                case PixelFormat.Format48bppRgb:
                case PixelFormat.Format64bppArgb:
                case PixelFormat.Format64bppPArgb:
                    throw new AGSEditorException("The source image is 48-bit or 64-bit colour. AGS does not support images with a colour depth higher than 32-bit. Make sure that your paint program is producing 32-bit or lower images, and not 48-bit images.");
                default:
                    throw new AGSEditorException(string.Format("Unsupported pixel format: \"{0}\"", bmp.PixelFormat));
            }

            int[] palette = new int[0];
            bool hasAlpha = Image.IsAlphaPixelFormat(bmp.PixelFormat);
            if (colorDepth <= 8)
            {
                ColorPalette colorPalette = bmp.Palette;
                palette = Array.ConvertAll(colorPalette.Entries, c => c.ToArgb());
                hasAlpha |= Array.Exists(colorPalette.Entries, c => (c.A != 0) && (c.A != 255));
            }

            GCHandle paletteHandle = GCHandle.Alloc(palette, GCHandleType.Pinned);
            BitmapData bmpData = null;
            try
            {
                bmpData = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, format);
                NativeBitmapData data = new NativeBitmapData();
                data.Pixels = bmpData.Scan0;
                data.Palette = paletteHandle.AddrOfPinnedObject();
                data.Width = bmp.Width;
                data.Height = bmp.Height;
                data.Stride = bmpData.Stride;
                data.ColorDepth = colorDepth;
                data.PaletteLength = palette.Length;
                data.HasAlpha = hasAlpha ? 1 : 0;
                Check(func(ref data));
            }
            finally
            {
                if (bmpData != null)
                    bmp.UnlockBits(bmpData);
                paletteHandle.Free();
            }
        }

        /// <summary>
        /// Creates managed bitmap from the data which was generated by the last native call.
        /// </summary>
        public static Bitmap ReadBitmap(bool success)
        {
            Check(success);
            NativeReader reader = GetData();
            int width = reader.ReadInt();
            int height = reader.ReadInt();
            int colorDepth = reader.ReadInt();
            bool hasAlpha = reader.ReadBool();
            PixelFormat format = (colorDepth == 8) ? PixelFormat.Format8bppIndexed :
                (colorDepth == 24) ? PixelFormat.Format24bppRgb :
                hasAlpha ? PixelFormat.Format32bppArgb : PixelFormat.Format32bppRgb;

            Bitmap bmp = new Bitmap(width, height, format);
            if (colorDepth == 8)
            {
                ColorPalette palette = bmp.Palette;
                for (int i = 0; i < 256; ++i)
                    palette.Entries[i] = Color.FromArgb(reader.ReadInt());
                // Need to set this back to make it pick up the changes
                bmp.Palette = palette;
            }

            BitmapData bmpData = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, format);
            for (int y = 0; y < height; ++y)
            {
                byte[] row = reader.ReadBytes();
                Marshal.Copy(row, 0, new IntPtr(bmpData.Scan0.ToInt64() + (long)y * bmpData.Stride), row.Length);
            }
            bmp.UnlockBits(bmpData);
            return bmp;
        }
    }
}
