using AGS.Types;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AGS.Native
{
    /// <summary>
    /// Replaces resources in the Windows executables (portable executable format).
    /// This is used in place of WinAPI's UpdateResource and related functions.
    /// </summary>
    internal class PEResources
    {
        private const int RT_ICON = 3;
        private const int RT_GROUP_ICON = 14;
        private const int RT_VERSION = 16;
        private const int LANG_ENGLISH_UK = 0x0809;
        private const int FIRST_ICON_ID = 551; // arbitrary first ID
        private const int MAX_ICONS_IN_FILE = 15;

        private const int SECTION_HEADER_SIZE = 40;
        private const int RESOURCE_DIRECTORY = 2;
        private const int SECURITY_DIRECTORY = 4;

        private class Section
        {
            public int HeaderAt;
            public int VirtualSize;
            public int VirtualAddress;
            public int RawSize;
            public int RawAt;
        }

        /// <summary>
        /// An entry of the resource tree: this is either a directory or a data item.
        /// </summary>
        private class Node
        {
            public string Name;
            public int ID;
            public List<Node> Children; // is null for the data items
            public byte[] Data;
            public int CodePage;

            // Positions in the written section
            public int DirectoryAt;
            public int NameAt;
            public int EntryAt;
            public int DataAt;

            public Node FindChild(int id)
            {
                return Children.Find(n => n.Name == null && n.ID == id);
            }
        }

        private readonly string _fileName;
        private byte[] _file;
        private int _optionalHeaderAt;
        private int _directoriesAt;
        private readonly List<Section> _sections = new List<Section>();
        private Section _resourceSection;
        private Node _root;

        public static void ReplaceIcon(string exeFileName, string iconFileName)
        {
            if (!File.Exists(iconFileName))
                return;

            byte[] icon = File.ReadAllBytes(iconFileName);
            if (icon.Length < 6 || BitConverter.ToInt16(icon, 2) != 1)
                throw new AGSEditorException("Unable to replace icon: this is not a valid icon file");
            int iconCount = BitConverter.ToInt16(icon, 4);
            if (iconCount < 1 || iconCount > MAX_ICONS_IN_FILE)
                throw new AGSEditorException("Unable to replace icon: Too many icons within this icon file, or this may not be a valid .ICO file.");

            PEResources resources = new PEResources(exeFileName);
            Node group = resources._root.FindChild(RT_GROUP_ICON);
            if (group == null || group.Children.Count == 0)
                throw new AGSEditorException("Unable to find icon ID in the engine executable:\nNo icons found.");

            // Group's entry is same as the entry in icon file,
            // but has a 2-byte resource ID instead of a 4-byte file offset
            MemoryStream groupData = new MemoryStream();
            groupData.Write(icon, 0, 6);
            for (int i = 0; i < iconCount; ++i)
            {
                int entryAt = 6 + i * 16;
                int size = BitConverter.ToInt32(icon, entryAt + 8);
                int offset = BitConverter.ToInt32(icon, entryAt + 12);
                int id = FIRST_ICON_ID + i;
                groupData.Write(icon, entryAt, 12);
                groupData.Write(BitConverter.GetBytes((short)id), 0, 2);

                byte[] image = new byte[size];
                Buffer.BlockCopy(icon, offset, image, 0, size);
                resources.SetData(RT_ICON, null, id, image);
            }
            // Replace the first found icon
            resources.SetData(RT_GROUP_ICON, group.Children[0].Name, group.Children[0].ID, groupData.ToArray());
            resources.Save();
        }

        public static void ReplaceVersionInfo(string exeFileName, byte[] authorName, byte[] description)
        {
            PEResources resources = new PEResources(exeFileName);
            Node version = resources._root.FindChild(RT_VERSION);
            version = (version == null) ? null : version.FindChild(1);
            if (version == null || version.Children.Count == 0)
                throw new AGSEditorException("Unable to find version information in the engine executable.");

            foreach (Node item in version.Children)
            {
                ReplaceText(item.Data, "AGS Engine by Chris Jones et al.        ", authorName);
                ReplaceText(item.Data, "Adventure Game Studio run-time engine   ", description);
            }
            resources.Save();
        }

        private static void ReplaceText(byte[] data, string searchFor, byte[] replaceWith)
        {
            byte[] search = Encoding.Unicode.GetBytes(searchFor);
            for (int i = 0; i + search.Length <= data.Length; ++i)
            {
                int at = 0;
                while (at < search.Length && data[i + at] == search[at])
                    ++at;
                if (at == search.Length)
                {
                    Buffer.BlockCopy(replaceWith, 0, data, i, search.Length);
                    return;
                }
            }
            throw new AGSEditorException("Unable to find source string for replacement");
        }

        private PEResources(string fileName)
        {
            _fileName = fileName;
            _file = File.ReadAllBytes(fileName);
            try
            {
                Load();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IndexOutOfRangeException)
            {
                throw new AGSEditorException("Unable to read resources: not a valid Windows executable.", ex);
            }
        }

        private int GetInt(int at)
        {
            return BitConverter.ToInt32(_file, at);
        }

        private int GetShort(int at)
        {
            return BitConverter.ToUInt16(_file, at);
        }

        private static void SetInt(byte[] data, int at, int value)
        {
            Buffer.BlockCopy(BitConverter.GetBytes(value), 0, data, at, sizeof(int));
        }

        private static void SetShort(byte[] data, int at, int value)
        {
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)value), 0, data, at, sizeof(short));
        }

        private static int Align(int value, int alignment)
        {
            return (value + alignment - 1) / alignment * alignment;
        }

        private void Load()
        {
            int peHeaderAt = GetInt(0x3C);
            if (GetShort(0) != 0x5A4D || GetInt(peHeaderAt) != 0x4550) // "MZ" and "PE\0\0"
                throw new ArgumentException("Unknown file signature");
            int sectionCount = GetShort(peHeaderAt + 6);
            _optionalHeaderAt = peHeaderAt + 24;
            bool isPE32Plus = GetShort(_optionalHeaderAt) == 0x20B;
            _directoriesAt = _optionalHeaderAt + (isPE32Plus ? 112 : 96);

            int sectionsAt = _optionalHeaderAt + GetShort(peHeaderAt + 20);
            for (int i = 0; i < sectionCount; ++i)
            {
                int at = sectionsAt + i * SECTION_HEADER_SIZE;
                _sections.Add(new Section()
                {
                    HeaderAt = at,
                    VirtualSize = GetInt(at + 8),
                    VirtualAddress = GetInt(at + 12),
                    RawSize = GetInt(at + 16),
                    RawAt = GetInt(at + 20)
                });
            }

            int resourcesAt = GetInt(_directoriesAt + RESOURCE_DIRECTORY * 8);
            _resourceSection = _sections.Find(s => resourcesAt >= s.VirtualAddress &&
                resourcesAt < s.VirtualAddress + Math.Max(s.VirtualSize, s.RawSize));
            if (resourcesAt == 0 || _resourceSection == null)
                throw new ArgumentException("No resources");
            int rootAt = resourcesAt - _resourceSection.VirtualAddress + _resourceSection.RawAt;
            _root = new Node() { Children = ReadDirectory(rootAt, rootAt) };
        }

        private List<Node> ReadDirectory(int rootAt, int at)
        {
            List<Node> nodes = new List<Node>();
            int count = GetShort(at + 12) + GetShort(at + 14);
            for (int i = 0; i < count; ++i)
            {
                int id = GetInt(at + 16 + i * 8);
                int offset = GetInt(at + 20 + i * 8);
                Node node = new Node();
                if (id < 0) // the highest bit is set, this is a name
                {
                    int nameAt = rootAt + (id & 0x7FFFFFFF);
                    node.Name = Encoding.Unicode.GetString(_file, nameAt + 2, GetShort(nameAt) * 2);
                }
                else
                {
                    node.ID = id;
                }

                int entryAt = rootAt + (offset & 0x7FFFFFFF);
                if (offset < 0) // the highest bit is set, this is a subdirectory
                {
                    node.Children = ReadDirectory(rootAt, entryAt);
                }
                else
                {
                    int dataAt = GetInt(entryAt);
                    Section section = _sections.Find(s => dataAt >= s.VirtualAddress && dataAt < s.VirtualAddress + s.RawSize);
                    if (section == null)
                        throw new ArgumentException("Invalid resource address");
                    node.Data = new byte[GetInt(entryAt + 4)];
                    Buffer.BlockCopy(_file, dataAt - section.VirtualAddress + section.RawAt, node.Data, 0, node.Data.Length);
                    node.CodePage = GetInt(entryAt + 8);
                }
                nodes.Add(node);
            }
            return nodes;
        }

        private void SetData(int type, string name, int id, byte[] data)
        {
            Node typeNode = _root.FindChild(type);
            if (typeNode == null)
            {
                typeNode = new Node() { ID = type, Children = new List<Node>() };
                _root.Children.Add(typeNode);
            }
            // Remove the items in any other languages too, as otherwise these could be chosen by the system
            Node newNode = new Node() { Name = name, ID = id, Children = new List<Node>() };
            newNode.Children.Add(new Node() { ID = LANG_ENGLISH_UK, Data = data });
            int index = typeNode.Children.FindIndex(n => n.Name == name && n.ID == id);
            if (index >= 0)
                typeNode.Children[index] = newNode;
            else
                typeNode.Children.Add(newNode);
        }

        private byte[] BuildSection(int virtualAddress)
        {
            // Entries must be sorted: names first, then IDs in the ascending order
            List<Node> directories = new List<Node>() { _root };
            List<Node> items = new List<Node>();
            for (int i = 0; i < directories.Count; ++i)
            {
                Node dir = directories[i];
                dir.Children = dir.Children.OrderBy(n => n.Name == null).ThenBy(n => n.Name, StringComparer.Ordinal).ThenBy(n => n.ID).ToList();
                directories.AddRange(dir.Children.Where(n => n.Children != null));
                items.AddRange(dir.Children.Where(n => n.Children == null));
            }

            // Layout: directories, data entries, names, data
            int size = 0;
            foreach (Node dir in directories)
            {
                dir.DirectoryAt = size;
                size += 16 + dir.Children.Count * 8;
            }
            foreach (Node item in items)
            {
                item.EntryAt = size;
                size += 16;
            }
            foreach (Node node in directories.SelectMany(d => d.Children).Where(n => n.Name != null))
            {
                node.NameAt = size;
                size += 2 + node.Name.Length * 2;
            }
            foreach (Node item in items)
            {
                size = Align(size, 8);
                item.DataAt = size;
                size += item.Data.Length;
            }

            byte[] section = new byte[size];
            foreach (Node dir in directories)
            {
                int nameCount = dir.Children.Count(n => n.Name != null);
                SetShort(section, dir.DirectoryAt + 12, nameCount);
                SetShort(section, dir.DirectoryAt + 14, dir.Children.Count - nameCount);
                int at = dir.DirectoryAt + 16;
                foreach (Node node in dir.Children)
                {
                    SetInt(section, at, node.Name == null ? node.ID : (node.NameAt | int.MinValue));
                    SetInt(section, at + 4, node.Children == null ? node.EntryAt : (node.DirectoryAt | int.MinValue));
                    at += 8;
                    if (node.Name != null)
                    {
                        SetShort(section, node.NameAt, node.Name.Length);
                        Encoding.Unicode.GetBytes(node.Name, 0, node.Name.Length, section, node.NameAt + 2);
                    }
                }
            }
            foreach (Node item in items)
            {
                SetInt(section, item.EntryAt, virtualAddress + item.DataAt);
                SetInt(section, item.EntryAt + 4, item.Data.Length);
                SetInt(section, item.EntryAt + 8, item.CodePage);
                Buffer.BlockCopy(item.Data, 0, section, item.DataAt, item.Data.Length);
            }
            return section;
        }

        /// <summary>
        /// Writes resources to the section in the end of the program image: this is either
        /// an existing resource section, if it's the last one, or a new section.
        /// Any data attached to the executable is preserved.
        /// </summary>
        private void Save()
        {
            int sectionAlignment = GetInt(_optionalHeaderAt + 32);
            int fileAlignment = GetInt(_optionalHeaderAt + 36);
            int headersSize = GetInt(_optionalHeaderAt + 60);

            // The signature becomes invalid, therefore remove it; it's always located in the end of the file
            int securityAt = _directoriesAt + SECURITY_DIRECTORY * 8;
            int signatureAt = GetInt(securityAt);
            if (signatureAt > 0 && signatureAt + GetInt(securityAt + 4) == _file.Length)
                Array.Resize(ref _file, signatureAt);
            SetInt(_file, securityAt, 0);
            SetInt(_file, securityAt + 4, 0);

            int imageEnd = _sections.Max(s => s.RawAt + s.RawSize);
            Section section = _resourceSection;
            bool isLast = _sections.All(s => s == section ||
                (s.VirtualAddress < section.VirtualAddress && s.RawAt < section.RawAt));
            if (!isLast || GetInt(_directoriesAt + RESOURCE_DIRECTORY * 8) != section.VirtualAddress)
            {
                Section last = _sections[_sections.Count - 1];
                section = new Section();
                section.HeaderAt = last.HeaderAt + SECTION_HEADER_SIZE;
                if (section.HeaderAt + SECTION_HEADER_SIZE > headersSize)
                    throw new AGSEditorException("Unable to replace resources: not enough space for a new section in the executable.");
                section.VirtualAddress = _sections.Max(s => Align(s.VirtualAddress + Math.Max(s.VirtualSize, s.RawSize), sectionAlignment));
                section.RawAt = Align(imageEnd, fileAlignment);
                Array.Clear(_file, section.HeaderAt, SECTION_HEADER_SIZE);
                Encoding.ASCII.GetBytes(".rsrc", 0, 5, _file, section.HeaderAt);
                SetInt(_file, section.HeaderAt + 36, 0x40000040); // initialized data, readable
                int sectionCountAt = _optionalHeaderAt - 18;
                SetShort(_file, sectionCountAt, GetShort(sectionCountAt) + 1);
            }

            byte[] data = BuildSection(section.VirtualAddress);
            int rawSize = Align(data.Length, fileAlignment);
            SetInt(_file, section.HeaderAt + 8, data.Length);
            SetInt(_file, section.HeaderAt + 12, section.VirtualAddress);
            SetInt(_file, section.HeaderAt + 16, rawSize);
            SetInt(_file, section.HeaderAt + 20, section.RawAt);
            SetInt(_file, _directoriesAt + RESOURCE_DIRECTORY * 8, section.VirtualAddress);
            SetInt(_file, _directoriesAt + RESOURCE_DIRECTORY * 8 + 4, data.Length);
            SetInt(_file, _optionalHeaderAt + 56, Align(section.VirtualAddress + data.Length, sectionAlignment)); // size of image
            SetInt(_file, _optionalHeaderAt + 64, 0); // checksum, only required for the system files

            using (FileStream stream = new FileStream(_fileName, FileMode.Create))
            {
                stream.Write(_file, 0, Math.Min(section.RawAt, imageEnd));
                stream.Write(new byte[section.RawAt - Math.Min(section.RawAt, imageEnd)], 0, section.RawAt - Math.Min(section.RawAt, imageEnd));
                stream.Write(data, 0, data.Length);
                stream.Write(new byte[rawSize - data.Length], 0, rawSize - data.Length);
                stream.Write(_file, imageEnd, _file.Length - imageEnd);
            }
        }
    }
}
