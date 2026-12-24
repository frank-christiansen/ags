using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace AGS.Editor.Resources
{
    public class ResourceManager
    {
        private const string DEFAULT_RESOURCE_PATH = "AGS.Editor.Resources.";

        public static Icon GetIcon(string fileName)
        {
            if (Utilities.IsMonoRunning())
            {
                using (Stream input = typeof(ResourceManager).Assembly.GetManifestResourceStream(DEFAULT_RESOURCE_PATH + fileName))
                {
                    return new Icon(ExpandIconPalettes(input));
                }
            }
            return new Icon(typeof(ResourceManager), fileName);
        }

        /// <summary>
        /// Pads the short palettes in the icon to the full size.
        /// Mono does not support icons which only have the used colors saved.
        /// </summary>
        private static Stream ExpandIconPalettes(Stream input)
        {
            const int HEADER_SIZE = 6;
            const int ENTRY_SIZE = 16;
            byte[] icon = new BinaryReader(input).ReadBytes((int)input.Length);
            int imageCount = BitConverter.ToUInt16(icon, 4);

            MemoryStream images = new MemoryStream();
            for (int i = 0; i < imageCount; ++i)
            {
                int entryAt = HEADER_SIZE + i * ENTRY_SIZE;
                int size = BitConverter.ToInt32(icon, entryAt + 8);
                int offset = BitConverter.ToInt32(icon, entryAt + 12);
                int newOffset = HEADER_SIZE + imageCount * ENTRY_SIZE + (int)images.Length;

                int infoSize = BitConverter.ToInt32(icon, offset); // size of BITMAPINFOHEADER, or a PNG signature
                int bitCount = BitConverter.ToUInt16(icon, offset + 14);
                int usedColors = BitConverter.ToInt32(icon, offset + 32);
                int padding = 0;
                if (infoSize == 40 && bitCount <= 8 && usedColors > 0)
                {
                    padding = ((1 << bitCount) - usedColors) * 4;
                    int paletteEnd = infoSize + usedColors * 4;
                    images.Write(icon, offset, paletteEnd);
                    images.Write(new byte[padding], 0, padding);
                    images.Write(icon, offset + paletteEnd, size - paletteEnd);
                }
                else
                {
                    images.Write(icon, offset, size);
                }
                BitConverter.GetBytes(size + padding).CopyTo(icon, entryAt + 8);
                BitConverter.GetBytes(newOffset).CopyTo(icon, entryAt + 12);
            }

            MemoryStream result = new MemoryStream();
            result.Write(icon, 0, HEADER_SIZE + imageCount * ENTRY_SIZE);
            images.WriteTo(result);
            result.Position = 0;
            return result;
        }

        public static Bitmap GetBitmap(string fileName)
        {
            return new Bitmap(typeof(ResourceManager), fileName);
        }

        public static Cursor GetCursor(string fileName)
        {
            return new Cursor(typeof(ResourceManager), fileName);
        }

        /// <summary>
        /// Retrieves embedded resources as a string of the given encoding.
        /// Encoding is ASCII by default.
        /// </summary>
        public static string GetResourceAsString(string fileName, Encoding enc = null)
        {
            Stream input = typeof(ResourceManager).Assembly.GetManifestResourceStream(DEFAULT_RESOURCE_PATH + fileName);
            byte[] rawData = new byte[input.Length];
            input.Read(rawData, 0, rawData.Length);
            input.Close();
            return (enc == null) ? Encoding.ASCII.GetString(rawData) : enc.GetString(rawData);
        }

        public static void CopyFileFromResourcesToDisk(string resourceFileName, string diskFileName)
        {
            Stream input = typeof(ResourceManager).Assembly.GetManifestResourceStream(DEFAULT_RESOURCE_PATH + resourceFileName);
            byte[] rawData = new byte[input.Length];
            input.Read(rawData, 0, rawData.Length);
            input.Close();

            string fileName = Path.Combine(Directory.GetCurrentDirectory(), diskFileName);

            FileStream fs = new FileStream(fileName, FileMode.Create);
            fs.Write(rawData, 0, rawData.Length);
            fs.Close();
        }

        public static void CopyFileFromResourcesToDisk(string resourceFileName)
        {
            CopyFileFromResourcesToDisk(resourceFileName, resourceFileName);
        }
    }
}
