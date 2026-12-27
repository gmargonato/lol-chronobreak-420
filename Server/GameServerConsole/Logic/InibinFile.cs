#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// A version 2 .inibin: version, string block size, section flags, then per set flag a key count, the key hashes
    /// and the values, and last the zero-terminated strings. All values are little endian.
    /// </summary>
    public sealed class InibinFile
    {
        private const int Bits = 5, Strings = 12;
        // Bytes per value of each section. Booleans are packed eight to a byte; a string value is its offset.
        private static readonly int[] Sizes = { 4, 4, 1, 2, 1, 0, 3, 12, 2, 8, 4, 16, 2 };

        private readonly SortedDictionary<uint, byte[]>[] _sections =
            Sizes.Select(_ => new SortedDictionary<uint, byte[]>()).ToArray();

        public static uint Hash(string section, string key)
        {
            uint hash = 0;
            foreach (char c in $"{section}*{key}".ToLowerInvariant())
            {
                hash = unchecked(c + 65599 * hash);
            }
            return hash;
        }

        /// <summary>A string value, or null when the key is absent or not stored as a string.</summary>
        public string? GetString(uint key) =>
            _sections[Strings].TryGetValue(key, out byte[]? value) ? Encoding.Latin1.GetString(value) : null;

        /// <summary>The raw value of a non-string key in section <paramref name="section"/>, or null.</summary>
        public byte[]? GetRaw(int section, uint key) => _sections[section].GetValueOrDefault(key);

        /// <summary>Stores a key as a string, whichever section held it before. The game reads numbers from strings too.</summary>
        public void Set(uint key, string value)
        {
            Remove(key);
            _sections[Strings][key] = Encoding.Latin1.GetBytes(value);
        }

        /// <summary>Removes a key from whichever section holds it.</summary>
        public void Remove(uint key)
        {
            foreach (var section in _sections)
            {
                section.Remove(key);
            }
        }

        /// <summary>Stores a raw key in <paramref name="section"/>, removing any prior entry in other sections.</summary>
        public void SetRaw(int section, uint key, byte[] value)
        {
            Remove(key);
            _sections[section][key] = value;
        }

        public static InibinFile Read(byte[] data)
        {
            int at = 0;
            ReadOnlySpan<byte> Take(int count)
            {
                if (count < 0 || at + count > data.Length)
                {
                    throw new InvalidDataException("Truncated inibin.");
                }
                at += count;
                return data.AsSpan(at - count, count);
            }

            if (Take(1)[0] != 2)
            {
                throw new InvalidDataException("Not a version 2 inibin.");
            }
            int stringLength = BitConverter.ToUInt16(Take(2));
            int flags = BitConverter.ToUInt16(Take(2));
            int stringStart = data.Length - stringLength;
            if (flags >> Sizes.Length != 0 || stringStart < at)
            {
                throw new InvalidDataException("Unsupported inibin layout.");
            }

            var file = new InibinFile();
            for (int section = 0; section < Sizes.Length; section++)
            {
                if ((flags & 1 << section) == 0)
                {
                    continue;
                }
                var keys = new uint[BitConverter.ToUInt16(Take(2))];
                for (int i = 0; i < keys.Length; i++)
                {
                    keys[i] = BitConverter.ToUInt32(Take(4));
                }
                ReadOnlySpan<byte> packed = section == Bits ? Take((keys.Length + 7) / 8) : default;
                for (int i = 0; i < keys.Length; i++)
                {
                    byte[] value;
                    if (section == Bits)
                    {
                        value = new[] { (byte)(packed[i / 8] >> i % 8 & 1) };
                    }
                    else if (section == Strings)
                    {
                        int start = stringStart + BitConverter.ToUInt16(Take(2));
                        int end = start < data.Length ? Array.IndexOf(data, (byte)0, start) : -1;
                        if (end < 0)
                        {
                            throw new InvalidDataException("Bad string offset in inibin.");
                        }
                        value = data[start..end];
                    }
                    else
                    {
                        value = Take(Sizes[section]).ToArray();
                    }
                    file._sections[section][keys[i]] = value;
                }
            }
            if (at != stringStart)
            {
                throw new InvalidDataException("Unexpected data in inibin.");
            }
            return file;
        }

        public byte[] Write()
        {
            var strings = new MemoryStream();
            var offsets = new Dictionary<string, ushort>(StringComparer.Ordinal);
            var body = new MemoryStream();
            var writer = new BinaryWriter(body);
            int flags = 0;
            for (int section = 0; section < Sizes.Length; section++)
            {
                var values = _sections[section];
                if (values.Count == 0)
                {
                    continue;
                }
                flags |= 1 << section;
                writer.Write((ushort)values.Count);
                foreach (uint key in values.Keys)
                {
                    writer.Write(key);
                }
                if (section == Bits)
                {
                    var packed = new byte[(values.Count + 7) / 8];
                    int i = 0;
                    foreach (byte[] value in values.Values)
                    {
                        packed[i / 8] |= (byte)((value[0] & 1) << i++ % 8);
                    }
                    writer.Write(packed);
                    continue;
                }
                foreach (byte[] value in values.Values)
                {
                    if (section != Strings)
                    {
                        writer.Write(value);
                        continue;
                    }
                    string text = Encoding.Latin1.GetString(value);
                    if (!offsets.TryGetValue(text, out ushort offset))
                    {
                        offsets[text] = offset = checked((ushort)strings.Length);
                        strings.Write(value);
                        strings.WriteByte(0);
                    }
                    writer.Write(offset);
                }
            }
            var result = new MemoryStream();
            var header = new BinaryWriter(result);
            header.Write((byte)2);
            header.Write(checked((ushort)strings.Length));
            header.Write((ushort)flags);
            header.Write(body.ToArray());
            header.Write(strings.ToArray());
            return result.ToArray();
        }
    }
}
