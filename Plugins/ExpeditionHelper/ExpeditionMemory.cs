// <copyright file="ExpeditionMemory.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ExpeditionHelper
{
    using System;
    using System.Runtime.InteropServices;
    using System.Text;

    /// <summary>Read-only access to the game process. GameHelper's memory helpers are internal to that assembly.</summary>
    internal sealed class ExpeditionMemory : IDisposable
    {
        private const uint Access = 0x0410;
        private IntPtr handle;

        public ExpeditionMemory(uint pid)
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

        /// <summary>Reads a pointer, or 0.</summary>
        public long Pointer(long address) => this.Read(address, 8) is { } b ? BitConverter.ToInt64(b, 0) : 0;

        /// <summary>Reads a std::wstring, or an empty text when it does not look like one.</summary>
        public string Text(long address)
        {
            var b = this.Read(address, 32);
            if (b == null)
            {
                return string.Empty;
            }

            var length = BitConverter.ToInt64(b, 16);
            var capacity = BitConverter.ToInt64(b, 24);
            if (length is <= 0 or > 256 || capacity < length)
            {
                return string.Empty;
            }

            // Short texts are stored in place of the pointer.
            var raw = capacity < 8 ? b : this.Read(BitConverter.ToInt64(b, 0), (int)length * 2);
            return raw == null ? string.Empty : Encoding.Unicode.GetString(raw, 0, (int)length * 2);
        }

        /// <summary>Reads a std::vector of 8-byte values. Empty when it does not look like one.</summary>
        public long[] Vector(long address, int maxValues)
        {
            var b = this.Read(address, 16);
            return b == null ? [] : this.Range(BitConverter.ToInt64(b, 0), BitConverter.ToInt64(b, 8), maxValues);
        }

        /// <summary>Reads the 8-byte values between two addresses.</summary>
        public long[] Range(long first, long last, int maxValues)
        {
            var length = last - first;
            if (first < 0x10000 || length <= 0 || length % 8 != 0 || length / 8 > maxValues)
            {
                return [];
            }

            var raw = this.Read(first, (int)length);
            if (raw == null)
            {
                return [];
            }

            var list = new long[raw.Length / 8];
            Buffer.BlockCopy(raw, 0, list, 0, raw.Length);
            return list;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int read);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);
    }
}
