// <copyright file="ChaosTrialMemory.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ChaosTrialHelper
{
    using System;
    using System.Runtime.InteropServices;
    using System.Text;

    /// <summary>Read-only access to the game process. GameHelper's memory helpers are internal to that assembly.</summary>
    internal sealed class ChaosTrialMemory : IDisposable
    {
        private const uint Access = 0x0410;
        private IntPtr handle;

        public ChaosTrialMemory(uint pid)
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

        /// <summary>Zero-terminated UTF-16 text.</summary>
        public string Utf16(long address, int maxChars = 96)
        {
            // A string can sit right before an unreadable page, so retry with shorter reads.
            byte[]? raw = null;
            for (var size = maxChars * 2; raw == null && size >= 32; size /= 2)
            {
                raw = this.Read(address, size);
            }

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
