// <copyright file="ConquerorMemory.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using System;
    using System.Numerics;
    using System.Runtime.InteropServices;
    using System.Text;

    /// <summary>Read-only access to the game process. GameHelper's memory helpers are internal to that assembly.</summary>
    internal sealed class ConquerorMemory : IDisposable
    {
        private const uint Access = 0x0410;
        private IntPtr handle;

        public ConquerorMemory(uint pid)
        {
            this.Pid = pid;
            this.handle = OpenProcess(Access, false, pid);
        }

        public uint Pid { get; }

        public void Dispose()
        {
            if (this.handle != IntPtr.Zero)
            {
                CloseHandle(this.handle);
                this.handle = IntPtr.Zero;
            }
        }

        public byte[]? Read(long address, int size)
        {
            if (this.handle == IntPtr.Zero || address < 0x10000 || size <= 0)
            {
                return null;
            }

            var buf = new byte[size];
            return ReadProcessMemory(this.handle, new IntPtr(address), buf, size, out var n) && n == size ? buf : null;
        }

        public long I64(long address)
        {
            var b = this.Read(address, 8);
            return b == null ? 0 : BitConverter.ToInt64(b, 0);
        }

        public int I32(long address)
        {
            var b = this.Read(address, 4);
            return b == null ? 0 : BitConverter.ToInt32(b, 0);
        }

        public Vector3 Vec3(long address)
        {
            var b = this.Read(address, 12);
            return b == null
                ? Vector3.Zero
                : new Vector3(BitConverter.ToSingle(b, 0), BitConverter.ToSingle(b, 4), BitConverter.ToSingle(b, 8));
        }

        /// <summary>Zero-terminated UTF-16 text.</summary>
        public string Utf16(long address, int maxChars = 96)
        {
            // A string can sit right before an unreadable page, so retry with a short read.
            var raw = this.Read(address, maxChars * 2) ?? this.Read(address, 32);
            if (raw == null)
            {
                return string.Empty;
            }

            var n = 0;
            while ((n * 2) + 1 < raw.Length && BitConverter.ToUInt16(raw, n * 2) != 0)
            {
                n++;
            }

            return Encoding.Unicode.GetString(raw, 0, n * 2);
        }

        /// <summary>MSVC std::wstring. Short strings are stored in the object.</summary>
        public string WString(long address)
        {
            var b = this.Read(address, 32);
            if (b == null)
            {
                return string.Empty;
            }

            var len = BitConverter.ToInt64(b, 16);
            var cap = BitConverter.ToInt64(b, 24);
            if (len <= 0 || len > 300 || cap < len || cap > 1024)
            {
                return string.Empty;
            }

            var raw = cap < 8 ? b : this.Read(BitConverter.ToInt64(b, 0), (int)len * 2);
            return raw == null ? string.Empty : Encoding.Unicode.GetString(raw, 0, (int)len * 2);
        }

        /// <summary>Reads a std::vector of fixed-size entries. Null when it does not look like one.</summary>
        public byte[]? Vector(long address, int entrySize, int maxEntries)
        {
            var b = this.Read(address, 16);
            if (b == null)
            {
                return null;
            }

            var first = BitConverter.ToInt64(b, 0);
            var length = BitConverter.ToInt64(b, 8) - first;
            return first < 0x10000 || length <= 0 || length % entrySize != 0 || length / entrySize > maxEntries
                ? null
                : this.Read(first, (int)length);
        }

        public long[] Children(long element)
        {
            var raw = this.Vector(element + 0x10, 8, 512);
            if (raw == null)
            {
                return [];
            }

            var list = new long[raw.Length / 8];
            Buffer.BlockCopy(raw, 0, list, 0, raw.Length);
            return list;
        }

        /// <summary>Follows child indexes. Zero when a step is missing.</summary>
        public long Child(long element, params int[] path)
        {
            foreach (var index in path)
            {
                var children = this.Children(element);
                if (index >= children.Length)
                {
                    return 0;
                }

                element = children[index];
            }

            return element;
        }

        /// <summary>The element's own visible bit. Parents are not checked.</summary>
        public bool IsShown(long element) => element != 0 && ((this.I32(element + 0x168) >> 11) & 1) == 1;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int read);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);
    }
}
