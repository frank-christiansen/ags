using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AGS.Native
{
    /// <summary>
    /// Reads structured data returned by the native code; a counterpart of DataOut from datastream.h
    /// </summary>
    internal class NativeReader
    {
        private readonly byte[] _data;
        private int _at = 0;

        public NativeReader(byte[] data)
        {
            _data = data;
        }

        public int ReadInt()
        {
            int value = BitConverter.ToInt32(_data, _at);
            _at += sizeof(int);
            return value;
        }

        public bool ReadBool()
        {
            return ReadInt() != 0;
        }

        public byte[] ReadBytes()
        {
            byte[] bytes = new byte[ReadInt()];
            Buffer.BlockCopy(_data, _at, bytes, 0, bytes.Length);
            _at += bytes.Length;
            return bytes;
        }

        public string ReadString(Encoding encoding)
        {
            int length = ReadInt();
            string text = encoding.GetString(_data, _at, length);
            _at += length;
            return text;
        }

        /// <summary>
        /// Reads symbol names of variables, functions and alike.
        /// </summary>
        public string ReadAscii()
        {
            return ReadString(AGS.Types.Utilities.AnsiEncoding);
        }

        public string ReadUTF8()
        {
            return ReadString(Encoding.UTF8);
        }
    }

    /// <summary>
    /// Writes structured data for passing into the native code; a counterpart of DataIn from datastream.h
    /// </summary>
    internal class NativeWriter
    {
        private readonly MemoryStream _stream = new MemoryStream();

        public byte[] ToArray()
        {
            return _stream.ToArray();
        }

        public void Write(int value)
        {
            _stream.Write(BitConverter.GetBytes(value), 0, sizeof(int));
        }

        public void Write(bool value)
        {
            Write(value ? 1 : 0);
        }

        public void Write(string text, Encoding encoding)
        {
            byte[] bytes = encoding.GetBytes(text ?? string.Empty);
            Write(bytes.Length);
            _stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>
        /// Writes symbol names of variables, functions and alike.
        /// </summary>
        public void WriteAscii(string text)
        {
            Write(text, AGS.Types.Utilities.AnsiEncoding);
        }

        /// <summary>
        /// Writes human-readable text using the game's encoding;
        /// special sequences in this text will be unescaped by the native code.
        /// </summary>
        public void WriteTextProperty(string text)
        {
            // Escape backslashes before brackets: for '\[' support;
            // this is needed because Unescape will delete '\' in unrecognized sequence.
            Write((text ?? string.Empty).Replace("\\[", "\\\\["), NativeMethods.GameTextEncoding);
        }
    }
}
