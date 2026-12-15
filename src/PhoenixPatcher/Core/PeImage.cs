using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PhoenixPatcher.Core
{
    internal sealed class SectionInfo
    {
        public string Name { get; set; }
        public uint VirtualAddress { get; set; }
        public uint VirtualSize { get; set; }
        public uint RawPointer { get; set; }
        public uint RawSize { get; set; }
    }

    /// <summary>
    /// A read-only view of a PE file that answers the two questions the gate
    /// patch needs: where a virtual address lives in the file, and whether a
    /// given address begins a function.
    /// </summary>
    internal sealed class PeImage : IDisposable
    {
        private const int MaxArrayLength = 0x7FFFFFC7;

        private readonly uint[] _functionStarts;
        private readonly uint[] _functionEnds;

        public string Path { get; }
        public byte[] Data { get; }
        public long ImageBase { get; }
        public SectionInfo[] Sections { get; }

        private PeImage(string path)
        {
            Path = path;
            Data = File.ReadAllBytes(path);
            ImageBase = ParseHeaders(Data, out SectionInfo[] sections, out _functionStarts, out _functionEnds);
            Sections = sections;
        }

        public static PeImage Open(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("executable not found", path);
            if (info.Length > MaxArrayLength)
                throw new NotSupportedException("image larger than 2 GB; not supported");
            return new PeImage(path);
        }

        public SectionInfo FindSection(string name)
        {
            foreach (SectionInfo s in Sections)
                if (string.Equals(s.Name, name, StringComparison.Ordinal))
                    return s;
            return null;
        }

        public long RvaToOffset(long rva)
        {
            foreach (SectionInfo s in Sections)
            {
                long span = Math.Max(s.VirtualSize, s.RawSize);
                if (rva < s.VirtualAddress || rva >= s.VirtualAddress + span) continue;
                long delta = rva - s.VirtualAddress;
                if (delta >= s.RawSize) return -1;
                return s.RawPointer + delta;
            }
            return -1;
        }

        public long OffsetToRva(long offset)
        {
            foreach (SectionInfo s in Sections)
            {
                if (offset < s.RawPointer || offset >= s.RawPointer + (long)s.RawSize) continue;
                return s.VirtualAddress + (offset - s.RawPointer);
            }
            return -1;
        }

        public bool IsFunctionStart(long rva)
        {
            if (_functionStarts.Length == 0) return false;
            if (rva < 0 || rva > uint.MaxValue) return false;
            return Array.BinarySearch(_functionStarts, (uint)rva) >= 0;
        }

        /// <summary>
        /// The .pdata bounds of the function that starts exactly at rva.
        /// </summary>
        public bool TryGetFunctionSpan(long rva, out long start, out long end)
        {
            start = 0;
            end = 0;
            if (_functionStarts.Length == 0 || rva < 0 || rva > uint.MaxValue) return false;
            int index = Array.BinarySearch(_functionStarts, (uint)rva);
            if (index < 0) return false;
            start = _functionStarts[index];
            end = _functionEnds[index];
            return true;
        }

        /// <summary>
        /// The .pdata bounds of the function whose body contains rva.
        /// </summary>
        public bool TryFindContainingFunction(long rva, out long start, out long end)
        {
            start = 0;
            end = 0;
            if (_functionStarts.Length == 0 || rva < 0 || rva > uint.MaxValue) return false;
            int index = Array.BinarySearch(_functionStarts, (uint)rva);
            if (index < 0) index = ~index - 1;
            if (index < 0) return false;
            if (rva >= _functionEnds[index]) return false;
            start = _functionStarts[index];
            end = _functionEnds[index];
            return true;
        }

        public IEnumerable<long> FindAll(byte[] needle)
        {
            if (needle == null || needle.Length == 0) yield break;
            int pos = 0;
            int last = Data.Length - needle.Length;
            while (pos <= last)
            {
                int hit = Array.IndexOf(Data, needle[0], pos, Data.Length - pos);
                if (hit < 0 || hit > last) yield break;
                bool match = true;
                for (int i = 1; i < needle.Length; i++)
                {
                    if (Data[hit + i] == needle[i]) continue;
                    match = false;
                    break;
                }
                if (match) yield return hit;
                pos = hit + 1;
            }
        }

        public byte[] ReadBytes(long offset, int count)
        {
            if (offset < 0 || offset + count > Data.Length)
                throw new ArgumentOutOfRangeException(nameof(offset));
            var buffer = new byte[count];
            Buffer.BlockCopy(Data, (int)offset, buffer, 0, count);
            return buffer;
        }

        /// <summary>
        /// Writes in place. Seeking and writing eight bytes leaves the rest of a
        /// 500 MB image untouched instead of rewriting it.
        /// </summary>
        public void PatchAt(long offset, byte[] bytes)
        {
            using (var stream = new FileStream(Path, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                stream.Position = offset;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            Buffer.BlockCopy(bytes, 0, Data, (int)offset, bytes.Length);
        }

        public void Dispose()
        {
        }

        internal static int I32(byte[] d, int o)
        {
            return d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24);
        }

        internal static uint U32(byte[] d, int o)
        {
            return (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24));
        }

        internal static int U16(byte[] d, int o)
        {
            return d[o] | (d[o + 1] << 8);
        }

        internal static long I64(byte[] d, int o)
        {
            return (uint)I32(d, o) | ((long)I32(d, o + 4) << 32);
        }

        private static long ParseHeaders(
            byte[] d, out SectionInfo[] sections, out uint[] functionStarts, out uint[] functionEnds)
        {
            if (d.Length < 0x40 || d[0] != (byte)'M' || d[1] != (byte)'Z')
                throw new BadImageFormatException("not a PE executable");

            int pe = I32(d, 0x3C);
            if (pe <= 0 || pe + 24 > d.Length ||
                d[pe] != (byte)'P' || d[pe + 1] != (byte)'E' || d[pe + 2] != 0 || d[pe + 3] != 0)
                throw new BadImageFormatException("PE signature missing");

            int coff = pe + 4;
            int count = U16(d, coff + 2);
            int optSize = U16(d, coff + 16);
            int opt = coff + 20;
            if (opt + optSize > d.Length)
                throw new BadImageFormatException("optional header truncated");

            ushort magic = (ushort)U16(d, opt);
            long imageBase = magic == 0x20B ? I64(d, opt + 24) : U32(d, opt + 28);

            int table = opt + optSize;
            sections = new SectionInfo[count];
            for (int i = 0; i < count; i++)
            {
                int o = table + i * 40;
                if (o + 40 > d.Length)
                    throw new BadImageFormatException("section table truncated");
                sections[i] = new SectionInfo
                {
                    Name = ReadAscii(d, o, 8),
                    VirtualSize = U32(d, o + 8),
                    VirtualAddress = U32(d, o + 12),
                    RawSize = U32(d, o + 16),
                    RawPointer = U32(d, o + 20),
                };
            }

            functionStarts = ReadFunctionStarts(d, sections, out functionEnds);
            return imageBase;
        }

        /// <summary>
        /// .pdata lists every function that has unwind data, sorted by start.
        /// It is the only authority on function boundaries in a stripped image.
        /// </summary>
        private static uint[] ReadFunctionStarts(byte[] d, SectionInfo[] sections, out uint[] ends)
        {
            ends = Array.Empty<uint>();
            SectionInfo pdata = null;
            foreach (SectionInfo s in sections)
                if (s.Name == ".pdata") { pdata = s; break; }
            if (pdata == null) return Array.Empty<uint>();

            long available = Math.Min(d.Length, (long)pdata.RawPointer + pdata.RawSize) - pdata.RawPointer;
            int entries = (int)Math.Max(0, available / 12);
            var list = new List<KeyValuePair<uint, uint>>(entries);
            for (int i = 0; i < entries; i++)
            {
                int o = (int)pdata.RawPointer + i * 12;
                uint begin = U32(d, o);
                uint end = U32(d, o + 4);
                if (begin == 0 && end == 0) continue;
                if (end <= begin) continue;
                list.Add(new KeyValuePair<uint, uint>(begin, end));
            }
            list.Sort((a, b) => a.Key.CompareTo(b.Key));

            var starts = new uint[list.Count];
            ends = new uint[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                starts[i] = list[i].Key;
                ends[i] = list[i].Value;
            }
            return starts;
        }

        private static string ReadAscii(byte[] d, int o, int len)
        {
            var sb = new StringBuilder(len);
            for (int i = 0; i < len; i++)
            {
                byte b = d[o + i];
                if (b == 0) break;
                sb.Append((char)b);
            }
            return sb.ToString();
        }
    }
}
