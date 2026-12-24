using AGS.Types;
using System;
using System.Drawing;

namespace AGS.Native
{
    /// <summary>
    /// Base for the classes which wrap a native object.
    /// </summary>
    public abstract class NativeObject : IDisposable
    {
        internal IntPtr Handle { get; private set; }

        internal NativeObject(IntPtr handle)
        {
            Handle = handle;
        }

        ~NativeObject()
        {
            Release();
        }

        public void Dispose()
        {
            Release();
            GC.SuppressFinalize(this);
        }

        internal abstract void FreeHandle();

        private void Release()
        {
            if (Handle != IntPtr.Zero)
                FreeHandle();
            Handle = IntPtr.Zero;
        }
    }

    public abstract class SpriteFile : NativeObject
    {
        public enum StorageFlags
        {
            OptimizeForSize = 0x01
        }

        public class RawSpriteData : NativeObject
        {
            public RawSpriteData() : base(NativeLibrary.AgsNative_CreateRawSprite()) { }

            internal override void FreeHandle()
            {
                NativeLibrary.AgsNative_FreeRawSprite(Handle);
            }
        }

        internal SpriteFile(IntPtr handle) : base(handle) { }
    }

    public class NativeBitmap : NativeObject
    {
        internal NativeBitmap(IntPtr handle) : base(handle) { }

        internal override void FreeHandle()
        {
            NativeLibrary.AgsNative_FreeBitmap(Handle);
        }
    }

    public class SpriteFileReader : SpriteFile
    {
        public SpriteFileReader(string filename) : this(filename, null) { }

        public SpriteFileReader(string spritesetFilename, string indexFilename)
            : base(NativeLibrary.AgsNative_OpenSpriteReader(spritesetFilename, indexFilename)) { }

        internal override void FreeHandle()
        {
            NativeLibrary.AgsNative_CloseSpriteReader(Handle);
        }

        public Bitmap LoadSprite(int spriteIndex, bool useAlphaChannel)
        {
            using (NativeBitmap bitmap = LoadSpriteAsNativeBitmap(spriteIndex))
            {
                if (bitmap == null)
                    return null;
                return NativeLibrary.ReadBitmap(NativeLibrary.AgsNative_GetBitmap(bitmap.Handle, useAlphaChannel));
            }
        }

        public NativeBitmap LoadSpriteAsNativeBitmap(int spriteIndex)
        {
            IntPtr bitmap = NativeLibrary.AgsNative_ReadSprite(Handle, spriteIndex);
            return bitmap == IntPtr.Zero ? null : new NativeBitmap(bitmap);
        }

        public RawSpriteData LoadSpriteAsRawData(int spriteIndex)
        {
            RawSpriteData rawData = new RawSpriteData();
            if (LoadSpriteAsRawData(spriteIndex, rawData))
                return rawData;
            rawData.Dispose();
            return null;
        }

        public bool LoadSpriteAsRawData(int spriteIndex, RawSpriteData rawData)
        {
            return NativeLibrary.AgsNative_ReadRawSprite(Handle, spriteIndex, rawData.Handle);
        }
    }

    public class SpriteFileIndex : NativeObject
    {
        internal SpriteFileIndex(IntPtr handle) : base(handle) { }

        internal override void FreeHandle()
        {
            NativeLibrary.AgsNative_FreeSpriteIndex(Handle);
        }
    }

    public class SpriteFileWriter : SpriteFile
    {
        public SpriteFileWriter(string filename)
            : base(NativeLibrary.AgsNative_OpenSpriteWriter(filename))
        {
            NativeLibrary.Check(Handle != IntPtr.Zero);
        }

        internal override void FreeHandle()
        {
            NativeLibrary.AgsNative_CloseSpriteWriter(Handle);
        }

        /// <summary>
        /// Initializes new sprite file with the given settings.
        /// </summary>
        public void Begin(int storeFlags, SpriteCompression compress)
        {
            NativeLibrary.AgsNative_BeginSpriteFile(Handle, storeFlags, (int)compress);
        }

        /// <summary>
        /// Writes bitmap into the file without any additional convertions.
        /// </summary>
        public void WriteBitmap(Bitmap image)
        {
            NativeLibrary.WithBitmap(image, (ref NativeBitmapData bmp) => NativeLibrary.AgsNative_WriteBitmap(Handle, ref bmp));
        }

        /// <summary>
        /// Converts bitmap according to the sprite's properties, and writes into the file.
        /// </summary>
        public void WriteBitmap(Bitmap image, SpriteImportTransparency transparency, int transColour,
            bool remapColours, bool useRoomBackgroundColours, bool alphaChannel)
        {
            NativeLibrary.WithBitmap(image, (ref NativeBitmapData bmp) => NativeLibrary.AgsNative_WriteSprite(
                Handle, ref bmp, (int)transparency, transColour, remapColours, useRoomBackgroundColours, alphaChannel));
        }

        /// <summary>
        /// Writes a native bitmap into the file without any additional convertions.
        /// </summary>
        public void WriteNativeBitmap(NativeBitmap bitmap)
        {
            NativeLibrary.AgsNative_WriteNativeBitmap(Handle, bitmap.Handle);
        }

        /// <summary>
        /// Writes a raw sprite data presented in internal spritefile format.
        /// </summary>
        public void WriteRawData(RawSpriteData data)
        {
            NativeLibrary.AgsNative_WriteRawSprite(Handle, data.Handle);
        }

        /// <summary>
        /// Writes an empty slot marker.
        /// </summary>
        public void WriteEmptySlot()
        {
            NativeLibrary.AgsNative_WriteEmptySlot(Handle);
        }

        /// <summary>
        /// Finalizes current format; no further writing is possible after this.
        /// Returns sprite index object which may be used to write sprite index file.
        /// </summary>
        public SpriteFileIndex End()
        {
            return new SpriteFileIndex(NativeLibrary.AgsNative_EndSpriteFile(Handle));
        }
    }

    public static class SpriteIndexFileWriter
    {
        public static void WriteSpriteIndex(string filename, SpriteFileIndex index)
        {
            NativeLibrary.AgsNative_WriteSpriteIndex(filename, index.Handle);
        }
    }
}
