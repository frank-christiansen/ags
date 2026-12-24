using AGS.Types;
using System;
using System.Collections.Generic;
using System.IO;

namespace AGS.Native
{
    // NOTE: keep in sync with the C++/CLI variant found in AGS.Native/IScriptCompiler.h
    [Flags]
    public enum ScriptCompilerOptions
    {
        AutoExportFunctions = 0x0001,   // export all functions automatically
        LineNumbers         = 0x0004,   // generate line numbers in compiled code
        NoImportOverride    = 0x0020,   // do not allow an import to be re-declared
        LeftToRightPrecendence = 0x0040, // left-to-right operator precedence
        OldStrings          = 0x0080,   // allow old-style strings
        UTF8                = 0x0100,   // UTF-8 text mode
    }

    public interface IScriptCompiler
    {
        // Gets this compiler's identifying name
        string GetName();
        // Gets this compiler's human-readable name
        string GetDescription();
        // Gets this compiler's list of supported extensions
        List<string> GetExtensions();
        // Gets if this compiler supports building several scripts in parallel
        bool DoesSupportParallelBuilds();
        // Compiles the given script.
        // The caller must guarantee that the text does not contain any preprocessor commands,
        // and have only pure AGS script.
        // Returns a CompiledScript object, fills collection of compilation messages.
        CompiledScript CompileScript(string scriptName, string scriptText, ScriptCompilerOptions options, CompileMessages messages);
        // Compiles the given script text array, treating it as split parts of the same script.
        // scriptTexts represents headers and a script body.
        // Returns a CompiledScript object, fills collection of compilation messages.
        CompiledScript CompileScript(string scriptName, string[] scriptTexts, ScriptCompilerOptions options, CompileMessages messages);
    }

    public class CompiledScript : NativeObject, ICompiledScript
    {
        internal CompiledScript(IntPtr handle) : base(handle) { }

        internal override void FreeHandle()
        {
            NativeLibrary.AgsNative_FreeScript(Handle);
        }

        public void Write(FileStream ostream, string scriptFileName)
        {
            if (Handle == IntPtr.Zero)
                throw new CompileError("Script has not been compiled: " + scriptFileName);
            NativeLibrary.Check(NativeLibrary.AgsNative_WriteScript(Handle));
            byte[] data = NativeLibrary.GetData().ReadBytes();
            ostream.Write(data, 0, data.Length);
        }
    }

    public class AGS3ScriptCompiler : IScriptCompiler
    {
        public string GetName()
        {
            return "AGS SCOM 3 EXT";
        }

        public string GetDescription()
        {
            return "AGS v3 Script Compiler";
        }

        public List<string> GetExtensions()
        {
            NativeLibrary.AgsNative_GetScriptExtensions();
            NativeReader reader = NativeLibrary.GetData();
            List<string> exts = new List<string>();
            for (int count = reader.ReadInt(); count > 0; --count)
                exts.Add(reader.ReadAscii());
            return exts;
        }

        public bool DoesSupportParallelBuilds()
        {
            return false; // still relies on global data, so - no
        }

        public CompiledScript CompileScript(string scriptName, string scriptText, ScriptCompilerOptions options, CompileMessages messages)
        {
            return CompileScript(scriptName, new string[] { scriptText }, options, messages);
        }

        public CompiledScript CompileScript(string scriptName, string[] scriptTexts, ScriptCompilerOptions options, CompileMessages messages)
        {
            NativeWriter writer = new NativeWriter();
            writer.Write(scriptTexts.Length);
            foreach (string text in scriptTexts)
                writer.Write(text, NativeMethods.GameTextEncoding);
            byte[] data = writer.ToArray();

            IntPtr script = NativeLibrary.AgsNative_CompileScript(scriptName, data, data.Length, (ulong)options, NativeMethods.EditorVersion);
            if (script == IntPtr.Zero)
            {
                NativeReader reader = NativeLibrary.GetData();
                string message = reader.ReadString(NativeMethods.GameTextEncoding);
                string errorScript = reader.ReadUTF8();
                messages.Add(new CompileError(message, errorScript, reader.ReadInt()));
                return null;
            }
            return new CompiledScript(script);
        }
    }
}
